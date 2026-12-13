using System;
using System.Globalization;
using System.IO;
using System.Net;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Payload;
using LinuxDeploy.App.Providers;

namespace LinuxDeploy.App.Install.Stages
{
    public static class StageIds
    {
        public const string Download = "download";
        public const string Verify = "verify";
        public const string Prepare = "prepare";
        public const string Shrink = "shrink";
        public const string Partitions = "partitions";
        public const string Files = "files";
        public const string BootEntry = "boot-entry";
        public const string Restart = "restart";
    }

    /// <summary>Names of the values stages pass on through the context.</summary>
    public static class ContextKeys
    {
        public const string Image = "image";
        public const string ImagePath = "image-path";
        public const string LinuxBoot = "linux-boot";
        public const string LinuxRoot = "linux-root";
        public const string Staging = "staging";
        public const string BootLoaderPath = "boot-loader-path";
    }

    /// <summary>Finds the current image and downloads it into the cache (INS-1).</summary>
    public sealed class DownloadStage : IInstallStage
    {
        private readonly IDistributionProvider _provider;
        private readonly string _cacheFolder;

        public DownloadStage(IDistributionProvider provider, string cacheFolder)
        {
            _provider = provider;
            _cacheFolder = cacheFolder;
        }

        public string Id => StageIds.Download;

        public bool ChangesSystem => false;

        public bool Run(InstallContext context)
        {
            ImageInfo image;
            try
            {
                image = _provider.FindImage(context.Plan.Mirror, context.Cancellation);
            }
            catch (Exception error) when (error is WebException || error is IOException || error is InvalidDataException)
            {
                throw new InstallException(L.T("Install_Error_ReleaseList"), error);
            }

            string target = Path.Combine(_cacheFolder, image.FileName);
            context.Items[ContextKeys.Image] = image;
            context.Items[ContextKeys.ImagePath] = target;
            context.Log("image: " + image.FileName + ", sha256 " + image.Sha256);

            Directory.CreateDirectory(_cacheFolder);
            RemoveOtherImages(target, context);

            // An image left by an earlier run is used again when it is intact (DST-5).
            if (File.Exists(target))
            {
                string cached = Sha256.OfFile(target, null, context.Cancellation);
                if (cached == image.Sha256)
                {
                    context.Log("the cached image is intact; nothing to download");
                    return false;
                }

                context.Log("the cached image is damaged; downloading again");
                File.Delete(target);
            }

            DateTime lastReport = DateTime.MinValue;
            void Report(long done, long total)
            {
                // A few updates per second are plenty for a progress bar.
                DateTime now = DateTime.UtcNow;
                if ((now - lastReport).TotalMilliseconds < 200 && done != total)
                {
                    return;
                }

                lastReport = now;
                context.Reporter.Progress(Id, total > 0 ? done / (double)total : -1,
                    total > 0
                        ? L.F("Install_Progress_Bytes", Megabytes(done), Megabytes(total))
                        : L.F("Install_Progress_BytesUnknown", Megabytes(done)));
            }

            try
            {
                new Downloader(context.Log).Download(image.Urls, target, Report, context.Cancellation);
            }
            catch (IOException error)
            {
                throw new InstallException(L.T("Install_Error_Download"), error);
            }

            return true;
        }

        // Images of older releases would otherwise pile up, each well over a gigabyte.
        private static void RemoveOtherImages(string keep, InstallContext context)
        {
            foreach (string file in Directory.GetFiles(Path.GetDirectoryName(keep), "*.iso*"))
            {
                bool isCurrent = string.Equals(file, keep, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(file, keep + ".part", StringComparison.OrdinalIgnoreCase);
                if (!isCurrent)
                {
                    context.Log("removing an older image: " + Path.GetFileName(file));
                    File.Delete(file);
                }
            }
        }

        private static string Megabytes(long bytes)
        {
            return (bytes / 1048576d).ToString("0", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Checks the image against the published checksum (INS-2).</summary>
    public sealed class VerifyStage : IInstallStage
    {
        public string Id => StageIds.Verify;

        public bool ChangesSystem => false;

        public bool Run(InstallContext context)
        {
            var image = (ImageInfo)context.Items[ContextKeys.Image];
            var path = (string)context.Items[ContextKeys.ImagePath];

            string actual = Sha256.OfFile(path,
                (done, total) => context.Reporter.Progress(Id, total > 0 ? done / (double)total : -1, null),
                context.Cancellation);
            context.Log("sha256 of the image: " + actual);

            if (actual != image.Sha256)
            {
                // A file that fails the check must not be picked up by a later run.
                File.Delete(path);
                throw new InstallException(L.T("Install_Error_Checksum"));
            }

            return true;
        }
    }
}
