using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using LinuxDeploy.App.Install;
using LinuxDeploy.App.Platform;

namespace LinuxDeploy.Tests
{
    /// <summary>A disk like the one the first device profile ships on.</summary>
    internal static class SampleDisk
    {
        public const long Mebibyte = 1L << 20;
        public const long Gibibyte = 1L << 30;

        public static DiskLayout Create()
        {
            var disk = new DiskLayout { DiskNumber = 0, Size = 954 * Gibibyte, SectorSize = 512 };
            disk.Partitions.Add(new PartitionInfo
            {
                Number = 1, Offset = Mebibyte, Size = 100 * Mebibyte,
                Type = PartitionTypes.EfiSystem, Id = Guid.NewGuid(),
            });
            disk.Partitions.Add(new PartitionInfo
            {
                Number = 2, Offset = 117 * Mebibyte, Size = 952 * Gibibyte,
                Type = PartitionTypes.BasicData, Id = Guid.NewGuid(), DriveLetter = 'C',
            });
            disk.Partitions.Add(new PartitionInfo
            {
                Number = 3, Offset = 117 * Mebibyte + 952 * Gibibyte, Size = 800 * Mebibyte,
                Type = new Guid("de94bba4-06d1-4d40-a16a-bfd50179d6ac"), Id = Guid.NewGuid(),
            });
            return disk;
        }
    }

    internal sealed class RecordingReporter : IInstallReporter
    {
        public List<string> Lines { get; } = new List<string>();

        public void StageChanged(string stageId, StageState state) => Lines.Add(stageId + ":" + state);

        public void Progress(string stageId, double fraction, string detail)
        {
        }

        public void Log(string line) => Lines.Add("log:" + line);
    }

    internal sealed class FakeSettings : ISystemSettings
    {
        public bool? FastStartup { get; private set; } = true;

        public void SetFastStartup(bool enabled) => FastStartup = enabled;

        public PowerState Power { get; set; } = new PowerState { OnMains = true, BatteryPercent = 80 };

        public PowerState ReadPower() => Power;

        public WifiNetwork ReadWifi(bool withKey) => null;

        public void Restart()
        {
        }
    }

    internal sealed class FakeStage : IInstallStage
    {
        private readonly Func<InstallContext, bool> _run;

        public FakeStage(string id, Func<InstallContext, bool> run)
        {
            Id = id;
            _run = run;
        }

        public string Id { get; }

        public bool Run(InstallContext context) => _run(context);
    }

    public static class PlanTests
    {
        public static void LinesRoundTrip()
        {
            var plan = new InstallPlan
            {
                UserName = "hsp", PasswordHash = "$6$salt$hash=with=equals", ComputerName = "tablet",
                Locale = "ko_KR", TimeZone = "Asia/Seoul", Keyboard = "kr", Desktop = "plasma",
                FileSystem = "ext4", LinuxBytes = 200 * SampleDisk.Gibibyte,
                WindowsVolumeBytes = 952 * SampleDisk.Gibibyte, TurnOffFastStartup = true, CopyWifi = true, SetUpWithClaude = true,
            };

            InstallPlan copy = InstallPlan.FromLines(plan.ToLines());

            Check.Equal(plan.PasswordHash, copy.PasswordHash, "hash");
            Check.Equal(plan.LinuxBytes, copy.LinuxBytes, "linux bytes");
            Check.Equal(null, copy.DeviceProfile, "profile");
            Check.True(copy.TurnOffFastStartup && copy.CopyWifi && copy.SetUpWithClaude, "flags");
            Check.Equal(string.Join("\n", plan.ToLines()), string.Join("\n", copy.ToLines()), "lines");
        }

