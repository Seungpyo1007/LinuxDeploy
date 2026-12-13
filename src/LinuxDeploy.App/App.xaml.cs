using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using LinuxDeploy.App.Install;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Preflight;

namespace LinuxDeploy.App
{
    public partial class App : Application
    {
        private const string PreflightReportOption = "--preflight-report";
        private const string LanguageOption = "--lang";
        private const string InstanceName = @"Local\LinuxDeploy.Instance";

        // Held for as long as the window is open (SAF-4).
        private Mutex _instance;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            var args = new List<string>(e.Args);
            Safety.Configure(args);
            string language = TakeLanguage(args);
            if (args.Count > 0)
            {
                // Reports are written in English unless a language is asked for.
                Localizer.Instance.Language = language ?? Localizer.FallbackLanguage;
                Shutdown(RunCommandLine(args));
                return;
            }

            Localizer.Instance.Language = language ?? Localizer.DetectLanguage();

            _instance = new Mutex(true, InstanceName, out bool first);
            if (!first)
            {
                MessageBox.Show(L.T("App_AlreadyRunning"), "LinuxDeploy", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown(0);
                return;
            }

            new MainWindow().Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _instance?.Dispose();
            base.OnExit(e);
        }

        // Removes `--lang <code>` from the arguments and returns the code, or
        // null when it is absent or not a supported language.
        private static string TakeLanguage(List<string> args)
        {
            int position = args.IndexOf(LanguageOption);
            if (position < 0 || position + 1 >= args.Count)
            {
                return null;
            }

            string code = args[position + 1];
            args.RemoveRange(position, 2);
            return Localizer.Languages.Any(option => option.Code == code) ? code : null;
        }

        // Modes without a window:
        //   --preflight-report <file>  writes the preflight result to a file
        //                              and exits with 0 when nothing blocks
        //   --apply <pipe>             the elevated worker started by the
        //                              window; not meant to be run by hand
        private static int RunCommandLine(List<string> args)
        {
            if (args.Count == 2 && args[0] == ElevatedWorker.ApplyOption)
            {
                return ElevatedWorker.Run(args[1]);
            }

            if (args.Count != 2 || args[0] != PreflightReportOption)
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
