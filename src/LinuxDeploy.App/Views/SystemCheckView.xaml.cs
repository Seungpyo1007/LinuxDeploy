using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Preflight;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class SystemCheckView : UserControl, IWizardStep
    {
        private static readonly Brush ReadyBrush = new SolidColorBrush(Color.FromRgb(0xE3, 0xF2, 0xE8));
        private static readonly Brush ReviewBrush = new SolidColorBrush(Color.FromRgb(0xFB, 0xEB, 0xD0));
        private static readonly Brush BlockedBrush = new SolidColorBrush(Color.FromRgb(0xFB, 0xE4, 0xE1));

        private WizardState _state;

        public SystemCheckView()
        {
            InitializeComponent();
        }

        public string Title => "System check";

        public string Subtitle => "Nothing is changed on this computer during the check.";

        public void Enter(WizardState state)
        {
            _state = state;
            if (state.Checks == null)
            {
                RunChecks();
            }
        }

        public string Leave(WizardState state)
        {
            if (state.Checks == null)
            {
                return "The system could not be checked.";
            }

            return state.Checks.Any(check => check.Status == CheckStatus.Blocked)
                ? "Resolve the blocked items, then check again."
                : null;
        }

        private void OnCheckAgain(object sender, RoutedEventArgs e)
        {
            RunChecks();
        }

        private void RunChecks()
        {
            try
            {
                _state.Report = NativeCore.RunPreflight();
                _state.Checks = PreflightEvaluator.Evaluate(_state.Report);
            }
            catch (Exception error)
            {
                _state.Checks = null;
                CheckList.ItemsSource = null;
                SummaryBanner.Background = BlockedBrush;
                SummaryText.Text = "The system could not be checked: " + error.Message;
                return;
            }

            CheckList.ItemsSource = _state.Checks;

            int blocked = _state.Checks.Count(check => check.Status == CheckStatus.Blocked);
            int warnings = _state.Checks.Count(check => check.Status == CheckStatus.Warning);
            if (blocked > 0)
            {
                SummaryBanner.Background = BlockedBrush;
                SummaryText.Text = blocked + " item(s) must be resolved before Linux can be installed.";
            }
            else if (warnings > 0)
            {
                SummaryBanner.Background = ReviewBrush;
                SummaryText.Text = "This computer can be used, with " + warnings + " item(s) to review.";
            }
            else
            {
                SummaryBanner.Background = ReadyBrush;
                SummaryText.Text = "This computer is ready.";
            }
        }
    }
}
