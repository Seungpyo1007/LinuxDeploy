using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Install.Stages;
using LinuxDeploy.Engine.Interop;
using LinuxDeploy.Engine.Localization;
using LinuxDeploy.Engine.Payload;
using LinuxDeploy.Engine.Platform;
using LinuxDeploy.Engine.Providers;
using LinuxDeploy.Engine.Providers.Arch;

namespace LinuxDeploy.Tests
{
    /// <summary>The Arch provider with the image served from this computer.</summary>
    internal sealed class LocalArchProvider : IDistributionProvider
    {
        private readonly ArchProvider _arch = new ArchProvider(url => null);
        private readonly ImageInfo _image;

        public LocalArchProvider(ImageInfo image)
        {
            _image = image;
        }

        public string Id => _arch.Id;

        public string Name => _arch.Name;

        public ImageInfo FindImage(string mirror, CancellationToken cancellation) => _image;

        public StagingContent BuildStaging(StagingRequest request) => _arch.BuildStaging(request);
    }

    /// <summary>A complete dry run against a made-up disk and a made-up image.</summary>
    internal sealed class Pipeline : IDisposable
    {
        private readonly TempFolder _folder = Check.Folder();
        private readonly TestServer _server;

        public Pipeline()
        {
            string iso = _folder.File("source.iso");
            IsoBuilder.Write(iso, "ARCH_202612", Samples.ImageFiles());
            _server = new TestServer(File.ReadAllBytes(iso));

            var image = new ImageInfo
            {
                Version = "2026.12.01", FileName = "archlinux-test.iso",
                Sha256 = Sha256.OfFile(iso, null, CancellationToken.None),
                Urls = new[] { _server.Address + "good/archlinux-test.iso" },
            };
            var provider = new LocalArchProvider(image);

            Disk = SampleDisk.Create();
            Plan = Samples.Request().Plan;
            Plan.WindowsVolumeBytes = Disk.Windows.Size - 4 * SampleDisk.Mebibyte;
            Plan.TurnOffFastStartup = true;

            Stages = new IInstallStage[]
            {
                new DownloadStage(provider, _folder.File("cache")),
                new VerifyStage(),
                new PrepareStage(),
                new ShrinkStage(),
                new PartitionStage(),
                new FilesStage(provider),
                new BootEntryStage(),
            };
        }

        public DiskLayout Disk { get; }

        public InstallPlan Plan { get; }

        public IList<IInstallStage> Stages { get; }

        public RecordingReporter Reporter { get; } = new RecordingReporter();

        public FakeSettings Settings { get; } = new FakeSettings();

        public long MinimumWindowsSize { get; set; } = 300 * SampleDisk.Gibibyte;

        public InstallContext Context { get; private set; }

        public string Staging => _folder.File("staging");

        public InstallResult Run()
        {
            Context = new InstallContext
            {
                Plan = Plan,
                DryRun = true,
                Storage = new DryRunStorage(Disk, MinimumWindowsSize, Staging, Reporter.Log),
                Firmware = new DryRunFirmware(Reporter.Log),
                Settings = Settings,
                Journal = new Journal(_folder.File("journal.json")),
                Reporter = Reporter,
                Cancellation = CancellationToken.None,
            };
            return new InstallRunner(Stages, key => key).Run(Context);
        }

        public void Dispose()
        {
            _server.Dispose();
            _folder.Dispose();
        }
    }

