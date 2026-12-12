using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class SetupView : UserControl, IWizardStep
    {
        private static readonly Regex UserNamePattern = new Regex("^[a-z][a-z0-9_-]{0,31}$");
        private static readonly Regex ComputerNamePattern =
            new Regex("^[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?$");

        private bool _prefilled;
        private string _profile;

        public SetupView()
        {
            InitializeComponent();
        }

        public string Title => "Set up your system";

        public string Subtitle => "These answers replace the questions the installer would ask.";

        public void Enter(WizardState state)
        {
            if (_prefilled)
            {
                return;
            }

            _prefilled = true;
            UserBox.Text = Sanitize(Environment.UserName, "_-");
            HostBox.Text = Sanitize(Environment.MachineName, "-");
            LanguageBox.SelectedIndex =
                CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko" ? 1 : 0;
            TimeZoneBox.SelectedIndex = TimeZoneInfo.Local.Id == "Korea Standard Time" ? 0 : 1;

            _profile = DeviceInfo.FindProfile();
            if (_profile == null)
            {
                ProfilePanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                ProfileCheck.Content = "Apply the device profile for " + _profile;
            }
        }

        public string Leave(WizardState state)
        {
            if (!UserNamePattern.IsMatch(UserBox.Text))
            {
                return "User name: lowercase letters, digits, - and _, starting with a letter.";
            }

            if (!ComputerNamePattern.IsMatch(HostBox.Text))
            {
                return "Computer name: letters, digits and hyphens only.";
            }

            if (PasswordInput.SecurePassword.Length == 0)
            {
                return "Enter a password.";
            }

            // The password stays in the input controls; only a hash will ever
            // be handed to the installer.
            if (PasswordInput.Password != ConfirmInput.Password)
            {
                return "The passwords do not match.";
            }

            state.UserName = UserBox.Text;
            state.ComputerName = HostBox.Text;
            state.Language = Selected(LanguageBox);
            state.TimeZone = Selected(TimeZoneBox);
            state.Keyboard = Selected(KeyboardBox);
            state.Desktop = DesktopGnome.IsChecked == true ? "GNOME"
                : DesktopNone.IsChecked == true ? "No desktop"
                : "KDE Plasma";
            state.DeviceProfile = _profile != null && ProfileCheck.IsChecked == true ? _profile : null;
            return null;
        }

        private static string Selected(ComboBox box)
        {
            return (string)((ComboBoxItem)box.SelectedItem).Content;
        }

        // Reduces a Windows name to characters valid in a Linux user or host name.
        private static string Sanitize(string value, string allowedSymbols)
        {
            string cleaned = new string(value.ToLowerInvariant()
                .Where(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || allowedSymbols.IndexOf(c) >= 0)
                .ToArray());
            return cleaned.Trim('-', '_');
        }
    }
}
