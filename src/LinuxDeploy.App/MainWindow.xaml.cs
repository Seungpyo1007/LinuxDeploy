using System.Linq;
using System.Windows;
using LinuxDeploy.App.Interop;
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

        private readonly WizardState _state = new WizardState();
        private readonly IWizardStep[] _steps;
        private int _index;

        public MainWindow()
        {
            InitializeComponent();

            CoreVersionText.Text = "Core " + NativeCore.Version;
            _steps = new IWizardStep[]
            {
                new SystemCheckView(),
                new DistributionView(),
                new SetupView(),
                new DiskView(),
                new ReviewView(),
                new InstallView(),
            };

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

        private void Show(int index)
        {
            _index = index;
            IWizardStep step = _steps[index];
            step.Enter(_state);

            StepHost.Content = step;
            StepCountText.Text = "STEP " + (index + 1) + " OF " + _steps.Length;
            TitleText.Text = step.Title;
            SubtitleText.Text = step.Subtitle;
            ErrorText.Text = string.Empty;

            bool isLast = index == _steps.Length - 1;
            BackButton.Visibility = index == 0 ? Visibility.Hidden : Visibility.Visible;
            NextButton.Visibility = isLast ? Visibility.Collapsed : Visibility.Visible;
            NextButton.Content = index == _steps.Length - 2 ? "Install" : "Next";

            StepList.ItemsSource = StepLabels
                .Select((label, i) => new StepItem(i + 1, label, i < index ? "Done" : i == index ? "Active" : "Pending"))
                .ToList();
        }

        private sealed class StepItem
        {
            public StepItem(int number, string label, string state)
            {
                Number = number;
                Label = label;
                State = state;
            }

            public int Number { get; }

            public string Label { get; }

            public string State { get; }
        }
    }
}