    public static class PipelineTests
    {
        public static void DryRunGoesThroughEveryStage()
        {
            using (var pipeline = new Pipeline())
            {
                InstallResult result = pipeline.Run();
                Check.Equal(InstallOutcome.Completed, result.Outcome, "outcome: " + result.Message);

                DiskLayout after = pipeline.Context.Storage.ReadLayout();
                PartitionInfo windows = after.Windows;
                List<PartitionInfo> created = after.Partitions.OrderBy(p => p.Offset).Skip(2).Take(3).ToList();

                Check.Equal(6, after.Partitions.Count, "partition count");
                Check.Equal(pipeline.Disk.Windows.Size - pipeline.Plan.ShrinkBytes, windows.Size, "Windows size");
                Check.Equal(windows.End, created[0].Offset, "boot starts where Windows ends");
                Check.Equal(InstallPlan.LinuxBootBytes, created[0].Size, "boot size");
                Check.Equal(PartitionTypes.EfiSystem, created[0].Type, "boot type");
                Check.Equal(created[0].End, created[1].Offset, "root follows boot");
                Check.Equal(pipeline.Plan.RootBytes, created[1].Size, "root size");
                Check.Equal(PartitionTypes.LinuxFileSystem, created[1].Type, "root type");
                Check.Equal(created[1].End, created[2].Offset, "staging follows root");
                Check.Equal(InstallPlan.StagingBytes, created[2].Size, "staging size");
                Check.Equal(pipeline.Disk.Partitions[2].Offset, created[2].End, "staging ends where the next partition starts");

                Check.Equal("fast-startup,shrink,partition-planned,partition,partition-planned,partition,partition-planned,partition,staged,boot-entry,boot-next",
                    string.Join(",", pipeline.Context.Journal.Read().Select(entry => entry.Kind)), "journal");
                Check.Equal(false, pipeline.Settings.FastStartup, "Fast Startup");
                Check.True(pipeline.Reporter.Lines.Any(line => line.Contains("would set BootNext")), "BootNext was not logged");
            }
        }

        public static void DryRunBuildsTheStagingFiles()
        {
            using (var pipeline = new Pipeline())
            {
                pipeline.Run();
                string staging = pipeline.Staging;
                PartitionInfo root = pipeline.Context.Storage.ReadLayout().Partitions.OrderBy(p => p.Offset).ElementAt(3);

                string config = File.ReadAllText(Path.Combine(staging, "linuxdeploy", "config.env"));
                Check.True(config.Contains("LD_ROOT_PARTUUID='" + root.Id.ToString("D") + "'"), "root id in the settings");
                Check.True(config.Contains("LD_ROOT_BYTES='" + root.Size + "'"), "root size in the settings");
                Check.True(config.Contains("LD_HASH='" + ArchProvider.Redacted + "'"), "hash is not redacted");
                Check.True(!config.Contains(pipeline.Plan.PasswordHash), "hash on disk");

                Check.True(File.Exists(Path.Combine(staging, "linuxdeploy", "install.sh")), "script");
                Check.True(File.Exists(Path.Combine(staging, "EFI", "BOOT", "BOOTx64.EFI")), "loader");
                Check.True(File.Exists(Path.Combine(staging, "boot", "2026-12-01-12-00-00-00.uuid")), "marker file");
                Check.True(File.ReadAllText(Path.Combine(staging, "loader", "entries", "01-archiso-x86_64-linux.conf"))
                    .Contains("script=/run/archiso/bootmnt/linuxdeploy/install.sh"), "boot entry");
                Check.True(File.ReadAllBytes(Path.Combine(staging, "arch", "x86_64", "airootfs.sfs"))
                    .SequenceEqual(Samples.ImageFiles()["arch/x86_64/airootfs.sfs"]), "image file content");
            }
        }

        public static void ShrinkingPastTheLimitStopsAndUndoes()
        {
            using (var pipeline = new Pipeline())
            {
                pipeline.MinimumWindowsSize = pipeline.Disk.Windows.Size - 100 * SampleDisk.Gibibyte;

                InstallResult result = pipeline.Run();

                Check.Equal(InstallOutcome.RolledBack, result.Outcome, "outcome");
                Check.Equal(L.F("Install_Error_Shrink", 99), result.Message, "message");
                Check.Equal(3, pipeline.Context.Storage.ReadLayout().Partitions.Count, "partition count");
                Check.Equal(pipeline.Disk.Windows.Size, pipeline.Context.Storage.ReadLayout().Windows.Size, "Windows size");
                Check.Equal(true, pipeline.Settings.FastStartup, "Fast Startup put back");
                Check.True(!pipeline.Context.Journal.Exists, "journal left behind");
            }
        }

