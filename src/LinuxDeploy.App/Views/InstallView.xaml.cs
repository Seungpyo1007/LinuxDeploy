using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LinuxDeploy.App.Install;
using LinuxDeploy.App.Install.Stages;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Platform;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    /// <summary>One row of the stage list.</summary>
    public sealed class StageItem : INotifyPropertyChanged
    {
        private static readonly Brush Transparent = Brushes.Transparent;
        private static readonly Brush WaitingInk = Frozen(0x4A, 0x53, 0x60);
        private static readonly Brush WaitingLine = Frozen(0x8A, 0x93, 0xA0);
        private static readonly Brush Accent = Frozen(0x0B, 0x5C, 0xAD);
        private static readonly Brush DoneGround = Frozen(0xDD, 0xF3, 0xE4);
        private static readonly Brush DoneInk = Frozen(0x14, 0x53, 0x2D);
        private static readonly Brush FailedGround = Frozen(0xFD, 0xE7, 0xE4);
        private static readonly Brush FailedInk = Frozen(0xB4, 0x23, 0x18);
        private static readonly Brush Text = Frozen(0x1B, 0x1B, 0x1B);
        private static readonly Brush Muted = Frozen(0x5C, 0x5C, 0x5C);

        private StageState _state;
        private double _fraction = -1;
        private string _detail;

        public StageItem(string id, string labelKey)
        {
            Id = id;
            LabelKey = labelKey;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public string Id { get; }

        public string LabelKey { get; }

        public string Label => L.T(LabelKey);

        public StageState State
        {
            get => _state;
            set
            {
                _state = value;
                Refresh();
            }
        }

        public string StateText
        {
            get
            {
                switch (_state)
                {
                    case StageState.Running: return L.T("Install_State_Running");
                    case StageState.Done: return L.T("Install_State_Done");
                    case StageState.Skipped: return L.T("Install_State_Skipped");
                    case StageState.Failed: return L.T("Install_State_Failed");
                    default: return L.T("Install_Waiting");
                }
            }
        }

        public Brush BadgeBackground =>
            _state == StageState.Running ? Accent
            : _state == StageState.Done ? DoneGround
            : _state == StageState.Failed ? FailedGround
            : Transparent;

        public Brush BadgeBorder =>
            _state == StageState.Running ? Accent
            : _state == StageState.Done ? DoneInk
            : _state == StageState.Failed ? FailedInk
            : WaitingLine;

        public Brush BadgeForeground =>
            _state == StageState.Running ? Brushes.White
            : _state == StageState.Done ? DoneInk
            : _state == StageState.Failed ? FailedInk
            : WaitingInk;

        public Brush LabelBrush => _state == StageState.Waiting || _state == StageState.Skipped ? Muted : Text;

        public double Fraction => _fraction < 0 ? 0 : _fraction;

        public bool Indeterminate => _state == StageState.Running && _fraction < 0;

        public string Detail => _detail;

        public Visibility ProgressVisibility =>
            _state == StageState.Running ? Visibility.Visible : Visibility.Collapsed;

        public void SetProgress(double fraction, string detail)
        {
            _fraction = fraction;
            _detail = detail;
            Refresh();
        }

        /// <summary>Raises a change for every property; also used when the language changes.</summary>
        public void Refresh()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    public partial class InstallView : UserControl, IWizardStep, IBusyStep
    {
        private const string RestartStage = "restart";
        private const int MaximumDetailLines = 2000;

        private readonly List<StageItem> _stages = new List<StageItem>
        {
            new StageItem(StageIds.Download, "Stage_Download"),
            new StageItem(StageIds.Verify, "Stage_Verify"),
            new StageItem(StageIds.Prepare, "Stage_Prepare"),
            new StageItem(StageIds.Shrink, "Stage_Shrink"),
            new StageItem(StageIds.Partitions, "Stage_Partitions"),
            new StageItem(StageIds.Files, "Stage_Files"),
            new StageItem(StageIds.BootEntry, "Stage_BootEntry"),
            new StageItem(RestartStage, "Stage_Restart"),
        };

        private readonly StringBuilder _details = new StringBuilder();
        private int _detailLines;
        private int _handledRequest;
        private CancellationTokenSource _cancellation;
        private InstallResult _result;
        private string _logFile;
        private bool _restartLater;

        public InstallView()
        {
            InitializeComponent();
            StageList.ItemsSource = _stages;
        }

        public event EventHandler BusyChanged;

        public string Title => L.T("Install_Title");

        public string Subtitle => L.T("Install_Subtitle");

        public bool IsBusy => _cancellation != null;

        // After a real setup the only ways on are restarting or closing.
        public bool BlocksBack => IsBusy
            || (_result != null && _result.Outcome == InstallOutcome.Completed && !Safety.DryRun);

        public bool BlocksClose => IsBusy && !Safety.DryRun;

        public void Enter(WizardState state)
        {
            DryRunBanner.Visibility = Safety.DryRun ? Visibility.Visible : Visibility.Collapsed;

            // Entered again for a language change or after going back
            // without a new request: only the texts are brought up to date.
            if (state.InstallRequests != _handledRequest && !IsBusy)
            {
                _handledRequest = state.InstallRequests;
                Start(PlanBuilder.Build(state));
            }

            foreach (StageItem stage in _stages)
            {
                stage.Refresh();
            }

            ShowResult();
        }

        public string Leave(WizardState state)
        {
            return null;
        }

        private void Start(InstallPlan plan)
        {
            foreach (StageItem stage in _stages)
            {
                stage.State = StageState.Waiting;
                stage.SetProgress(-1, null);
            }

            _details.Clear();
            _detailLines = 0;
            DetailsBox.Clear();
            _result = null;
            _logFile = null;
            _restartLater = false;
            _cancellation = new CancellationTokenSource();
            CancelButton.IsEnabled = true;
            BusyChanged?.Invoke(this, EventArgs.Empty);
            ShowResult();

            CancellationToken token = _cancellation.Token;
            var reporter = new WindowReporter(this);
            Task.Run(() => Run(plan, reporter, token)).ContinueWith(task => Dispatcher.BeginInvoke(new Action(() =>
            {
                _cancellation.Dispose();
                _cancellation = null;
                _result = task.Result;
                BusyChanged?.Invoke(this, EventArgs.Empty);
                ShowResult();
            })));
        }

        // Runs on a worker thread. A practice run stays in this process; a
        // real one is handed to an elevated copy of the program.
        private InstallResult Run(InstallPlan plan, IInstallReporter reporter, CancellationToken token)
        {
            try
            {
                if (!Safety.DryRun)
                {
                    return ElevatedWorker.Launch(plan.ToLines(), reporter, token);
                }

                using (var logging = new LoggingReporter(reporter, "dry-run"))
                {
                    _logFile = logging.LogFile;
                    return InstallFactory.Run(plan, true, logging, token);
                }
            }
            catch (Exception error)
            {
                reporter.Log("unexpected: " + error);
                return new InstallResult
                {
                    Outcome = InstallOutcome.Failed,
                    Message = L.T("Install_Error_Unexpected") + " " + error.Message,
                };
            }
        }

        private void ShowResult()
        {
            bool finished = _result != null;
            ResultCard.Visibility = finished ? Visibility.Visible : Visibility.Collapsed;
            CancelButton.Visibility = IsBusy ? Visibility.Visible : Visibility.Collapsed;
            NoticeCard.Visibility = finished ? Visibility.Collapsed : Visibility.Visible;
            if (!finished)
            {
                return;
            }

            bool completed = _result.Outcome == InstallOutcome.Completed;
            bool real = completed && !Safety.DryRun;
            RestartNowButton.Visibility = real ? Visibility.Visible : Visibility.Collapsed;
            RestartLaterButton.Visibility = real && !_restartLater ? Visibility.Visible : Visibility.Collapsed;
            RetryButton.Visibility = completed ? Visibility.Collapsed : Visibility.Visible;

            if (completed)
            {
                ResultTitle.Text = L.T(real ? "Install_Done_Title" : "Install_Done_DryRun_Title");
                ResultText.Text = L.T(!real ? "Install_Done_DryRun_Text"
                    : _restartLater ? "Install_RestartLater_Text" : "Install_Done_Text");
                return;
            }

            ResultTitle.Text = L.T("Install_Stopped_Title");
            string consequence = L.T(
                _result.Outcome == InstallOutcome.Cancelled ? "Install_Stopped_Clean"
                : _result.Outcome == InstallOutcome.RolledBack ? "Install_Stopped_RolledBack"
                : "Install_Stopped_Failed");
            ResultText.Text = string.IsNullOrEmpty(_result.Message) ? consequence : _result.Message + "\n" + consequence;
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            CancelButton.IsEnabled = false;
            _cancellation?.Cancel();
        }

        private void OnRetry(object sender, RoutedEventArgs e)
        {
            // Asks the window to enter this step again as a new request.
            RetryRequested?.Invoke(this, EventArgs.Empty);
        }

        public event EventHandler RetryRequested;

        private void OnRestartNow(object sender, RoutedEventArgs e)
        {
            new SystemSettings().Restart();
        }

        private void OnRestartLater(object sender, RoutedEventArgs e)
        {
            _restartLater = true;
            ShowResult();
        }

        private void OnOpenLog(object sender, RoutedEventArgs e)
        {
            // A real run is logged by the elevated worker, under a name this
            // process does not know; the folder is opened instead.
            string target = _logFile != null && File.Exists(_logFile) ? _logFile : AppPaths.Logs;
            if (File.Exists(target) || Directory.Exists(target))
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
        }

        private void OnDetailsToggled(object sender, RoutedEventArgs e)
        {
            bool show = DetailsToggle.IsChecked == true;
            DetailsBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show)
            {
                DetailsBox.Text = _details.ToString();
                DetailsBox.ScrollToEnd();
            }
        }

        private void AddDetail(string line)
        {
            if (_detailLines++ > MaximumDetailLines)
            {
                return;
            }

            _details.AppendLine(line);
            if (DetailsBox.Visibility == Visibility.Visible)
            {
                DetailsBox.AppendText(line + Environment.NewLine);
                DetailsBox.ScrollToEnd();
            }
        }

        private void SetState(string stageId, StageState state)
        {
            StageItem stage = _stages.FirstOrDefault(item => item.Id == stageId);
            if (stage != null)
            {
                stage.State = state;
            }
        }

        // Passes progress from the worker thread to the window's thread.
        private sealed class WindowReporter : IInstallReporter
        {
            private readonly InstallView _view;

            public WindowReporter(InstallView view)
            {
                _view = view;
            }

            public void StageChanged(string stageId, StageState state)
            {
                _view.Dispatcher.BeginInvoke(new Action(() => _view.SetState(stageId, state)));
            }

            public void Progress(string stageId, double fraction, string detail)
            {
                _view.Dispatcher.BeginInvoke(new Action(() =>
                    _view._stages.FirstOrDefault(item => item.Id == stageId)?.SetProgress(fraction, detail)));
            }

            public void Log(string line)
            {
                _view.Dispatcher.BeginInvoke(new Action(() => _view.AddDetail(line)));
            }
        }
    }
}
