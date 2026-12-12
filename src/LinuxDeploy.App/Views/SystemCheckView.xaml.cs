using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Preflight;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class SystemCheckView : UserControl, IWizardStep, IDynamicHeader
    {
        private const double ItemRise = 10;

        private WizardState _state;

        public SystemCheckView()
        {
            InitializeComponent();
        }

        public event EventHandler HeaderChanged;

        public string Title { get; private set; } = "System check";

        public string Subtitle { get; private set; } = string.Empty;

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
                AttentionPanel.Visibility = Visibility.Collapsed;
                PassedPanel.Visibility = Visibility.Collapsed;
                SetHeader("This PC could not be checked", error.Message);
                return;
            }

            var attention = _state.Checks
                .Where(check => check.Status != CheckStatus.Pass)
                .OrderByDescending(check => check.Status)
                .ToList();
            var passed = _state.Checks.Where(check => check.Status == CheckStatus.Pass).ToList();

            AttentionList.ItemsSource = attention;
            PassedList.ItemsSource = passed;
            AttentionPanel.Visibility = attention.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            PassedPanel.Visibility = passed.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            int blocked = attention.Count(check => check.Status == CheckStatus.Blocked);
            if (blocked > 0)
            {
                SetHeader("This PC is not ready yet",
                    blocked + " item(s) must be resolved before Linux can be installed. Nothing was changed.");
            }
            else if (attention.Count > 0)
            {
                SetHeader("This PC can run Linux",
                    passed.Count + " checks passed and " + attention.Count + " need a quick look. Nothing was changed.");
            }
            else
            {
                SetHeader("This PC is ready for Linux",
                    "All " + passed.Count + " checks passed. Nothing was changed.");
            }
        }

        // Cards rise in one after another, then the passed chips follow.
        private void OnAttentionItemLoaded(object sender, RoutedEventArgs e)
        {
            var item = (FrameworkElement)sender;
            int position = AttentionList.Items.IndexOf(item.DataContext);
            Motion.Enter(item, 0, ItemRise, position * Motion.StaggerMs);
        }

        private void OnPassedItemLoaded(object sender, RoutedEventArgs e)
        {
            var item = (FrameworkElement)sender;
            int position = AttentionList.Items.Count + PassedList.Items.IndexOf(item.DataContext);
            Motion.Enter(item, 0, ItemRise, position * Motion.StaggerMs);
        }

        private void SetHeader(string title, string subtitle)
        {
            Title = title;
            Subtitle = subtitle;
            HeaderChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