        public static void ADiskThatChangedSinceThePlanStopsBeforeAnyChange()
        {
            using (var pipeline = new Pipeline())
            {
                pipeline.Plan.WindowsVolumeBytes -= SampleDisk.Gibibyte;
                pipeline.Plan.TurnOffFastStartup = false;

                InstallResult result = pipeline.Run();

                Check.Equal(InstallOutcome.Cancelled, result.Outcome, "outcome");
                Check.Equal(L.T("Install_Error_LayoutChanged"), result.Message, "message");
                Check.Equal(pipeline.Disk.Windows.Size, pipeline.Context.Storage.ReadLayout().Windows.Size, "Windows size");
            }
        }

        public static void ALowBatteryStopsBeforeAnyChange()
        {
            using (var pipeline = new Pipeline())
            {
                pipeline.Settings.Power = new PowerState { OnMains = false, BatteryPercent = 29 };

                InstallResult result = pipeline.Run();

                Check.Equal(InstallOutcome.Cancelled, result.Outcome, "outcome");
                Check.Equal(true, pipeline.Settings.FastStartup, "Fast Startup untouched");
                Check.True(!pipeline.Reporter.Lines.Contains("shrink:Running"), "shrink started");
            }
        }

        public static void BitLockerOnlyStopsARealRun()
        {
            using (var pipeline = new Pipeline())
            {
                pipeline.Plan.BitLockerOn = true;
                Check.Equal(InstallOutcome.Completed, pipeline.Run().Outcome, "dry run");

                pipeline.Context.DryRun = false;
                Check.Throws<InstallException>(() => new PrepareStage().Run(pipeline.Context), "real run");
            }
        }

        public static void AnImageLargerThanTheStagingPartitionIsRefused()
        {
            using (var pipeline = new Pipeline())
            {
                pipeline.Run();
                var staging = (PartitionInfo)pipeline.Context.Items[ContextKeys.Staging];
                staging.Size = 1024;

                Check.Throws<InstallException>(() => pipeline.Stages[5].Run(pipeline.Context), "files stage");
            }
        }
    }

    public static class FirmwareTests
    {
        public static void BootOptionMatchesTheSpecification()
        {
            BootTarget target = BootTarget.Create(6, 0x800, 0x1000, new Guid("00112233-4455-6677-8899-aabbccddeeff"));

            byte[] option = NativeCore.BuildBootOption("LD", target, @"\A.EFI");

            // Worked out by hand from the UEFI specification: load option
            // header, description, hard drive node, file path node, end node.
            const string expected =
                "01000000" + "4000" + "4C0044000000" +
                "04012A00" + "06000000" + "0008000000000000" + "0010000000000000" +
                "33221100554477668899AABBCCDDEEFF" + "02" + "02" +
                "04041200" + "5C0041002E004500460049000000" +
                "7FFF0400";
            Check.Equal(expected, BitConverter.ToString(option).Replace("-", string.Empty), "bytes");
        }

        public static void BootOptionNeedsARealPartition()
        {
            BootTarget none = BootTarget.Create(0, 0x800, 0x1000, Guid.NewGuid());
            BootTarget empty = BootTarget.Create(6, 0x800, 0, Guid.NewGuid());

            Check.Throws<InvalidOperationException>(() => NativeCore.BuildBootOption("LD", none, @"\A.EFI"), "partition zero");
            Check.Throws<InvalidOperationException>(() => NativeCore.BuildBootOption("LD", empty, @"\A.EFI"), "empty partition");
        }

