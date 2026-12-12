using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Preflight;

namespace LinuxDeploy.App
{
    public partial class App : Application
    {
        private const string PreflightReportOption = "--preflight-report";

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            if (e.Args.Length > 0)
            {
                Shutdown(RunCommandLine(e.Args));
                return;
            }

            new MainWindow().Show();
        }

        // Headless mode: `LinuxDeploy.exe --preflight-report <file>` writes the
        // preflight result to a file and exits with 0 when nothing blocks.
        private static int RunCommandLine(string[] args)
        {
            if (args.Length != 2 || args[0] != PreflightReportOption)
            {
                return 2;
            }

            try
            {
                var checks = PreflightEvaluator.Evaluate(NativeCore.RunPreflight());
                string text = PreflightReportFormatter.Format(NativeCore.Version, checks);
                File.WriteAllText(args[1], text, new UTF8Encoding(false));
                return checks.Any(check => check.Status == CheckStatus.Blocked) ? 1 : 0;
            }
            catch (Exception)
            {
                return 3;
            }
        }
    }
}
