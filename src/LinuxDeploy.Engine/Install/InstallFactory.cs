using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using LinuxDeploy.Engine.Install.Stages;
using LinuxDeploy.Engine.Localization;
using LinuxDeploy.Engine.Platform;
using LinuxDeploy.Engine.Providers;
using LinuxDeploy.Engine.Providers.Arch;

namespace LinuxDeploy.Engine.Install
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

            UseServices(context, dryRun, reporter.Log);
            if (!dryRun)
            {
                context.Journal = new Journal(AppPaths.JournalFile);
                return context;
            }

            // A journal left by an earlier dry run describes nothing real.
            context.Journal = new Journal(AppPaths.DryRunJournalFile);
            context.Journal.Delete();
            return context;
        }

        // Real services, or for a dry run ones that read the real state but
        // change a copy in memory and log.
        private static void UseServices(InstallContext context, bool dryRun, Action<string> log)
        {
            var settings = new SystemSettings();
            var storage = new StorageService();
            if (!dryRun)
            {
                context.Storage = storage;
                context.Firmware = new FirmwareService();
                context.Settings = settings;
                return;
            }

            DiskLayout layout = storage.ReadLayout();

            // How far Windows can really shrink is only known with
            // administrator rights. A dry run assumes the best case: every
            // file can be moved out of the way.
            var drive = new DriveInfo(layout.WindowsDriveLetter + ":\\");
            long minimum = layout.Windows.Size - drive.TotalFreeSpace;
            log(string.Format(CultureInfo.InvariantCulture,
                "dry run: assuming Windows can shrink to {0} bytes; the real limit may be higher", minimum));

            context.Storage = new DryRunStorage(layout, minimum, AppPaths.DryRunStaging, log);
            context.Firmware = new DryRunFirmware(log);
            context.Settings = new DryRunSettings(settings, log);
        }

        /// <summary>
        /// Undoes what the journal records ("Remove Linux", RBK-2). A dry run
        /// works on a copy of the journal, so the real one stays in place.
        /// </summary>
        public static InstallResult Undo(bool dryRun, IInstallReporter reporter)
        {
            reporter.Log(dryRun ? "mode: dry run, nothing is changed" : "mode: real removal");
            var context = new InstallContext { DryRun = dryRun, Reporter = reporter };
            UseServices(context, dryRun, reporter.Log);

            var journal = new Journal(AppPaths.JournalFile);
            if (dryRun)
            {
                Directory.CreateDirectory(AppPaths.DryRunRoot);
                File.Copy(AppPaths.JournalFile, AppPaths.DryRunJournalFile, true);
                journal = new Journal(AppPaths.DryRunJournalFile);
            }

            IList<string> problems = Rollback.Run(journal, context.Storage, context.Firmware, context.Settings, reporter.Log);
            return new InstallResult
            {
                Outcome = problems.Count == 0 ? InstallOutcome.RolledBack : InstallOutcome.Failed,
                Message = problems.Count == 0 ? null : string.Join("\n", problems),
            };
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

            // A second run would add to the same journal, and removing Linux
            // later would then undo a mixture of the two.
            if (!dryRun && new Journal(AppPaths.JournalFile).Read().Count > 0)
            {
                reporter.Log("the journal still records an earlier installation; it has to be removed first");
                return new InstallResult { Outcome = InstallOutcome.Cancelled, Message = L.T("Install_Error_Earlier") };
            }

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