        public static void ThePartitionNumberIsItsPlaceInTheTableOnTheDisk()
        {
            foreach (int sectorSize in new[] { 512, 4096 })
            {
                var wanted = new Guid("48696676-ae0a-4bd9-aaba-79af48396344");
                var disk = new byte[sectorSize * 40];
                Encoding.ASCII.GetBytes("EFI PART").CopyTo(disk, sectorSize);
                BitConverter.GetBytes(2UL).CopyTo(disk, sectorSize + 72);
                BitConverter.GetBytes(128U).CopyTo(disk, sectorSize + 80);
                BitConverter.GetBytes(128U).CopyTo(disk, sectorSize + 84);

                // Places 1 to 3 and 5 are used, 4 is empty, the wanted one is 6.
                foreach (int place in new[] { 1, 2, 3, 5 })
                {
                    Guid.NewGuid().ToByteArray().CopyTo(disk, sectorSize * 2 + (place - 1) * 128 + 16);
                }

                wanted.ToByteArray().CopyTo(disk, sectorSize * 2 + 5 * 128 + 16);

                Check.Equal(6, GptTable.FindNumber(new MemoryStream(disk), sectorSize, wanted), "place, sector size " + sectorSize);
                Check.Throws<InvalidDataException>(
                    () => GptTable.FindNumber(new MemoryStream(disk), sectorSize, Guid.NewGuid()), "a partition that is not there");
            }

            Check.Throws<InvalidDataException>(
                () => GptTable.FindNumber(new MemoryStream(new byte[512 * 40]), 512, Guid.NewGuid()), "a disk without the table");
        }

        public static void TargetUsesSectorsNotBytes()
        {
            var disk = new DiskLayout { SectorSize = 4096 };
            var partition = new PartitionInfo { Number = 3, Offset = 8192, Size = 40960, Id = Guid.NewGuid() };

            BootTarget target = FirmwareService.Target(disk, partition);

            Check.Equal(2UL, target.StartLba, "start");
            Check.Equal(10UL, target.SizeLba, "size");
        }
    }

    public static class PlatformTests
    {
        public static void WorkerMessagesSurviveSpecialCharacters()
        {
            string[] fields = ElevatedWorker.Split(ElevatedWorker.Join("log", "tab\there", "line\nbreak \\ slash", string.Empty));

            Check.Equal(4, fields.Length, "field count");
            Check.Equal("tab\there", fields[1], "tab");
            Check.Equal("line\nbreak \\ slash", fields[2], "newline and backslash");
            Check.Equal(string.Empty, fields[3], "empty field");
        }

        public static void AFileInTheWayOfShrinkingComesWithAdvice()
        {
            Check.Equal(L.T("Install_Shrink_Restart"),
                UnmovableFile.Advice(@"\$Extend\$Deleted\000800000007CBBE19D545FA::$DATA"), "deleted file still in use");
            Check.Equal(L.T("Install_Shrink_RestorePoint"),
                UnmovableFile.Advice(@"\System Volume Information\{0a9b}{3808}::$DATA"), "restore point");
            Check.Equal(L.F("Install_Shrink_File", @"\pagefile.sys::$DATA"),
                UnmovableFile.Advice(@"\pagefile.sys::$DATA"), "any other file");
            Check.Equal(null, UnmovableFile.Advice(null), "nothing known");
        }

        public static void FreeSpaceIsFoundInTheVolumeMap()
        {
            // Clusters 0-3 used, 4-5 free, 6-7 used, 8-12 free, 13-15 used.
            var map = new byte[] { 0xCF, 0xE0 };

            Check.True(VolumeFiles.FindFree(map, 16, 0, 2, out long start, out long length), "two clusters");
            Check.Equal(4L, start, "first run that is long enough");
            VolumeFiles.FindFree(map, 16, 0, 4, out start, out length);
            Check.Equal("8 4", start + " " + length, "a longer run");
            VolumeFiles.FindFree(map, 16, 0, 9, out start, out length);
            Check.Equal("8 5", start + " " + length, "the longest when none is long enough");
            VolumeFiles.FindFree(map, 16, 10, 2, out start, out length);
            Check.Equal("10 2", start + " " + length, "not before the place asked for");
            Check.True(!VolumeFiles.FindFree(new byte[] { 0xFF }, 8, 0, 1, out start, out length), "a full volume");
        }

