using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using LinuxDeploy.Engine.Localization;

namespace LinuxDeploy.Engine.Install
{
    /// <summary>
    /// Runs a real installation in a second, elevated copy of the program
    /// (REV-6). The window stays unelevated; it hands the plan to the worker
    /// through a named pipe, so the password hash never touches the disk,
    /// and gets progress back the same way.
    ///
    /// Messages are lines of tab-separated fields:
    ///   window to worker: the plan lines, or the single line "rollback",
    ///                     then "."; later "cancel"
    ///   worker to window: stage, progress, log and finally result
    /// </summary>
    public static class ElevatedWorker
    {
        public const string ApplyOption = "--apply";

        /// <summary>Request that undoes the journal instead of installing.</summary>
        public const string RollbackRequest = "rollback";

        private const string EndOfPlan = ".";
        private const string Cancel = "cancel";
        private const int ConnectTimeoutMilliseconds = 60000;
        private const int UserDeclinedElevation = 1223;

        /// <summary>The window the administrator prompt belongs to; without it the prompt can stay behind.</summary>
        public static IntPtr Window { get; set; }

        /// <summary>Window side: starts the worker and relays its progress.</summary>
        /// <param name="request">The lines of a plan, or <see cref="RollbackRequest"/> alone.</param>
        public static InstallResult Launch(IList<string> request, IInstallReporter reporter, CancellationToken cancellation)
        {
            string name = "LinuxDeploy." + Guid.NewGuid().ToString("N");
            using (var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous))
            {
                var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location)
                {
                    Arguments = string.Join(" ", ApplyOption, name, "--lang", Localizer.Instance.Language, Safety.UnlockOption),
                    UseShellExecute = true,
                    Verb = "runas",
                    ErrorDialog = Window != IntPtr.Zero,
                    ErrorDialogParentHandle = Window,
                };

                try
                {
                    using (Process.Start(start))
                    {
                    }
                }
                catch (Win32Exception error) when (error.NativeErrorCode == UserDeclinedElevation)
                {
                    return new InstallResult { Outcome = InstallOutcome.Cancelled, Message = L.T("Install_Error_Elevation") };
                }

                IAsyncResult waiting = pipe.BeginWaitForConnection(null, null);
                if (!waiting.AsyncWaitHandle.WaitOne(ConnectTimeoutMilliseconds))
                {
                    return new InstallResult { Outcome = InstallOutcome.Cancelled, Message = L.T("Install_Error_Worker") };
                }

                pipe.EndWaitForConnection(waiting);

                var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                var reader = new StreamReader(pipe, Encoding.UTF8);
                foreach (string line in request)
                {
                    writer.WriteLine(Escape(line));
                }

                writer.WriteLine(EndOfPlan);

                using (cancellation.Register(() => TryWrite(writer, Cancel)))
                {
                    string message;
                    while ((message = reader.ReadLine()) != null)
                    {
                        string[] fields = Split(message);
                        switch (fields[0])
                        {
                            case "stage":
                                reporter.StageChanged(fields[1], (StageState)int.Parse(fields[2], CultureInfo.InvariantCulture));
                                break;
                            case "progress":
                                reporter.Progress(fields[1], double.Parse(fields[2], CultureInfo.InvariantCulture),
                                    fields[3].Length == 0 ? null : fields[3]);
                                break;
                            case "log":
                                reporter.Log(fields[1]);
                                break;
                            case "result":
                                return new InstallResult
                                {
                                    Outcome = (InstallOutcome)int.Parse(fields[1], CultureInfo.InvariantCulture),
                                    Message = fields[2].Length == 0 ? null : fields[2],
                                };
                        }
                    }
                }

