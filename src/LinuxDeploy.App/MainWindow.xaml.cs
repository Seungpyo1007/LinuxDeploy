using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Preflight;

namespace LinuxDeploy.App
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            CoreVersionText.Text = "Core " + NativeCore.Version;
            RunPreflight();
        }

        private void OnCheckAgain(object sender, RoutedEventArgs e)
        {
            RunPreflight();
        }

        private void RunPreflight()
        {
            IReadOnlyList<PreflightCheck> checks;
            try
            {
                checks = PreflightEvaluator.Evaluate(NativeCore.RunPreflight());
            }
            catch (Exception error)
            {
                CheckList.ItemsSource = null;
                SummaryText.Text = "The system could not be checked: " + error.Message;
                return;
            }

            CheckList.ItemsSource = checks;
            SummaryText.Text = Summarize(checks);
        }

        private static string Summarize(IReadOnlyList<PreflightCheck> checks)
        {
            int blocked = checks.Count(check => check.Status == CheckStatus.Blocked);
            int warnings = checks.Count(check => check.Status == CheckStatus.Warning);

            if (blocked > 0)
            {
                return blocked + " item(s) must be resolved before Linux can be installed.";
            }

            if (warnings > 0)
            {
                return "This computer can be used, with " + warnings + " item(s) to review.";
            }

            return "This computer is ready.";
        }
    }
}