        public static void OnlyFilesOfTheFileSystemAreMoved()
        {
            Check.True(VolumeFiles.IsFileSystemFile(@"\$Mft::$BITMAP"), "file table");
            Check.True(!VolumeFiles.IsFileSystemFile(@"\$Extend\$Deleted\0008::$DATA"), "deleted file");
            Check.True(!VolumeFiles.IsFileSystemFile(@"\pagefile.sys::$DATA"), "page file");
            Check.True(!VolumeFiles.IsFileSystemFile(null), "nothing known");
        }

        public static void TheRealDiskCanBeRead()
        {
            DiskLayout layout = new StorageService().ReadLayout();

            Check.True(layout.Windows != null, "the Windows partition was not found");
            Check.True(layout.Size > layout.Windows.Size, "disk size");
            Check.True(layout.SectorSize == 512 || layout.SectorSize == 4096, "sector size " + layout.SectorSize);
            for (int i = 1; i < layout.Partitions.Count; i++)
            {
                Check.True(layout.Partitions[i].Offset >= layout.Partitions[i - 1].End, "partitions overlap or are unsorted");
            }

            Check.True(layout.FreeEndAfter(layout.Windows) >= layout.Windows.End, "free space behind Windows");
        }

        public static void APartitionAtTheVeryEndHasNoSpaceBehindIt()
        {
            var disk = new DiskLayout { Size = 100 * SampleDisk.Gibibyte };
            var last = new PartitionInfo { Number = 1, Offset = SampleDisk.Mebibyte, Size = 100 * SampleDisk.Gibibyte - 2 * SampleDisk.Mebibyte + 4096 };
            disk.Partitions.Add(last);

            Check.Equal(last.End, disk.FreeEndAfter(last), "end of the free space");
        }

        public static void WifiProfilesAreReadCarefully()
        {
            string Profile(string authentication, string key)
            {
                return "<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\">"
                    + "<name>home</name><MSM><security><authEncryption><authentication>" + authentication
                    + "</authentication><encryption>AES</encryption></authEncryption>" + key + "</security></MSM></WLANProfile>";
            }

            const string plain = "<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>secret key</keyMaterial></sharedKey>";
            const string encrypted = "<sharedKey><keyType>passPhrase</keyType><protected>true</protected><keyMaterial>0100AB</keyMaterial></sharedKey>";

            var personal = new WifiNetwork { Name = "home" };
            Wlan.ReadProfile(Profile("WPA2PSK", plain), personal, true);
            Check.Equal("secret key", personal.Key, "key");
            Check.True(!personal.Unsupported && !personal.UsesSae, "WPA2 personal");

            var nameOnly = new WifiNetwork { Name = "home" };
            Wlan.ReadProfile(Profile("WPA2PSK", encrypted), nameOnly, false);
            Check.True(nameOnly.Key == null && !nameOnly.Unsupported, "name without the key");

            var locked = new WifiNetwork { Name = "home" };
            Wlan.ReadProfile(Profile("WPA2PSK", encrypted), locked, true);
            Check.True(locked.Key == null && locked.Unsupported, "encrypted key");

            var sae = new WifiNetwork { Name = "home" };
            Wlan.ReadProfile(Profile("WPA3SAE", plain), sae, true);
            Check.True(sae.UsesSae && sae.Key == "secret key", "WPA3 personal");

            var enterprise = new WifiNetwork { Name = "work" };
            Wlan.ReadProfile(Profile("WPA2", string.Empty), enterprise, true);
            Check.True(enterprise.Unsupported, "enterprise network");

            var open = new WifiNetwork { Name = "cafe" };
            Wlan.ReadProfile(Profile("open", string.Empty), open, true);
            Check.True(!open.Unsupported && open.Key == null, "open network");
        }
    }
}