        public static void SizesAddUp()
        {
            var plan = new InstallPlan { LinuxBytes = 200 * SampleDisk.Gibibyte };

            Check.Equal(201 * SampleDisk.Gibibyte, plan.ShrinkBytes, "shrink");
            Check.Equal(plan.ShrinkBytes,
                InstallPlan.LinuxBootBytes + plan.RootBytes + InstallPlan.StagingBytes, "partitions fill the freed space");
        }

        public static void UnknownKeyIsRejected()
        {
            Check.Throws<FormatException>(() => InstallPlan.FromLines(new[] { "surprise=1" }), "unknown key");
        }

        public static void ValidationKeepsWindowsItsReserve()
        {
            var plan = new InstallPlan { LinuxBytes = 30 * SampleDisk.Gibibyte, FileSystem = "ext4" };

            PlanBuilder.Validate(plan, 51 * SampleDisk.Gibibyte);
            Check.Throws<InvalidOperationException>(
                () => PlanBuilder.Validate(plan, 51 * SampleDisk.Gibibyte - 1), "one byte short");

            plan.LinuxBytes = 29 * SampleDisk.Gibibyte;
            Check.Throws<InvalidOperationException>(
                () => PlanBuilder.Validate(plan, 500 * SampleDisk.Gibibyte), "below the minimum");
        }

        public static void DescriptionLeavesOutTheHash()
        {
            var plan = new InstallPlan { PasswordHash = "$6$secret$value", LinuxBytes = 40 * SampleDisk.Gibibyte };

            Check.True(!PlanBuilder.Describe(plan).Any(line => line.Contains("secret")), "hash in description");
        }
    }

    public static class JournalTests
    {
        public static void EntriesRoundTrip()
        {
            using (TempFolder folder = Check.Folder())
            {
                var journal = new Journal(folder.File("journal.json"));
                journal.Append(JournalEntry.FastStartup, "previous", "1");
                journal.Append(JournalEntry.Shrink, "old-size", "100", "new-size", "60");

                IList<JournalEntry> entries = new Journal(journal.Path).Read();

                Check.Equal(2, entries.Count, "count");
                Check.Equal(JournalEntry.Shrink, entries[1].Kind, "kind");
                Check.Equal("100", entries[1]["old-size"], "value");
                Check.Equal(null, entries[1]["missing"], "missing key");
            }
        }

        public static void TornLastLineIsIgnored()
        {
            using (TempFolder folder = Check.Folder())
            {
                var journal = new Journal(folder.File("journal.json"));
                journal.Append(JournalEntry.FastStartup, "previous", "1");
                File.AppendAllText(journal.Path, "{\"kind\":\"shri");

                Check.Equal(1, journal.Read().Count, "count");
            }
        }
    }

    public static class RunnerTests
    {
        private static InstallContext Context(TempFolder folder, DiskLayout disk, RecordingReporter reporter,
            CancellationToken cancellation = default(CancellationToken))
        {
            return new InstallContext
            {
                Plan = new InstallPlan { LinuxBytes = 200 * SampleDisk.Gibibyte },
                DryRun = true,
                Storage = new DryRunStorage(disk, 300 * SampleDisk.Gibibyte, folder.File("staging"), reporter.Log),
                Firmware = new DryRunFirmware(reporter.Log),
                Settings = new FakeSettings(),
                Journal = new Journal(folder.File("journal.json")),
                Reporter = reporter,
                Cancellation = cancellation,
            };
        }

        public static void AllStagesRunInOrder()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                var stages = new IInstallStage[]
                {
                    new FakeStage("one", context => true),
                    new FakeStage("two", context => false),
                };

                InstallResult result = new InstallRunner(stages, key => key).Run(
                    Context(folder, SampleDisk.Create(), reporter));

