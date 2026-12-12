using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Localization;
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

        public string Title => L.T("Review_Title");

        public string Subtitle => L.T("Review_Subtitle");

        public void Enter(WizardState state)
        {
            ChoiceList.ItemsSource = new[]
            {
                Row(L.T("Row_Distribution"), state.Distribution),
                Row(L.T("Row_Mirror"), L.T("Mirror_" + state.Mirror)),
                Row(L.T("Row_Desktop"), L.T("Desktop_" + state.Desktop)),
                Row(L.T("Row_User"), state.UserName),
                Row(L.T("Row_ComputerName"), state.ComputerName),
                Row(L.T("Row_Region"), L.F("Review_Region",
                    L.T("Lang_" + state.Language), state.TimeZone, L.T("Kbd_" + state.Keyboard))),
                Row(L.T("Row_LinuxSize"), L.F("Review_Size", state.LinuxSizeGib, state.FileSystem,
                    L.T(state.Encrypt ? "Review_Encrypted" : "Review_NotEncrypted"))),
                Row(L.T("Row_Profile"), state.DeviceProfile ?? L.T("Review_None")),
            };

            BootLinuxText.Text = state.Distribution;
            ChangeList.ItemsSource = DescribeChanges(state)
                .Select((text, i) => Row((i + 1) + ".", text))
                .ToList();
        }

        public string Leave(WizardState state)
        {
            return BackupCheck.IsChecked == true ? null : L.T("Review_Error_Backup");
        }

        private static IEnumerable<string> DescribeChanges(WizardState state)
        {
            int boot = state.NeedsLinuxBootPartition ? WizardState.LinuxBootGib : 0;
            double before = state.Report.SystemVolumeTotalBytes / Gibibyte;
            double after = before - boot - state.LinuxSizeGib;

            if (state.Report.FastStartup == TriState.Yes)
            {
                yield return L.T("Change_FastStartup");
            }

            yield return L.F("Change_Shrink", Format(before), Format(after));
            yield return boot > 0 ? L.F("Change_Partitions_Boot", boot) : L.T("Change_Partitions");
            yield return L.T("Change_BootEntry");
            yield return L.T("Change_Restart");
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
