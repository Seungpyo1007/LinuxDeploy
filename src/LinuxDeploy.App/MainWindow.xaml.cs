using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Views;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App
{
    public partial class MainWindow : Window
    {
        private static readonly string[] AllStepLabelKeys =
        {
            "Step_Check", "Step_Distribution", "Step_Setup", "Step_Programs", "Step_Disk", "Step_Review", "Step_Install",
        };

        private const double StepSlide = 28;
        private const double StepRise = 12;

        private static readonly Brush StepLineBrush = new SolidColorBrush(Color.FromRgb(0xD6, 0xD6, 0xD6));

        private readonly WizardState _state = new WizardState();
        private readonly IWizardStep[] _allSteps;

        // The steps of the current mode and their labels.
        private IWizardStep[] _steps;
        private string[] _stepLabelKeys;
        private int _index;

        public MainWindow()
        {
            InitializeComponent();

            // A tablet screen is often 1280 by 800 once Windows has scaled
            // it; at its usual size the window would put its buttons under
            // the taskbar there.
            Width = Math.Min(Width, SystemParameters.WorkArea.Width);
            Height = Math.Min(Height, SystemParameters.WorkArea.Height);

            _allSteps = new IWizardStep[]
            {
                new SystemCheckView(),
                new DistributionView(),
                new SetupView(),
                new ProgramsView(),
                new DiskView(),
                new ReviewView(),
                new InstallView(),
            };

            foreach (IWizardStep step in _allSteps)
            {
                if (step is IDynamicHeader dynamic)
                {
                    dynamic.HeaderChanged += OnHeaderChanged;
                }

                if (step is IBusyStep busy)
                {
                    busy.BusyChanged += (sender, e) => ShowButtons();
                }

                if (step is InstallView install)
                {
                    install.RetryRequested += OnRetry;
                }
            }

            LanguageBox.ItemsSource = Localizer.Languages;
            LanguageBox.SelectedItem = Localizer.Languages
                .First(option => option.Code == Localizer.Instance.Language);
            LanguageBox.SelectionChanged += OnLanguageSelected;
            Localizer.Instance.LanguageChanged += OnLanguageChanged;
            Onboarding.Finished += OnOnboardingFinished;
            Manage.Finished += (sender, e) => Onboarding.Open(_state.SimpleMode);

            ApplyMode();
            Show(0);

            // Changes from an earlier run come first: they are undone, or the
            // installer is left to finish, before a new plan is made.
            if (ManageView.IsNeeded())
            {
                Manage.Open();
            }
            else
            {
                Onboarding.Open(_state.SimpleMode);
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (_steps[_index] is IBusyStep busy && busy.BlocksClose)
            {
                e.Cancel = true;
                ErrorText.Text = L.T("Install_Busy");
            }

            base.OnClosing(e);
        }

        // Simple mode leaves out the steps that only offer optional choices.
        private void ApplyMode()
        {
            var keep = Enumerable.Range(0, _allSteps.Length)
                .Where(i => !_state.SimpleMode || !(_allSteps[i] is DistributionView))
                .ToArray();
            _steps = keep.Select(i => _allSteps[i]).ToArray();
            _stepLabelKeys = keep.Select(i => AllStepLabelKeys[i]).ToArray();
        }

        private void OnIntro(object sender, RoutedEventArgs e)
        {
            Onboarding.Open(_state.SimpleMode);
        }

        private void OnOnboardingFinished(object sender, EventArgs e)
        {
            if (_state.SimpleMode != Onboarding.SimpleMode)
            {
                _state.SimpleMode = Onboarding.SimpleMode;
                ApplyMode();
                Show(0);
            }
            else
            {
                // Plays the step's entrance again as the introduction fades away.
                Show(_index);
            }
        }

        private void OnBack(object sender, RoutedEventArgs e)
        {
            Show(_index - 1);
        }

        private void OnNext(object sender, RoutedEventArgs e)
        {
            string error = _steps[_index].Leave(_state);
            if (error != null)
            {
                ErrorText.Text = error;
                Motion.Enter(ErrorText, 0, 0, 0, 150);
                return;
            }

            if (_steps[_index + 1] is InstallView)
            {
                _state.InstallRequests++;
            }

            Show(_index + 1);
        }

        private void OnRetry(object sender, EventArgs e)
        {
            _state.InstallRequests++;
            Show(_index);
        }

        private void OnHeaderChanged(object sender, EventArgs e)
        {
            if (ReferenceEquals(sender, _steps[_index]))
            {
                ShowHeader();
            }
        }

        private void OnLanguageSelected(object sender, SelectionChangedEventArgs e)
        {
            if (LanguageBox.SelectedItem is LanguageOption option)
            {
                Localizer.Instance.Language = option.Code;
            }
        }

        // Text bound in XAML follows the language by itself; text built in
        // code is produced again by showing the current step once more.
        private void OnLanguageChanged(object sender, EventArgs e)
        {
            LanguageBox.SelectedItem = Localizer.Languages
                .First(option => option.Code == Localizer.Instance.Language);
            Show(_index);
        }

        private void Show(int index)
        {
            // Forward steps slide in from the right, earlier ones from the left.
            double slide = index > _index ? StepSlide : index < _index ? -StepSlide : 0;
            _index = index;
            IWizardStep step = _steps[index];
            step.Enter(_state);

            StepHost.Content = step;
            ShowHeader();
            ErrorText.Text = string.Empty;

            ShowButtons();
            BuildStepper(index);
            Motion.Enter(HeaderPanel, 0, 0);
            Motion.Enter(StepHost, slide, slide == 0 ? StepRise : 0);
        }

        private void ShowButtons()
        {
            bool isLast = _index == _steps.Length - 1;
            bool blocked = _steps[_index] is IBusyStep busy && busy.BlocksBack;
            BackButton.Visibility = _index == 0 || blocked ? Visibility.Hidden : Visibility.Visible;
            NextButton.Visibility = isLast ? Visibility.Collapsed : Visibility.Visible;
            NextButton.Content = L.T(_index == _steps.Length - 2 ? "Button_Install" : "Button_Next");
            if (!blocked)
            {
                ErrorText.Text = string.Empty;
            }
        }

        private void ShowHeader()
        {
            TitleText.Text = _steps[_index].Title;
            SubtitleText.Text = _steps[_index].Subtitle;
        }

        // Lays out "label - line - label - ..." so the lines share the spare width.
        private void BuildStepper(int active)
        {
            Stepper.Children.Clear();
            Stepper.ColumnDefinitions.Clear();

            for (int i = 0; i < _stepLabelKeys.Length; i++)
            {
                if (i > 0)
                {
                    Stepper.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var line = new Rectangle
                    {
                        Height = 2,
                        Fill = StepLineBrush,
                        Margin = new Thickness(10, 0, 10, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                    };
                    Grid.SetColumn(line, Stepper.ColumnDefinitions.Count - 1);
                    Stepper.Children.Add(line);
                }

                Stepper.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = new TextBlock
                {
                    Text = L.T(_stepLabelKeys[i]),
                    FontSize = 13,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = i == active ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = (Brush)FindResource(
                        i == active ? "AccentBrush" : i < active ? "TextBrush" : "MutedBrush"),
                };
                Grid.SetColumn(label, Stepper.ColumnDefinitions.Count - 1);
                Stepper.Children.Add(label);
            }
        }
    }
}
