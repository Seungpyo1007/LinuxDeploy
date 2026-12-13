using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using LinuxDeploy.App.Install;
using LinuxDeploy.App.Localization;

namespace LinuxDeploy.App.Views
{
    /// <summary>
    /// Shown instead of the wizard while the journal records changes
    /// (RBK-1): says what was changed and undoes it.
    /// </summary>
    public partial class ManageView : UserControl
    {
        private IList<JournalEntry> _entries = new List<JournalEntry>();
        private bool _working;
        private InstallResult _result;

        public ManageView()
        {
            InitializeComponent();
            Localizer.Instance.LanguageChanged += (sender, e) => ShowState();
        }

        /// <summary>Raised when the wizard may be shown.</summary>
        public event EventHandler Finished;

        /// <summary>True when the journal of real changes has entries.</summary>
        public static bool IsNeeded()
        {
            try
            {
                return new Journal(AppPaths.JournalFile).Read().Count > 0;
            }
            catch (Exception)
            {
                // A journal that cannot be read still means something was changed.
                return new Journal(AppPaths.JournalFile).Exists;
            }
        }

        public void Open()
        {
            try
            {
                _entries = new Journal(AppPaths.JournalFile).Read();
            }
            catch (Exception)
            {
                _entries = new List<JournalEntry>();
            }

            _result = null;
            Visibility = Visibility.Visible;
            ShowState();
        }

        /// <summary>What the journal records, in the user's words.</summary>
        public static IList<string> Describe(IEnumerable<JournalEntry> entries)
        {
            string Gib(string bytes)
            {
                long.TryParse(bytes, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value);
                return (value / (double)InstallPlan.Gibibyte).ToString("0.#", CultureInfo.InvariantCulture);
            }

            var lines = new List<string>();
            foreach (JournalEntry entry in entries)
            {
                switch (entry.Kind)
                {
                    case JournalEntry.FastStartup:
                        lines.Add(L.T("Manage_Change_FastStartup"));
                        break;
                    case JournalEntry.Shrink:
                        lines.Add(L.F("Manage_Change_Shrink", Gib(entry["old-size"]), Gib(entry["new-size"])));
                        break;
                    case JournalEntry.Partition:
                        string role = entry["role"];
                        if (role == "boot" || role == "root" || role == "staging")
                        {
                            lines.Add(L.F("Manage_Change_Partition_" + role, Gib(entry["size"])));
                        }

                        break;
                    case JournalEntry.BootEntry:
                        lines.Add(L.T("Manage_Change_BootEntry"));
                        break;
                }
            }

            return lines;
        }

        private void ShowState()
        {
            if (Visibility != Visibility.Visible)
            {
                return;
            }

            DryRunBanner.Visibility = Safety.DryRun ? Visibility.Visible : Visibility.Collapsed;

            // The boot entry is the last thing the setup writes.
            bool complete = _entries.Any(entry => entry.Kind == JournalEntry.BootNext);
            StatusText.Text = L.T(complete ? "Manage_Status_Pending" : "Manage_Status_Partial");
            ChangeList.ItemsSource = Describe(_entries);

            bool undone = _result != null && _result.Outcome == InstallOutcome.RolledBack;
            RemovePanel.Visibility = _working || undone ? Visibility.Collapsed : Visibility.Visible;
            WorkingPanel.Visibility = _working ? Visibility.Visible : Visibility.Collapsed;
            ResultCard.Visibility = _result != null ? Visibility.Visible : Visibility.Collapsed;
            if (_result == null)
            {
                return;
            }

            // Cancelled is what comes back when the removal never began,
            // as when the administrator prompt is answered with No.
            bool notStarted = _result.Outcome == InstallOutcome.Cancelled;
            ResultText.Text = L.T(notStarted ? "Manage_NotStarted"
                : !undone ? "Manage_Failed"
                : Safety.DryRun ? "Manage_Done_DryRun" : "Manage_Done");
            ProblemText.Text = undone ? string.Empty : _result.Message;
            ProblemText.Visibility = undone ? Visibility.Collapsed : Visibility.Visible;
            ContinueButton.Visibility = undone ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnRemove(object sender, RoutedEventArgs e)
        {
            if (ConfirmCheck.IsChecked != true)
            {
                ErrorText.Text = L.T("Manage_Error_Confirm");
                return;
            }

            ErrorText.Text = string.Empty;
            DetailsBox.Clear();
            _working = true;
            _result = null;
            ShowState();

            var reporter = new DetailReporter(this);
            Task.Run(() => Undo(reporter)).ContinueWith(task => Dispatcher.BeginInvoke(new Action(() =>
            {
                _working = false;
                _result = task.Result;
                ConfirmCheck.IsChecked = false;
                ShowState();
            })));
        }

        // Runs on a worker thread.
        private static InstallResult Undo(IInstallReporter reporter)
        {
            try
            {
                if (!Safety.DryRun)
                {
                    return ElevatedWorker.Launch(new[] { ElevatedWorker.RollbackRequest }, reporter, CancellationToken.None);
                }

                using (var logging = new LoggingReporter(reporter, "dry-run-remove"))
                {
                    return InstallFactory.Undo(true, logging);
                }
            }
            catch (Exception error)
            {
                reporter.Log("unexpected: " + error);
                return new InstallResult { Outcome = InstallOutcome.Failed, Message = error.Message };
            }
        }

        private void OnContinue(object sender, RoutedEventArgs e)
        {
            Visibility = Visibility.Collapsed;
            Finished?.Invoke(this, EventArgs.Empty);
        }

        private void OnDetailsToggled(object sender, RoutedEventArgs e)
        {
            DetailsBox.Visibility = DetailsToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            DetailsBox.ScrollToEnd();
        }

        private sealed class DetailReporter : IInstallReporter
        {
            private readonly ManageView _view;

            public DetailReporter(ManageView view)
            {
                _view = view;
            }

            public void StageChanged(string stageId, StageState state)
            {
            }

            public void Progress(string stageId, double fraction, string detail)
            {
            }

            public void Log(string line)
            {
                _view.Dispatcher.BeginInvoke(new Action(() =>
                {
                    _view.DetailsBox.AppendText(line + Environment.NewLine);
                    _view.DetailsBox.ScrollToEnd();
                }));
            }
        }
    }
}