                // The worker went away without a result. What it changed is
                // in the journal, and the manage view offers to undo it.
                return new InstallResult { Outcome = InstallOutcome.Failed, Message = L.T("Install_Error_Worker") };
            }
        }

        /// <summary>Worker side: the body of <c>LinuxDeploy.Engine.exe --apply &lt;pipe&gt;</c>.</summary>
        public static int Run(string pipeName)
        {
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
            {
                return 2;
            }

            using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
            using (var cancellation = new CancellationTokenSource())
            {
                pipe.Connect(ConnectTimeoutMilliseconds);
                var reader = new StreamReader(pipe, Encoding.UTF8);
                var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };

                var lines = new List<string>();
                string line;
                while ((line = reader.ReadLine()) != null && line != EndOfPlan)
                {
                    lines.Add(Unescape(line));
                }

                bool rollback = lines.Count == 1 && lines[0] == RollbackRequest;
                InstallPlan plan = rollback ? null : InstallPlan.FromLines(lines);

                // The only message after the plan is a request to stop. A
                // closed pipe means the window is gone, which stops too.
                var listener = new Thread(() =>
                {
                    try
                    {
                        reader.ReadLine();
                    }
                    catch (Exception)
                    {
                        // Closing the pipe at the end ends this read in one
                        // of several ways; none of them may end the process.
                    }

                    try
                    {
                        cancellation.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                        // The installation had already finished.
                    }
                })
                {
                    IsBackground = true,
                };
                listener.Start();

                InstallResult result;
                using (var reporter = new LoggingReporter(new PipeReporter(writer), rollback ? "remove" : "install"))
                {
                    try
                    {
                        result = rollback
                            ? InstallFactory.Undo(Safety.DryRun, reporter)
                            : InstallFactory.Run(plan, Safety.DryRun, reporter, cancellation.Token);
                    }
                    catch (Exception error)
                    {
                        reporter.Log("unexpected: " + error);
                        result = new InstallResult
                        {
                            Outcome = InstallOutcome.Failed,
                            Message = L.T("Install_Error_Unexpected") + " " + error.Message,
                        };
                    }
                }

                TryWrite(writer, Join("result", ((int)result.Outcome).ToString(CultureInfo.InvariantCulture),
                    result.Message ?? string.Empty));
                try
                {
                    // The window must have read the result before the pipe closes.
                    pipe.WaitForPipeDrain();
                }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException)
                {
                    // The window is gone.
                }

                return result.Outcome == InstallOutcome.Completed || (rollback && result.Outcome == InstallOutcome.RolledBack) ? 0 : 1;
            }
        }

        private static void TryWrite(StreamWriter writer, string line)
        {
            try
            {
                lock (writer)
                {
                    writer.WriteLine(line);
                }
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException)
            {
                // The other side is gone; there is nobody left to tell.
            }
        }

        public static string Join(params string[] fields)
        {
            var escaped = new string[fields.Length];
            for (int i = 0; i < fields.Length; i++)
            {
                escaped[i] = Escape(fields[i]);
            }

            return string.Join("\t", escaped);
        }

        public static string[] Split(string line)
        {
            string[] fields = line.Split('\t');
            for (int i = 0; i < fields.Length; i++)
            {
                fields[i] = Unescape(fields[i]);
            }

            return fields;
        }

        private static string Escape(string text)
        {
            return text.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", string.Empty).Replace("\n", "\\n");
        }

        private static string Unescape(string text)
        {
            var result = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\\' || i + 1 == text.Length)
                {
                    result.Append(text[i]);
                    continue;
                }

                char next = text[++i];
                result.Append(next == 't' ? '\t' : next == 'n' ? '\n' : next);
            }

            return result.ToString();
        }

        private sealed class PipeReporter : IInstallReporter
        {
            private readonly StreamWriter _writer;

            public PipeReporter(StreamWriter writer)
            {
                _writer = writer;
            }

            public void StageChanged(string stageId, StageState state)
            {
                TryWrite(_writer, Join("stage", stageId, ((int)state).ToString(CultureInfo.InvariantCulture)));
            }

            public void Progress(string stageId, double fraction, string detail)
            {
                TryWrite(_writer, Join("progress", stageId, fraction.ToString("R", CultureInfo.InvariantCulture),
                    detail ?? string.Empty));
            }

            public void Log(string line) => TryWrite(_writer, Join("log", line));
        }
    }
}
