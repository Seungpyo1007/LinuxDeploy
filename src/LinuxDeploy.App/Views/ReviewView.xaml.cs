using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Platform;
using LinuxDeploy.App.Wizard;
using Microsoft.Win32;

namespace LinuxDeploy.App.Views
{
    public partial class ReviewView : UserControl, IWizardStep
    {
        private const double Gibibyte = 1024d * 1024d * 1024d;

        private WizardState _state;
        private string _wifiName;
        private bool _wifiRead;

        public ReviewView()
        {
            InitializeComponent();
        }

        public string Title => L.T("Review_Title");

        public string Subtitle => L.T("Review_Subtitle");

        public void Enter(WizardState state)
        {
            _state = state;
            ChoiceList.ItemsSource = Choices(state);

            BootLinuxText.Text = state.Distribution;
            ChangeList.ItemsSource = DescribeChanges(state)
                .Select((text, i) => Row((i + 1) + ".", text))
                .ToList();

            ShowWifi();
        }

        public string Leave(WizardState state)
        {
            if (BackupCheck.IsChecked != true)
            {
                return L.T("Review_Error_Backup");
            }

            state.WifiName = _wifiName;
            state.CopyWifi = _wifiName != null && WifiCheck.IsChecked == true;
            return null;
        }

        // The installer has no way to ask for a network, so the review offers
        // to hand over the one Windows is using. Only the name is read here;
        // the password is read when the files are copied, and only if ticked.
        private void ShowWifi()
        {
            if (!_wifiRead)
            {
                _wifiRead = true;
                try
                {
                    WifiNetwork network = new SystemSettings().ReadWifi(false);
                    if (network != null && !network.Unsupported && !string.IsNullOrEmpty(network.Name))
                    {
                        _wifiName = network.Name;
                    }
                }
                catch (Exception)
                {
                    _wifiName = null;
                }
            }

            bool found = _wifiName != null;
            WifiCheck.Visibility = found ? Visibility.Visible : Visibility.Collapsed;
            WifiCheckText.Text = found ? L.F("Review_Wifi_Check", _wifiName) : string.Empty;
            WifiHint.Text = L.T(found ? "Review_Wifi_Hint" : "Review_Wifi_None");
        }

        private void OnSavePlan(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                FileName = "linuxdeploy-plan.txt",
                DefaultExt = ".txt",
                Filter = "Text (*.txt)|*.txt",
            };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true)
            {
                return;
            }

            var text = new StringBuilder();
            text.AppendLine("LinuxDeploy " + NativeCore.Version);
            text.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            text.AppendLine();
            text.AppendLine(L.T("Review_Choices"));
            foreach (KeyValuePair<string, string> row in Choices(_state))
            {
                text.AppendLine("  " + row.Key + ": " + row.Value);
            }

            text.AppendLine();
            text.AppendLine(L.T("Review_Changes"));
            int number = 1;
            foreach (string change in DescribeChanges(_state))
            {
                text.AppendLine("  " + number++ + ". " + change);
            }

            if (_wifiName != null && WifiCheck.IsChecked == true)
            {
                text.AppendLine();
                text.AppendLine(L.F("Review_SavePlan_Wifi", _wifiName));
            }

            try
            {
                File.WriteAllText(dialog.FileName, text.ToString(), new UTF8Encoding(true));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                MessageBox.Show(Window.GetWindow(this), error.Message, "LinuxDeploy",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static IList<KeyValuePair<string, string>> Choices(WizardState state)
        {
            var rows = new List<KeyValuePair<string, string>>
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
            if (state.SetUpWithClaude)
            {
                rows.Add(Row(L.T("Row_Claude"), L.T("Review_Claude")));
            }

            return rows;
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
