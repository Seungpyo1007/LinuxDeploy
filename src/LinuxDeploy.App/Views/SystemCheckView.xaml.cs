using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Localization;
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

        public string Title { get; private set; } = string.Empty;

        public string Subtitle { get; private set; } = string.Empty;

        public void Enter(WizardState state)
        {
            _state = state;
            if (state.Checks == null)
            {
                RunChecks();
            }
            else
            {
                // The check texts depend on the language, so build them again.
                ShowChecks();
            }
        }

        public string Leave(WizardState state)
        {
            if (state.Checks == null)
            {
                return L.T("Check_Error_Failed");
            }

            return state.Checks.Any(check => check.Status == CheckStatus.Blocked)
                ? L.T("Check_Error_Blocked")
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
            }
            catch (Exception error)
            {
                _state.Checks = null;
                AttentionPanel.Visibility = Visibility.Collapsed;
                PassedPanel.Visibility = Visibility.Collapsed;
                SetHeader(L.T("Check_Title_Failed"), error.Message);
                return;
            }

            ShowChecks();
        }

        private void ShowChecks()
        {
            _state.Checks = PreflightEvaluator.Evaluate(_state.Report);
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
                SetHeader(L.T("Check_Title_Blocked"), L.F("Check_Sub_Blocked", blocked));
            }
            else if (attention.Count > 0)
            {
                SetHeader(L.T("Check_Title_Usable"), L.F("Check_Sub_Usable", passed.Count, attention.Count));
            }
            else
            {
                SetHeader(L.T("Check_Title_Ready"), L.F("Check_Sub_Ready", passed.Count));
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
