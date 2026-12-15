using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Interop;
using LinuxDeploy.Engine.Localization;
using LinuxDeploy.Engine.Preflight;
using LinuxDeploy.Engine.Serve;

namespace LinuxDeploy.Engine
{
    /// <summary>
    /// The part of LinuxDeploy that works on the computer. It has no window:
    /// LinuxDeploy.exe shows what happens here.
    /// </summary>
    public static class Program
    {
        private const string ServeOption = "--serve";
        private const string PreflightReportOption = "--preflight-report";
        private const string LanguageOption = "--lang";

        // Ways to start it:
        //   --serve                    answers the window over standard input
        //                              and output
        //   --apply <pipe>             the elevated worker started by the
        //                              one above; not meant to be run by hand
        //   --preflight-report <file>  writes the system check to a file and
        //                              exits with 0 when nothing blocks
        [STAThread]
        public static int Main(string[] arguments)
        {
            var args = new List<string>(arguments);
            Safety.Configure(args);
            string language = TakeLanguage(args);
            Localizer.Instance.Language = language ?? Localizer.FallbackLanguage;

            if (args.Count == 1 && args[0] == ServeOption)
            {
                var text = new UTF8Encoding(false);
                using (var input = new StreamReader(Console.OpenStandardInput(), text))
                using (var output = new StreamWriter(Console.OpenStandardOutput(), text))
                {
                    new Session(input, output, new SessionHost(), language).Run();
                }

                return 0;
            }

            if (args.Count == 2 && args[0] == ElevatedWorker.ApplyOption)
            {
                return ElevatedWorker.Run(args[1]);
            }

            return args.Count == 2 && args[0] == PreflightReportOption ? WriteReport(args[1]) : 2;
        }

        private static int WriteReport(string path)
        {
            try
            {
                var checks = PreflightEvaluator.Evaluate(NativeCore.RunPreflight());
                string text = PreflightReportFormatter.Format(NativeCore.Version, checks);
                File.WriteAllText(path, text, new UTF8Encoding(false));
                return checks.Any(check => check.Status == CheckStatus.Blocked) ? 1 : 0;
            }
            catch (Exception)
            {
                return 3;
            }
        }

        // Removes "--lang <code>" from the arguments and returns the code, or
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
    }
}
