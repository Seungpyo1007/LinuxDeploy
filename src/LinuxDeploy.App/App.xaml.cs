using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Preflight;

namespace LinuxDeploy.App
{
    public partial class App : Application
    {
        private const string PreflightReportOption = "--preflight-report";
        private const string LanguageOption = "--lang";

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            var args = new List<string>(e.Args);
            string language = TakeLanguage(args);
            if (args.Count > 0)
            {
                // Reports are written in English unless a language is asked for.
                Localizer.Instance.Language = language ?? Localizer.FallbackLanguage;
                Shutdown(RunCommandLine(args));
                return;
            }

            Localizer.Instance.Language = language ?? Localizer.DetectLanguage();
            new MainWindow().Show();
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

        // Headless mode: `LinuxDeploy.exe --preflight-report <file>` writes the
        // preflight result to a file and exits with 0 when nothing blocks.
        private static int RunCommandLine(List<string> args)
        {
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
