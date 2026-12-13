using System;
using System.Collections.Generic;
using System.Threading;
using LinuxDeploy.App.Platform;

namespace LinuxDeploy.App.Install
{
    public enum StageState
    {
        Waiting = 0,
        Running = 1,
        Done = 2,
        Skipped = 3,
        Failed = 4,
    }

    public enum InstallOutcome
    {
        /// <summary>Every stage finished; the computer is ready to restart.</summary>
        Completed = 0,

        /// <summary>Stopped before anything was changed.</summary>
        Cancelled = 1,

        /// <summary>Stopped after changes were made, and all of them were undone.</summary>
        RolledBack = 2,

        /// <summary>Stopped, and some changes could not be undone. The journal is kept.</summary>
        Failed = 3,
    }

    public sealed class InstallResult
    {
        public InstallOutcome Outcome { get; set; }

        /// <summary>Text for the user explaining a stop, or null.</summary>
        public string Message { get; set; }
    }

    /// <summary>Receives progress. Called from the thread that runs the stages.</summary>
    public interface IInstallReporter
    {
        void StageChanged(string stageId, StageState state);

        /// <summary><paramref name="fraction"/> is 0 to 1, or negative when unknown.</summary>
        void Progress(string stageId, double fraction, string detail);

        /// <summary>Technical line for the log file, in English.</summary>
        void Log(string line);
    }

    /// <summary>
    /// A failure with a message for the user, already in their language.
    /// Anything else thrown by a stage is reported as an unexpected error.
    /// </summary>
    public sealed class InstallException : Exception
    {
        public InstallException(string message)
            : base(message)
        {
        }

        public InstallException(string message, Exception inner)
            : base(message, inner)
        {
        }
    }

    /// <summary>What the stages share.</summary>
    public sealed class InstallContext
    {
        public InstallPlan Plan { get; set; }

        public bool DryRun { get; set; }

        public IStorageService Storage { get; set; }

        public IFirmwareService Firmware { get; set; }

        public ISystemSettings Settings { get; set; }

        public Journal Journal { get; set; }

        public IInstallReporter Reporter { get; set; }

        public CancellationToken Cancellation { get; set; }

        /// <summary>Values one stage leaves for a later one, such as the image path.</summary>
        public IDictionary<string, object> Items { get; } = new Dictionary<string, object>();

        public void Log(string line) => Reporter.Log(line);
    }

    public interface IInstallStage
    {
        string Id { get; }

        /// <summary>
        /// True from the first stage that changes the computer. Cancelling or
        /// failing at or after such a stage runs rollback (INS-8).
        /// </summary>
        bool ChangesSystem { get; }

        /// <summary>Returns false when the stage had nothing to do.</summary>
        bool Run(InstallContext context);
    }

    /// <summary>Runs the stages in order and undoes them when one stops.</summary>
    public sealed class InstallRunner
    {
        private readonly IList<IInstallStage> _stages;
        private readonly Func<string, string> _translate;

        /// <param name="stages">Stages in the order they run.</param>
        /// <param name="translate">Looks up user-visible text by key.</param>
        public InstallRunner(IList<IInstallStage> stages, Func<string, string> translate)
        {
            _stages = stages;
            _translate = translate;
        }

        public InstallResult Run(InstallContext context)
        {
            bool changed = false;
            foreach (IInstallStage stage in _stages)
            {
                if (context.Cancellation.IsCancellationRequested)
                {
                    return Stop(context, changed, _translate("Install_Cancelled"));
                }

                context.Reporter.StageChanged(stage.Id, StageState.Running);
                context.Log("stage " + stage.Id + ": start");
                changed |= stage.ChangesSystem;

                try
                {
                    bool ran = stage.Run(context);
                    context.Reporter.StageChanged(stage.Id, ran ? StageState.Done : StageState.Skipped);
                    context.Log("stage " + stage.Id + ": " + (ran ? "done" : "skipped"));
                }
                catch (OperationCanceledException)
                {
                    context.Reporter.StageChanged(stage.Id, StageState.Failed);
                    return Stop(context, changed, _translate("Install_Cancelled"));
                }
                catch (InstallException error)
                {
                    context.Reporter.StageChanged(stage.Id, StageState.Failed);
                    context.Log("stage " + stage.Id + ": failed: " + Describe(error));
                    return Stop(context, changed, error.Message);
                }
                catch (Exception error)
                {
                    context.Reporter.StageChanged(stage.Id, StageState.Failed);
                    context.Log("stage " + stage.Id + ": unexpected: " + error);
                    return Stop(context, changed, _translate("Install_Error_Unexpected") + " " + error.Message);
                }
            }

            return new InstallResult { Outcome = InstallOutcome.Completed };
        }

        private static InstallResult Stop(InstallContext context, bool changed, string message)
        {
            if (!changed)
            {
                context.Journal.Delete();
                return new InstallResult { Outcome = InstallOutcome.Cancelled, Message = message };
            }

            context.Log("undoing the changes made so far");
            IList<string> problems = Rollback.Run(context.Journal, context.Storage, context.Firmware,
                context.Settings, context.Log);
            return new InstallResult
            {
                Outcome = problems.Count == 0 ? InstallOutcome.RolledBack : InstallOutcome.Failed,
                Message = message,
            };
        }

        private static string Describe(Exception error)
        {
            return error.InnerException == null ? error.Message : error.Message + " (" + error.InnerException + ")";
        }
    }
}
