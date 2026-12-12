using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using LinuxDeploy.App.Views;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App
{
    public partial class MainWindow : Window
    {
        private static readonly string[] StepLabels =
        {
            "System check", "Distribution", "Setup", "Disk", "Review", "Install",
        };

        private static readonly Brush StepLineBrush = new SolidColorBrush(Color.FromRgb(0xD6, 0xD6, 0xD6));

        private readonly WizardState _state = new WizardState();
        private readonly IWizardStep[] _steps;
        private int _index;

        public MainWindow()
        {
            InitializeComponent();

            _steps = new IWizardStep[]
            {
                new SystemCheckView(),
                new DistributionView(),
                new SetupView(),
                new DiskView(),
                new ReviewView(),
                new InstallView(),
            };

            foreach (IWizardStep step in _steps)
            {
                if (step is IDynamicHeader dynamic)
                {
                    dynamic.HeaderChanged += OnHeaderChanged;
                }
            }

            Show(0);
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
                return;
            }

            Show(_index + 1);
        }

        private void OnHeaderChanged(object sender, EventArgs e)
        {
            if (ReferenceEquals(sender, _steps[_index]))
            {
                ShowHeader();
            }
        }

        private void Show(int index)
        {
            _index = index;
            IWizardStep step = _steps[index];
            step.Enter(_state);

            StepHost.Content = step;
            ShowHeader();
            ErrorText.Text = string.Empty;

            bool isLast = index == _steps.Length - 1;
            BackButton.Visibility = index == 0 ? Visibility.Hidden : Visibility.Visible;
            NextButton.Visibility = isLast ? Visibility.Collapsed : Visibility.Visible;
            NextButton.Content = index == _steps.Length - 2 ? "Install" : "Next";

            BuildStepper(index);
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

            for (int i = 0; i < StepLabels.Length; i++)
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
                    Text = StepLabels[i],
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
