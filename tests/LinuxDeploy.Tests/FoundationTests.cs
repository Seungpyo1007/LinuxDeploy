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
                Number = 3, Offset = 953 * Gibibyte, Size = 800 * Mebibyte,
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

        public PowerState ReadPower() => new PowerState { OnMains = true, BatteryPercent = 80 };

        public WifiNetwork ReadWifi(bool withKey) => null;

        public void Restart()
        {
        }
    }

    internal sealed class FakeStage : IInstallStage
    {
        private readonly Func<InstallContext, bool> _run;

        public FakeStage(string id, bool changesSystem, Func<InstallContext, bool> run)
        {
            Id = id;
            ChangesSystem = changesSystem;
            _run = run;
        }

        public string Id { get; }

        public bool ChangesSystem { get; }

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
                WindowsVolumeBytes = 952 * SampleDisk.Gibibyte, TurnOffFastStartup = true, CopyWifi = true,
            };

            InstallPlan copy = InstallPlan.FromLines(plan.ToLines());

            Check.Equal(plan.PasswordHash, copy.PasswordHash, "hash");
            Check.Equal(plan.LinuxBytes, copy.LinuxBytes, "linux bytes");
            Check.Equal(null, copy.DeviceProfile, "profile");
            Check.True(copy.TurnOffFastStartup && copy.CopyWifi, "flags");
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
                journal.Append(JournalEntry.Started, "version", "0.1.0");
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

        public static void StartedAloneIsNotAChange()
        {
            using (TempFolder folder = Check.Folder())
            {
                var journal = new Journal(folder.File("journal.json"));
                journal.Append(JournalEntry.Started);
                Check.True(!Journal.HasChanges(journal.Read()), "started only");

                journal.Append(JournalEntry.FastStartup, "previous", "0");
                Check.True(Journal.HasChanges(journal.Read()), "with a change");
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
                    new FakeStage("one", false, context => true),
                    new FakeStage("two", true, context => false),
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
                    new FakeStage("download", false, context => throw new InstallException("no network")),
                    new FakeStage("shrink", true, context => throw new InvalidOperationException("must not run")),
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
                    new FakeStage("prepare", true, c =>
                    {
                        c.Settings.SetFastStartup(false);
                        c.Journal.Append(JournalEntry.FastStartup, "previous", "1");
                        return true;
                    }),
                    new FakeStage("shrink", true, c =>
                    {
                        long target = originalSize - c.Plan.ShrinkBytes;
                        c.Storage.ResizeWindows(target);
                        c.Journal.Append(JournalEntry.Shrink, "old-size", originalSize.ToString(), "new-size", target.ToString());
                        return true;
                    }),
                    new FakeStage("partitions", true, c =>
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
                    new FakeStage("download", false, context =>
                    {
                        source.Cancel();
                        context.Cancellation.ThrowIfCancellationRequested();
                        return true;
                    }),
                    new FakeStage("shrink", true, context => throw new InvalidOperationException("must not run")),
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