                Check.Equal(InstallOutcome.Completed, result.Outcome, "outcome");
                Check.Equal("one:Running,one:Done,two:Running,two:Skipped",
                    string.Join(",", reporter.Lines.Where(line => !line.StartsWith("log:", StringComparison.Ordinal))), "states");
            }
        }

        public static void FailureBeforeAnyChangeOnlyCancels()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                var stages = new IInstallStage[]
                {
                    new FakeStage("download", context => throw new InstallException("no network")),
                    new FakeStage("shrink", context => throw new InvalidOperationException("must not run")),
                };

                InstallResult result = new InstallRunner(stages, key => key).Run(
                    Context(folder, SampleDisk.Create(), reporter));

                Check.Equal(InstallOutcome.Cancelled, result.Outcome, "outcome");
                Check.Equal("no network", result.Message, "message");
                Check.True(!reporter.Lines.Any(line => line.Contains("rollback")), "rollback ran");
            }
        }

        public static void FailureAfterChangesRollsBack()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                DiskLayout disk = SampleDisk.Create();
                long originalSize = disk.Windows.Size;
                InstallContext context = Context(folder, disk, reporter);
                var settings = (FakeSettings)context.Settings;

                var stages = new IInstallStage[]
                {
                    new FakeStage("prepare", c =>
                    {
                        c.Settings.SetFastStartup(false);
                        c.Journal.Append(JournalEntry.FastStartup, "previous", "1");
                        return true;
                    }),
                    new FakeStage("shrink", c =>
                    {
                        long target = originalSize - c.Plan.ShrinkBytes;
                        c.Storage.ResizeWindows(target);
                        c.Journal.Append(JournalEntry.Shrink, "old-size", originalSize.ToString(), "new-size", target.ToString());
                        return true;
                    }),
                    new FakeStage("partitions", c =>
                    {
                        PartitionInfo windows = c.Storage.ReadLayout().Windows;
                        PartitionInfo boot = c.Storage.CreatePartition(windows.End, InstallPlan.LinuxBootBytes, PartitionTypes.EfiSystem);
                        c.Journal.Append(JournalEntry.Partition, "role", "boot", "id", boot.Id.ToString());
                        throw new InstallException("disk full");
                    }),
                };

                InstallResult result = new InstallRunner(stages, key => key).Run(context);
                DiskLayout after = context.Storage.ReadLayout();

                Check.Equal(InstallOutcome.RolledBack, result.Outcome, "outcome");
                Check.Equal(3, after.Partitions.Count, "partition count");
                Check.Equal(originalSize, after.Windows.Size, "Windows size");
                Check.Equal(true, settings.FastStartup, "Fast Startup");
                Check.True(!context.Journal.Exists, "journal removed");
            }
        }

        public static void CancelBeforeChangesStops()
        {
            using (TempFolder folder = Check.Folder())
            using (var source = new CancellationTokenSource())
            {
                var reporter = new RecordingReporter();
                var stages = new IInstallStage[]
                {
                    new FakeStage("download", context =>
                    {
                        source.Cancel();
                        context.Cancellation.ThrowIfCancellationRequested();
                        return true;
                    }),
                    new FakeStage("shrink", context => throw new InvalidOperationException("must not run")),
                };

                InstallResult result = new InstallRunner(stages, key => key).Run(
                    Context(folder, SampleDisk.Create(), reporter, source.Token));

                Check.Equal(InstallOutcome.Cancelled, result.Outcome, "outcome");
            }
        }

        public static void RollbackSkipsPartitionsThatAreGone()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                InstallContext context = Context(folder, SampleDisk.Create(), reporter);
                context.Journal.Append(JournalEntry.Partition, "role", "staging", "id", Guid.NewGuid().ToString());

                IList<string> problems = Rollback.Run(context.Journal, context.Storage, context.Firmware,
                    context.Settings, reporter.Log);

                Check.Equal(0, problems.Count, "problems");
                Check.Equal(3, context.Storage.ReadLayout().Partitions.Count, "partition count");
            }
        }

        public static void RollbackKeepsWhatTheInstallerReported()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                DiskLayout disk = SampleDisk.Create();
                InstallContext context = Context(folder, disk, reporter);
                long originalSize = disk.Windows.Size;
                context.Storage.ResizeWindows(originalSize - 10 * SampleDisk.Gibibyte);
                PartitionInfo staging = context.Storage.CreatePartition(
                    context.Storage.ReadLayout().Windows.End, SampleDisk.Gibibyte, PartitionTypes.EfiSystem);
                context.Journal.Append(JournalEntry.Partition, "role", "staging", "id", staging.Id.ToString("D"),
                    "offset", staging.Offset.ToString(), "size", staging.Size.ToString());
                context.Journal.Append(JournalEntry.Staged, "id", staging.Id.ToString("D"));

                string state = System.IO.Path.Combine(context.Storage.Mount(staging.Id), "linuxdeploy");
                System.IO.Directory.CreateDirectory(state);
                System.IO.File.WriteAllText(System.IO.Path.Combine(state, "result.txt"), "status=failed\nstep=Connect to the network\n");
                System.IO.File.WriteAllText(System.IO.Path.Combine(state, "install.log"),
                    string.Join("\n", Enumerable.Range(1, 200).Select(number => "line " + number)));

                var lines = new List<string>();
                IList<string> problems = Rollback.Run(context.Journal, context.Storage, context.Firmware,
                    context.Settings, lines.Add);

                Check.Equal(0, problems.Count, "problems: " + string.Join("; ", problems));
                Check.True(lines.Contains("installer: status=failed"), "result");
                Check.True(lines.Contains("installer| line 200"), "end of the log");
                Check.True(!lines.Contains("installer| line 100"), "only the end of the log");
                Check.True(context.Storage.ReadLayout().Find(staging.Id) == null, "staging removed");
            }
        }

        public static void RollbackFindsAPartitionThatWasNeverRecorded()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                DiskLayout disk = SampleDisk.Create();
                long originalSize = disk.Windows.Size;
                InstallContext context = Context(folder, disk, reporter);

                // The program stopped between making the partition and writing down its identifier.
                long target = originalSize - 10 * SampleDisk.Gibibyte;
                context.Journal.Append(JournalEntry.Shrink, "old-size", originalSize.ToString(), "new-size", target.ToString());
                context.Storage.ResizeWindows(target);
                long offset = context.Storage.ReadLayout().Windows.End;
                context.Journal.Append(JournalEntry.PartitionPlanned, "role", "boot", "offset", offset.ToString(),
                    "size", SampleDisk.Gibibyte.ToString());
                context.Storage.CreatePartition(offset, SampleDisk.Gibibyte, PartitionTypes.EfiSystem);

                IList<string> problems = Rollback.Run(context.Journal, context.Storage, context.Firmware,
                    context.Settings, reporter.Log);

                Check.Equal(0, problems.Count, "problems: " + string.Join("; ", problems));
                Check.Equal(3, context.Storage.ReadLayout().Partitions.Count, "partition count");
                Check.Equal(originalSize, context.Storage.ReadLayout().Windows.Size, "Windows size");
                Check.True(!context.Journal.Exists, "journal removed");
            }
        }

        public static void RollbackReportsAPartitionSomeoneElsePutInItsPlace()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                DiskLayout disk = SampleDisk.Create();
                long originalSize = disk.Windows.Size;
                InstallContext context = Context(folder, disk, reporter);

                long target = originalSize - 10 * SampleDisk.Gibibyte;
                context.Journal.Append(JournalEntry.Shrink, "old-size", originalSize.ToString(), "new-size", target.ToString());
                context.Storage.ResizeWindows(target);
                long offset = context.Storage.ReadLayout().Windows.End;

                // Recorded under one identifier, but what is there now has another.
                context.Journal.Append(JournalEntry.Partition, "role", "root", "id", Guid.NewGuid().ToString(),
                    "offset", offset.ToString(), "size", (5 * SampleDisk.Gibibyte).ToString());
                PartitionInfo foreign = context.Storage.CreatePartition(offset, 5 * SampleDisk.Gibibyte,
                    PartitionTypes.LinuxFileSystem);

                IList<string> problems = Rollback.Run(context.Journal, context.Storage, context.Firmware,
                    context.Settings, reporter.Log);

                Check.Equal(2, problems.Count, "problems: " + string.Join("; ", problems));
                Check.True(context.Storage.ReadLayout().Find(foreign.Id) != null, "the foreign partition was deleted");
                Check.True(context.Journal.Exists, "the journal was removed although Windows is not whole again");
            }
        }

        public static void RollbackCanBeRepeatedOnceWindowsHasGrownBack()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                DiskLayout disk = SampleDisk.Create();
                long originalSize = disk.Windows.Size;
                InstallContext context = Context(folder, disk, reporter);

                long target = originalSize - 10 * SampleDisk.Gibibyte;
                context.Journal.Append(JournalEntry.Shrink, "old-size", originalSize.ToString(), "new-size", target.ToString());
                context.Storage.ResizeWindows(target);
                long offset = context.Storage.ReadLayout().Windows.End;
                PartitionInfo root = context.Storage.CreatePartition(offset, 5 * SampleDisk.Gibibyte,
                    PartitionTypes.LinuxFileSystem);
                context.Journal.Append(JournalEntry.Partition, "role", "root", "id", root.Id.ToString(),
                    "offset", offset.ToString(), "size", root.Size.ToString());

                // An earlier removal got this far and then kept the journal
                // because of some other problem.
                context.Storage.DeletePartition(root.Id);
                context.Storage.ResizeWindows(originalSize);

                IList<string> problems = Rollback.Run(context.Journal, context.Storage, context.Firmware,
                    context.Settings, reporter.Log);

                Check.Equal(0, problems.Count, "problems: " + string.Join("; ", problems));
                Check.True(!context.Journal.Exists, "the journal is still there");
            }
        }

        public static void RollbackLeavesAPartitionThatIsNotWhereItWasCreated()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                InstallContext context = Context(folder, SampleDisk.Create(), reporter);

                // A journal that names the recovery partition, with a made-up place.
                PartitionInfo recovery = context.Storage.ReadLayout().Partitions.Last();
                context.Journal.Append(JournalEntry.Partition, "role", "staging", "id", recovery.Id.ToString(),
                    "offset", (recovery.Offset - SampleDisk.Mebibyte).ToString(), "size", recovery.Size.ToString());

                IList<string> problems = Rollback.Run(context.Journal, context.Storage, context.Firmware,
                    context.Settings, reporter.Log);

                Check.Equal(1, problems.Count, "problems: " + string.Join("; ", problems));
                Check.Equal(3, context.Storage.ReadLayout().Partitions.Count, "partition count");
            }
        }

        public static void RollbackClearsTheOneTimeBootWheneverABootOptionWasMade()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                InstallContext context = Context(folder, SampleDisk.Create(), reporter);

                // Stopped after the selection was set but before that was written down.
                context.Journal.Append(JournalEntry.BootEntry, "number", "7");

                Rollback.Run(context.Journal, context.Storage, context.Firmware, context.Settings, reporter.Log);

                Check.True(reporter.Lines.Contains("log:would clear BootNext"), "BootNext was left set");
            }
        }

        public static void NewPartitionsMayNotOverlap()
        {
            using (TempFolder folder = Check.Folder())
            {
                var reporter = new RecordingReporter();
                InstallContext context = Context(folder, SampleDisk.Create(), reporter);
                PartitionInfo windows = context.Storage.ReadLayout().Windows;

                Check.Throws<InvalidOperationException>(
                    () => context.Storage.CreatePartition(windows.End - SampleDisk.Mebibyte, SampleDisk.Gibibyte, PartitionTypes.BasicData),
                    "overlap with Windows");
            }
        }
    }
}
