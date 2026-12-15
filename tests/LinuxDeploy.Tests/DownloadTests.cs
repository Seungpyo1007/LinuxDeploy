using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Install.Stages;
using LinuxDeploy.Engine.Payload;
using LinuxDeploy.Engine.Providers;

namespace LinuxDeploy.Tests
{
    /// <summary>
    /// Web server on this computer only. "/good/" serves the file and
    /// honours ranges, "/flaky/" drops the first connection half way, and
    /// "/missing/" answers 404.
    /// </summary>
    internal sealed class TestServer : IDisposable
    {
        private readonly HttpListener _listener = new HttpListener();
        private readonly byte[] _content;
        private int _flakyRequests;

        public TestServer(byte[] content)
        {
            _content = content;
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            Address = "http://localhost:" + port + "/";
            _listener.Prefixes.Add(Address);
            _listener.Start();
            new Thread(Serve) { IsBackground = true }.Start();
        }

        public string Address { get; }

        /// <summary>Range headers of the requests, in order; null for a request without one.</summary>
        public List<string> Ranges { get; } = new List<string>();

        public void Dispose()
        {
            _listener.Close();
        }

        private void Serve()
        {
            while (true)
            {
                HttpListenerContext context;
                try
                {
                    context = _listener.GetContext();
                }
                catch (Exception error) when (error is HttpListenerException || error is ObjectDisposedException
                    || error is InvalidOperationException)
                {
                    return;
                }

                try
                {
                    Answer(context);
                }
                catch (Exception error) when (error is HttpListenerException || error is IOException)
                {
                    // The client went away; the next request is served as usual.
                }
            }
        }

        private void Answer(HttpListenerContext context)
        {
            string path = context.Request.Url.AbsolutePath;
            string range = context.Request.Headers["Range"];
            lock (Ranges)
            {
                Ranges.Add(range);
            }

            if (path.StartsWith("/missing/", StringComparison.Ordinal))
            {
                context.Response.StatusCode = 404;
                context.Response.Close();
                return;
            }

            int start = 0;
            if (range != null)
            {
                start = int.Parse(range.Substring("bytes=".Length).TrimEnd('-'));
                context.Response.StatusCode = 206;
                context.Response.Headers["Content-Range"] = "bytes " + start + "-" + (_content.Length - 1) + "/" + _content.Length;
            }

            int count = _content.Length - start;
            context.Response.ContentLength64 = count;

            bool drop = path.StartsWith("/flaky/", StringComparison.Ordinal) && Interlocked.Increment(ref _flakyRequests) == 1;
            if (drop)
            {
                context.Response.OutputStream.Write(_content, start, count / 2);
                context.Response.OutputStream.Flush();

                // Lets the client take what was sent before the connection breaks.
                Thread.Sleep(300);
                context.Response.Abort();
                return;
            }

            context.Response.OutputStream.Write(_content, start, count);
            context.Response.Close();
        }
    }

    internal sealed class FixedProvider : IDistributionProvider
    {
        private readonly ImageInfo _image;

        public FixedProvider(ImageInfo image)
        {
            _image = image;
        }

        public string Id => "test";

        public string Name => "Test";

        public ImageInfo FindImage(string mirror, CancellationToken cancellation) => _image;

        public StagingContent BuildStaging(StagingRequest request) => new StagingContent();
    }

    public static class DownloadTests
    {
        private static readonly byte[] Content = Enumerable.Range(0, 300000).Select(i => (byte)(i * 31 % 253)).ToArray();

        private static Downloader Quiet() => new Downloader(line => { }) { TimeoutMilliseconds = 5000 };

        public static void DownloadsTheWholeFile()
        {
            using (TempFolder folder = Check.Folder())
            using (var server = new TestServer(Content))
            {
                long reported = 0;
                Quiet().Download(new[] { server.Address + "good/image.iso" }, folder.File("image.iso"),
                    (done, total) => reported = done, CancellationToken.None);

                Check.True(File.ReadAllBytes(folder.File("image.iso")).SequenceEqual(Content), "content");
                Check.Equal((long)Content.Length, reported, "last progress report");
                Check.True(!File.Exists(folder.File("image.iso.part")), "part file left behind");
            }
        }

        public static void ContinuesAfterADroppedConnection()
        {
            using (TempFolder folder = Check.Folder())
            using (var server = new TestServer(Content))
            {
                Quiet().Download(new[] { server.Address + "flaky/image.iso" }, folder.File("image.iso"),
                    null, CancellationToken.None);

                Check.True(File.ReadAllBytes(folder.File("image.iso")).SequenceEqual(Content), "content");
                Check.Equal(2, server.Ranges.Count, "requests");
                Check.True(server.Ranges[1] != null && server.Ranges[1] != "bytes=0-",
                    "the second request starts over instead of continuing");
            }
        }

