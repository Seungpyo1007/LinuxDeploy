using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class ReviewView : UserControl, IWizardStep
    {
        private const double Gibibyte = 1024d * 1024d * 1024d;

        public ReviewView()
        {
            InitializeComponent();
        }

        public string Title => "Review the plan";

        public string Subtitle => "Nothing has been changed yet. Changes start when you press Install.";

        public void Enter(WizardState state)
        {
            ChoiceList.ItemsSource = new[]
            {
                Row("Distribution", state.Distribution),
                Row("Mirror", state.Mirror),
                Row("Desktop", state.Desktop),
                Row("User", state.UserName),
                Row("Computer name", state.ComputerName),
                Row("Region", state.Language + ", " + state.TimeZone + ", " + state.Keyboard + " keyboard"),
                Row("Linux size", state.LinuxSizeGib + " GiB, " + state.FileSystem
                    + (state.Encrypt ? ", encrypted" : ", not encrypted")),
                Row("Device profile", state.DeviceProfile ?? "None"),
            };

            ChangeList.ItemsSource = DescribeChanges(state)
                .Select((text, i) => Row((i + 1) + ".", text))
                .ToList();
        }

        public string Leave(WizardState state)
        {
            return BackupCheck.IsChecked == true ? null : "Confirm that you have a backup first.";
        }

        private static IEnumerable<string> DescribeChanges(WizardState state)
        {
            int boot = state.NeedsLinuxBootPartition ? WizardState.LinuxBootGib : 0;
            double before = state.Report.SystemVolumeTotalBytes / Gibibyte;
            double after = before - boot - state.LinuxSizeGib;

            if (state.Report.FastStartup == TriState.Yes)
            {
                yield return "Turn off Windows Fast Startup.";
            }

            yield return "Shrink the Windows volume from " + Format(before) + " GiB to " + Format(after) + " GiB.";
            yield return boot > 0
                ? "Create a " + boot + " GiB Linux boot partition and a temporary installer partition in the freed space."
                : "Create a temporary installer partition in the freed space.";
            yield return "Add a one-time boot entry for the installer.";
            yield return "Restart. The installer runs without questions and sets up a boot menu with Linux and Windows.";
        }

        private static KeyValuePair<string, string> Row(string key, string value)
        {
            return new KeyValuePair<string, string>(key, value);
        }

        private static string Format(double gibibytes)
        {
            return gibibytes.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
