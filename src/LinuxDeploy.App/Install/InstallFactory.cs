using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using LinuxDeploy.App.Install.Stages;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Platform;
using LinuxDeploy.App.Providers;
using LinuxDeploy.App.Providers.Arch;

namespace LinuxDeploy.App.Install
{
    /// <summary>Puts stages and services together for a real run or a dry run.</summary>
    public static class InstallFactory
    {
        public static IDistributionProvider Provider(string id)
        {
            if (id == "arch")
            {
                return new ArchProvider();
            }

            throw new InvalidOperationException("Unknown distribution: " + id);
        }

        /// <summary>The stages in the order they run.</summary>
        public static IList<IInstallStage> Stages(IDistributionProvider provider)
        {
            return new IInstallStage[]
            {
                new DownloadStage(provider, AppPaths.Cache),
                new VerifyStage(),
                new PrepareStage(),
                new ShrinkStage(),
                new PartitionStage(),
                new FilesStage(provider),
                new BootEntryStage(),
            };
        }

        public static InstallContext Context(InstallPlan plan, bool dryRun, IInstallReporter reporter,
            CancellationToken cancellation)
        {
            var context = new InstallContext
            {
                Plan = plan,
                DryRun = dryRun,
                Reporter = reporter,
                Cancellation = cancellation,
            };

            var settings = new SystemSettings();
            var storage = new StorageService();
            if (!dryRun)
            {
                context.Storage = storage;
                context.Firmware = new FirmwareService();
                context.Settings = settings;
                context.Journal = new Journal(AppPaths.JournalFile);
                return context;
            }

            DiskLayout layout = storage.ReadLayout();

            // How far Windows can really shrink is only known with
            // administrator rights. A dry run assumes the best case: every
            // file can be moved out of the way.
            var drive = new DriveInfo(layout.WindowsDriveLetter + ":\\");
            long minimum = layout.Windows.Size - drive.TotalFreeSpace;
            reporter.Log(string.Format(CultureInfo.InvariantCulture,
                "dry run: assuming Windows can shrink to {0} bytes; the real limit may be higher", minimum));

            // A journal left by an earlier dry run describes nothing real.
            var journal = new Journal(AppPaths.DryRunJournalFile);
            journal.Delete();

            context.Storage = new DryRunStorage(layout, minimum, AppPaths.DryRunStaging, reporter.Log);
            context.Firmware = new DryRunFirmware(reporter.Log);
            context.Settings = new DryRunSettings(settings, reporter.Log);
            context.Journal = journal;
            return context;
        }

        /// <summary>Runs an installation in this process.</summary>
        public static InstallResult Run(InstallPlan plan, bool dryRun, IInstallReporter reporter,
            CancellationToken cancellation)
        {
            foreach (string line in PlanBuilder.Describe(plan))
            {
                reporter.Log("plan: " + line);
            }

            reporter.Log(dryRun ? "mode: dry run, nothing is changed" : "mode: real installation");
            InstallContext context = Context(plan, dryRun, reporter, cancellation);
            return new InstallRunner(Stages(Provider(plan.Provider)), L.T).Run(context);
        }
    }

    /// <summary>Writes log lines to a file and passes everything on.</summary>
    public sealed class LoggingReporter : IInstallReporter, IDisposable
    {
        private readonly IInstallReporter _next;
        private readonly StreamWriter _writer;
        private readonly object _gate = new object();

        public LoggingReporter(IInstallReporter next, string prefix)
        {
            _next = next;
            Directory.CreateDirectory(AppPaths.Logs);
            LogFile = Path.Combine(AppPaths.Logs,
                prefix + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".log");
            _writer = new StreamWriter(LogFile, false, new UTF8Encoding(false)) { AutoFlush = true };
        }

        public string LogFile { get; }

        public void StageChanged(string stageId, StageState state) => _next?.StageChanged(stageId, state);

        public void Progress(string stageId, double fraction, string detail) => _next?.Progress(stageId, fraction, detail);

        public void Log(string line)
        {
            lock (_gate)
            {
                _writer.WriteLine(DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " " + line);
            }

            _next?.Log(line);
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _writer.Dispose();
            }
        }
    }
}