        public static void ContinuesAPartLeftByAnEarlierRun()
        {
            using (TempFolder folder = Check.Folder())
            using (var server = new TestServer(Content))
            {
                File.WriteAllBytes(folder.File("image.iso.part"), Content.Take(1000).ToArray());

                Quiet().Download(new[] { server.Address + "good/image.iso" }, folder.File("image.iso"),
                    null, CancellationToken.None);

                Check.True(File.ReadAllBytes(folder.File("image.iso")).SequenceEqual(Content), "content");
                Check.Equal("bytes=1000-", server.Ranges[0], "range");
            }
        }

        public static void MovesOnToTheNextMirror()
        {
            using (TempFolder folder = Check.Folder())
            using (var server = new TestServer(Content))
            {
                Quiet().Download(new[] { server.Address + "missing/image.iso", server.Address + "good/image.iso" },
                    folder.File("image.iso"), null, CancellationToken.None);

                Check.True(File.ReadAllBytes(folder.File("image.iso")).SequenceEqual(Content), "content");
                Check.Equal(2, server.Ranges.Count, "a missing file is not asked for twice");
            }
        }

        public static void FailsWhenNoMirrorDelivers()
        {
            using (TempFolder folder = Check.Folder())
            using (var server = new TestServer(Content))
            {
                Check.Throws<IOException>(() => Quiet().Download(new[] { server.Address + "missing/image.iso" },
                    folder.File("image.iso"), null, CancellationToken.None), "download");
                Check.True(!File.Exists(folder.File("image.iso")), "target exists");
            }
        }

        public static void StopsWhenCancelled()
        {
            using (TempFolder folder = Check.Folder())
            using (var server = new TestServer(Content))
            using (var source = new CancellationTokenSource())
            {
                Check.Throws<OperationCanceledException>(() => Quiet().Download(
                    new[] { server.Address + "good/image.iso" }, folder.File("image.iso"),
                    (done, total) => source.Cancel(), source.Token), "download");
                Check.True(!File.Exists(folder.File("image.iso")), "target exists");
            }
        }

        public static void HashMatchesAKnownValue()
        {
            using (TempFolder folder = Check.Folder())
            {
                File.WriteAllText(folder.File("abc.txt"), "abc");

                Check.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
                    Sha256.OfFile(folder.File("abc.txt"), null, CancellationToken.None), "sha256 of abc");
            }
        }

        public static void StagesDownloadVerifyAndReuseTheCache()
        {
            using (TempFolder folder = Check.Folder())
            using (var server = new TestServer(Content))
            {
                File.WriteAllBytes(folder.File("content.bin"), Content);
                var image = new ImageInfo
                {
                    Version = "1", FileName = "image.iso",
                    Sha256 = Sha256.OfFile(folder.File("content.bin"), null, CancellationToken.None),
                    Urls = new[] { server.Address + "good/image.iso" },
                };
                string cache = Path.Combine(folder.Path, "cache");
                Directory.CreateDirectory(cache);
                File.WriteAllText(Path.Combine(cache, "older.iso"), "old release");

                InstallContext First() => new InstallContext { Plan = new InstallPlan(), Reporter = new RecordingReporter() };
                InstallContext context = First();
                var download = new DownloadStage(new FixedProvider(image), cache);

                Check.True(download.Run(context), "first run downloads");
                Check.True(new VerifyStage().Run(context), "verification");
                Check.True(!File.Exists(Path.Combine(cache, "older.iso")), "older image kept");

                int requests = server.Ranges.Count;
                Check.True(!download.Run(First()), "second run uses the cache");
                Check.Equal(requests, server.Ranges.Count, "requests after the second run");
            }
        }

        public static void AnImageWithTheWrongChecksumIsDeleted()
        {
            using (TempFolder folder = Check.Folder())
            using (var server = new TestServer(Content))
            {
                var image = new ImageInfo
                {
                    Version = "1", FileName = "image.iso", Sha256 = new string('0', 64),
                    Urls = new[] { server.Address + "good/image.iso" },
                };
                var context = new InstallContext { Plan = new InstallPlan(), Reporter = new RecordingReporter() };
                new DownloadStage(new FixedProvider(image), folder.Path).Run(context);

                Check.Throws<InstallException>(() => new VerifyStage().Run(context), "verification");
                Check.True(!File.Exists(folder.File("image.iso")), "image kept");
            }
        }
    }
}
