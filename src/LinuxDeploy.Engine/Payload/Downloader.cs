using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace LinuxDeploy.Engine.Payload
{
    /// <summary>
    /// Downloads one file from a list of mirrors (INS-1). An interrupted
    /// download continues where it stopped, also on another mirror and after
    /// the program was closed: the unfinished file is kept next to the
    /// target with the extension ".part".
    /// </summary>
    public sealed class Downloader
    {
        private const int BufferSize = 1 << 16;

        private readonly Action<string> _log;

        public Downloader(Action<string> log)
        {
            _log = log;
        }

        /// <summary>How often each mirror is tried before the next one.</summary>
        public int AttemptsPerMirror { get; set; } = 3;

        public int TimeoutMilliseconds { get; set; } = 30000;

        /// <param name="progress">Receives bytes so far and the total, or -1 when unknown.</param>
        public void Download(IList<string> urls, string target, Action<long, long> progress,
            CancellationToken cancellation)
        {
            string part = target + ".part";
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            Exception last = null;

            foreach (string url in urls)
            {
                for (int attempt = 1; attempt <= AttemptsPerMirror; attempt++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    try
                    {
                        _log("download: " + url + " (attempt " + attempt + ")");
                        Fetch(url, part, progress, cancellation);
                        if (File.Exists(target))
                        {
                            File.Delete(target);
                        }

                        File.Move(part, target);
                        return;
                    }
                    catch (Exception error) when (error is WebException || error is IOException)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        last = error;
                        _log("download: " + error.Message);

                        // A mirror that does not have the file will not get it by asking again.
                        if (IsMissing(error))
                        {
                            break;
                        }
                    }
                }
            }

            throw new IOException("No mirror delivered the file.", last);
        }

        private void Fetch(string url, string part, Action<long, long> progress, CancellationToken cancellation)
        {
            long have = File.Exists(part) ? new FileInfo(part).Length : 0;

            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = TimeoutMilliseconds;
            request.ReadWriteTimeout = TimeoutMilliseconds;
            request.UserAgent = "LinuxDeploy";
            if (have > 0)
            {
                request.AddRange(have);
            }

            using (cancellation.Register(request.Abort))
            {
                HttpWebResponse response;
                try
                {
                    response = (HttpWebResponse)request.GetResponse();
                }
                catch (WebException error) when (have > 0 && StatusOf(error) == HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    // The kept part is not a prefix of this file; start over.
                    File.Delete(part);
                    throw new IOException("The unfinished download could not be continued.", error);
                }

                using (response)
                {
                    bool resumed = response.StatusCode == HttpStatusCode.PartialContent;
                    if (!resumed)
                    {
                        have = 0;
                    }

                    long total = response.ContentLength >= 0 ? have + response.ContentLength : -1;
                    using (Stream input = response.GetResponseStream())
                    using (var output = new FileStream(part, resumed ? FileMode.Append : FileMode.Create,
                        FileAccess.Write, FileShare.None))
                    {
                        var buffer = new byte[BufferSize];
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            output.Write(buffer, 0, read);
                            have += read;
                            progress?.Invoke(have, total);
                        }
                    }

                    if (total >= 0 && have != total)
                    {
                        throw new IOException(string.Format(CultureInfo.InvariantCulture,
                            "The connection closed after {0} of {1} bytes.", have, total));
                    }
                }
            }
        }

        private static HttpStatusCode? StatusOf(Exception error)
        {
            return (error as WebException)?.Response is HttpWebResponse response ? response.StatusCode : (HttpStatusCode?)null;
        }

        private static bool IsMissing(Exception error)
        {
            HttpStatusCode? status = StatusOf(error);
            return status == HttpStatusCode.NotFound || status == HttpStatusCode.Forbidden
                || status == HttpStatusCode.Gone;
        }
    }

    /// <summary>SHA-256 of a file (INS-2).</summary>
    public static class Sha256
    {
        /// <summary>Returns the hash as lowercase hexadecimal.</summary>
        public static string OfFile(string path, Action<long, long> progress, CancellationToken cancellation)
        {
            using (var hash = SHA256.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            {
                var buffer = new byte[1 << 20];
                long total = stream.Length;
                long done = 0;
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    hash.TransformBlock(buffer, 0, read, null, 0);
                    done += read;
                    progress?.Invoke(done, total);
                }

                hash.TransformFinalBlock(buffer, 0, 0);
                return ToHex(hash.Hash);
            }
        }

        public static string ToHex(byte[] bytes)
        {
            var text = new StringBuilder(bytes.Length * 2);
            foreach (byte value in bytes)
            {
                text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }
    }
}
