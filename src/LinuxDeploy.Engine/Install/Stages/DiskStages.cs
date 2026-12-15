using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using LinuxDeploy.Engine.Localization;
using LinuxDeploy.Engine.Payload;
using LinuxDeploy.Engine.Platform;
using LinuxDeploy.Engine.Providers;

namespace LinuxDeploy.Engine.Install.Stages
{
    internal static class Sizes
    {
        public const long Alignment = InstallPlan.Mebibyte;

        /// <summary>How far the disk may differ from the plan before a stage stops (SAF-3).</summary>
        public const long Tolerance = 64 * InstallPlan.Mebibyte;

        public static long AlignDown(long value) => value / Alignment * Alignment;

        public static long AlignUp(long value) => AlignDown(value + Alignment - 1);

        public static string Gib(long bytes)
        {
            return (bytes / (double)InstallPlan.Gibibyte).ToString("0.#", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Last checks before the first change, then the Windows settings the
    /// installation needs (INS-3, INS-11).
    /// </summary>
    public sealed class PrepareStage : IInstallStage
    {
        public const int MinimumBatteryPercent = 30;

        public string Id => StageIds.Prepare;

        public bool Run(InstallContext context)
        {
            PowerState power = context.Settings.ReadPower();
            context.Log(string.Format(CultureInfo.InvariantCulture, "power: mains {0}, battery {1}%",
                power.OnMains, power.BatteryPercent));
            if (power.OnMains == false && power.BatteryPercent >= 0 && power.BatteryPercent < MinimumBatteryPercent)
            {
                throw new InstallException(L.F("Install_Error_Battery", MinimumBatteryPercent));
            }

            // A drive that BitLocker protects must be suspended for the
            // restart, which is not implemented; the real run stops here.
            if (context.Plan.BitLockerOn)
            {
                if (!context.DryRun)
                {
                    throw new InstallException(L.T("Install_Error_BitLocker"));
                }

                context.Log("BitLocker is on: a real installation would stop here");
            }

            if (!context.Plan.TurnOffFastStartup || context.Settings.FastStartup != true)
            {
                return true;
            }

            // Recorded first: if the program dies right after the change,
            // rollback still knows the setting was on.
            context.Journal.Append(JournalEntry.FastStartup, "previous", "1");
            context.Settings.SetFastStartup(false);
            return true;
        }
    }

    /// <summary>Makes the Windows volume smaller (INS-4, DSK-4, DSK-8).</summary>
    public sealed class ShrinkStage : IInstallStage
    {
        private const int MostFilesMoved = 8;

        // Keeps what is moved clear of the new end of the volume.
        private const long MoveMargin = InstallPlan.Gibibyte;

        public string Id => StageIds.Shrink;

        public bool Run(InstallContext context)
        {
            PartitionInfo windows = context.Storage.ReadLayout().Windows
                ?? throw new InstallException(L.T("Install_Error_LayoutChanged"));

            // The file system is a little smaller than its partition.
            long difference = windows.Size - context.Plan.WindowsVolumeBytes;
            if (difference < 0 || difference > Sizes.Tolerance)
            {
                context.Log(string.Format(CultureInfo.InvariantCulture,
                    "the Windows partition has {0} bytes, the plan was made for {1}", windows.Size, context.Plan.WindowsVolumeBytes));
                throw new InstallException(L.T("Install_Error_LayoutChanged"));
            }

            long target = Sizes.AlignDown(windows.Size - context.Plan.ShrinkBytes);
            long minimum = context.Storage.GetMinimumWindowsSize();
            context.Log(string.Format(CultureInfo.InvariantCulture,
                "Windows partition: {0} bytes now, {1} wanted, {2} is the smallest possible", windows.Size, target, minimum));

            // Files Windows does not move by itself limit how far the volume
            // shrinks. Those of NTFS can be moved for it, one after another:
            // Windows only ever names the last one.
            string file = null;
            for (int attempt = 0; target < minimum; attempt++)
            {
                string before = file;
                file = context.DryRun ? null : UnmovableFile.Find(windows.DriveLetter, context.Log);
                context.Log("the file in the way: " + (file ?? "not known"));
                if (attempt == MostFilesMoved || file == before || !TryMove(context, windows.DriveLetter, file, target))
                {
                    long possible = windows.Size - minimum - InstallPlan.LinuxBootBytes;
                    string advice = UnmovableFile.Advice(file);
                    throw new InstallException(L.F("Install_Error_Shrink", Sizes.Gib(Math.Max(possible, 0)))
                        + (advice == null ? string.Empty : "\n" + advice));
                }

                minimum = context.Storage.GetMinimumWindowsSize();
                context.Log(string.Format(CultureInfo.InvariantCulture, "{0} is the smallest possible now", minimum));
            }

            context.Journal.Append(JournalEntry.Shrink,
                "old-size", windows.Size.ToString(CultureInfo.InvariantCulture),
                "new-size", target.ToString(CultureInfo.InvariantCulture));
            context.Storage.ResizeWindows(target);
            return true;
        }

        private static bool TryMove(InstallContext context, char driveLetter, string file, long target)
        {
            if (!VolumeFiles.IsFileSystemFile(file))
            {
                return false;
            }

            try
            {
                return VolumeFiles.MoveBetween(driveLetter, file, 0, target - MoveMargin, context.Log) > 0;
            }
            catch (Exception error)
            {
                context.Log("it could not be moved: " + error.Message);
                return false;
            }
        }
    }

    /// <summary>Creates the three partitions in the space Windows gave up (INS-5).</summary>
    public sealed class PartitionStage : IInstallStage
    {
        // Enough for the base system even if the freed space came out a little short.
        private const long MinimumRootBytes = 20 * InstallPlan.Gibibyte;

        public string Id => StageIds.Partitions;

        public bool Run(InstallContext context)
        {
            DiskLayout layout = context.Storage.ReadLayout();
            PartitionInfo windows = layout.Windows ?? throw new InstallException(L.T("Install_Error_LayoutChanged"));

            long start = Sizes.AlignUp(windows.End);
            long end = Sizes.AlignDown(layout.FreeEndAfter(windows));
            long available = end - start;
            context.Log(string.Format(CultureInfo.InvariantCulture,
                "free space behind Windows: {0} bytes from offset {1}", available, start));

            if (available < context.Plan.ShrinkBytes - Sizes.Tolerance)
            {
                throw new InstallException(L.T("Install_Error_LayoutChanged"));
            }

            // Boot, root, staging, in this order and without gaps. Root gets
            // what the plan says, or a little less when the freed space came
            // out short; space that was already free before stays unused.
            long rootStart = start + InstallPlan.LinuxBootBytes;
            long stagingStart = end - InstallPlan.StagingBytes;
            long rootSize = Math.Min(stagingStart - rootStart, context.Plan.RootBytes);
            if (rootSize < MinimumRootBytes)
            {
                throw new InstallException(L.T("Install_Error_LayoutChanged"));
            }

            stagingStart = rootStart + rootSize;

            Create(context, ContextKeys.LinuxBoot, "boot", start, InstallPlan.LinuxBootBytes, PartitionTypes.EfiSystem);
            Create(context, ContextKeys.LinuxRoot, "root", rootStart, rootSize, PartitionTypes.LinuxFileSystem);
            Create(context, ContextKeys.Staging, "staging", stagingStart, InstallPlan.StagingBytes, PartitionTypes.BasicData);
            return true;
        }

        private static void Create(InstallContext context, string key, string role, long offset, long size, Guid type)
        {
            // Where it will be goes in first: if anything fails between the
            // partition appearing and its identifier being written down,
            // rollback still finds it by its place.
            context.Journal.Append(JournalEntry.PartitionPlanned,
                "role", role,
                "offset", offset.ToString(CultureInfo.InvariantCulture),
                "size", size.ToString(CultureInfo.InvariantCulture));
            PartitionInfo created = context.Storage.CreatePartition(offset, size, type);
            context.Journal.Append(JournalEntry.Partition,
                "role", role,
                "id", created.Id.ToString("D"),
                "offset", created.Offset.ToString(CultureInfo.InvariantCulture),
                "size", created.Size.ToString(CultureInfo.InvariantCulture));
            context.Items[key] = created;
        }
    }

    /// <summary>Formats the staging partition and fills it with the installer (INS-5).</summary>
    public sealed class FilesStage : IInstallStage
    {
        private const string FallbackLabel = "LDSTAGING";

        // A dry run lists large files instead of copying them.
        private const long DryRunCopyLimit = InstallPlan.Mebibyte;

        // Room FAT32 needs for its own tables, on top of the files.
        private const long FileSystemOverhead = 64 * InstallPlan.Mebibyte;

        private static readonly Regex FatLabel = new Regex("^[A-Z0-9_-]{1,11}$");

        private readonly IDistributionProvider _provider;

        public FilesStage(IDistributionProvider provider)
        {
            _provider = provider;
        }

        public string Id => StageIds.Files;

        public bool Run(InstallContext context)
        {
            var staging = (PartitionInfo)context.Items[ContextKeys.Staging];
            var imagePath = (string)context.Items[ContextKeys.ImagePath];

            IsoReader image;
            try
            {
                image = new IsoReader(imagePath);
            }
            catch (InvalidDataException error)
            {
                throw new InstallException(L.T("Install_Error_ImageLayout"), error);
            }

            using (image)
            {
                long total = image.Files.Sum(file => file.Size);
                context.Log(string.Format(CultureInfo.InvariantCulture,
                    "image: {0} files, {1} bytes, label \"{2}\"", image.Files.Count, total, image.VolumeLabel));
                if (total + FileSystemOverhead > staging.Size)
                {
                    throw new InstallException(L.T("Install_Error_ImageTooLarge"));
                }

                StagingContent content = _provider.BuildStaging(new StagingRequest
                {
                    Plan = context.Plan,
                    ImagePaths = image.Files.Select(file => file.Path).ToList(),
                    ReadImageFile = path => image.ReadAll(image.Find(path)),
                    LinuxBoot = (PartitionInfo)context.Items[ContextKeys.LinuxBoot],
                    LinuxRoot = (PartitionInfo)context.Items[ContextKeys.LinuxRoot],
                    Staging = staging,
                    WindowsEfi = context.Storage.ReadLayout().EfiSystem,
                    Wifi = ReadWifi(context),
                    Redact = context.DryRun,
                });
                context.Items[ContextKeys.BootLoaderPath] = content.BootLoaderPath;

                // The live image may look for its medium by this label.
                string label = FatLabel.IsMatch(image.VolumeLabel) ? image.VolumeLabel : FallbackLabel;
                context.Storage.FormatFat32(staging.Id, label);

                string root = context.Storage.Mount(staging.Id);
                bool copied = false;
                try
                {
                    if (context.DryRun)
                    {
                        ClearDryRunFolder(root);
                    }

                    CopyImage(context, image, content, root, total);
                    foreach (KeyValuePair<string, byte[]> file in content.Files)
                    {
                        string target = TargetPath(root, file.Key);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        File.WriteAllBytes(target, file.Value);
                        context.Log("wrote " + file.Key + " (" + file.Value.Length + " bytes)");
                    }

                    copied = true;
                }
                finally
                {
                    try
                    {
                        context.Storage.Unmount(staging.Id);
                    }
                    catch (Exception error) when (!copied)
                    {
                        // The copy already failed; that is the error to report.
                        context.Log("unmounting failed as well: " + error.Message);
                    }
                }
            }

            context.Journal.Append(JournalEntry.Staged, "id", staging.Id.ToString("D"));
            return true;
        }

        private void CopyImage(InstallContext context, IsoReader image, StagingContent content, string root, long total)
        {
            long done = 0;
            long skipped = 0;
            foreach (IsoFile file in image.Files)
            {
                context.Cancellation.ThrowIfCancellationRequested();

                // Files the provider replaces are written from its version.
                if (!content.Files.ContainsKey(file.Path))
                {
                    if (context.DryRun && file.Size > DryRunCopyLimit)
                    {
                        skipped += file.Size;
                    }
                    else
                    {
                        string target = TargetPath(root, file.Path);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            image.CopyTo(file, output, null, context.Cancellation);
                        }
                    }
                }

                done += file.Size;
                context.Reporter.Progress(Id, total > 0 ? done / (double)total : -1, null);
            }

            if (skipped > 0)
            {
                context.Log(string.Format(CultureInfo.InvariantCulture,
                    "would copy {0} more bytes of large image files", skipped));
            }
        }

        private static WifiNetwork ReadWifi(InstallContext context)
        {
            if (!context.Plan.CopyWifi)
            {
                return null;
            }

            WifiNetwork network = context.Settings.ReadWifi(true);
            if (network == null || network.Unsupported)
            {
                // Not fatal: a cable or phone tethering still gets the installer online.
                context.Log("the Wi-Fi network could not be handed over; the installer needs another connection");
                return null;
            }

            context.Log("handing over the Wi-Fi network (" + network.Name.Length + " characters in its name)");
            return network;
        }

        // Keeps a path from the image inside the folder it is copied to.
        private static string TargetPath(string root, string relative)
        {
            string[] parts = relative.Split('/');
            char[] invalid = Path.GetInvalidFileNameChars();
            if (parts.Any(part => part.Length == 0 || part == "." || part == ".." || part.IndexOfAny(invalid) >= 0))
            {
                throw new InstallException(L.T("Install_Error_ImageLayout"));
            }

            return Path.Combine(new[] { root }.Concat(parts).ToArray());
        }

        // Only ever the dry-run folder, so files from an earlier run do not linger.
        private static void ClearDryRunFolder(string folder)
        {
            if (!string.Equals(Path.GetFullPath(folder), Path.GetFullPath(AppPaths.DryRunStaging),
                StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }

            Directory.CreateDirectory(folder);
        }
    }

    /// <summary>Registers the installer for the next start only (INS-6).</summary>
    public sealed class BootEntryStage : IInstallStage
    {
        public const string Description = "LinuxDeploy installer";

        public string Id => StageIds.BootEntry;

        public bool Run(InstallContext context)
        {
            DiskLayout layout = context.Storage.ReadLayout();
            Guid stagingId = ((PartitionInfo)context.Items[ContextKeys.Staging]).Id;
            PartitionInfo staging = layout.Find(stagingId) ?? throw new InstallException(L.T("Install_Error_LayoutChanged"));
            var loader = (string)context.Items[ContextKeys.BootLoaderPath];

            int number = context.Firmware.CreateBootEntry(Description, layout, staging, loader);
            context.Journal.Append(JournalEntry.BootEntry, "number", number.ToString(CultureInfo.InvariantCulture));

            // The boot order is left alone: if the installer does not start,
            // or stops, the next start is Windows again.
            context.Firmware.SetBootNext(number);
            context.Journal.Append(JournalEntry.BootNext, "number", number.ToString(CultureInfo.InvariantCulture));
            return true;
        }
    }
}
