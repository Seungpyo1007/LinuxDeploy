using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Profiles;
using LinuxDeploy.App.Security;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class SetupView : UserControl, IWizardStep
    {
        private static readonly Regex UserNamePattern = new Regex("^[a-z][a-z0-9_-]{0,31}$");
        private static readonly Regex ComputerNamePattern =
            new Regex("^[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?$");

        private bool _prefilled;
        private DeviceProfile _profile;

        public SetupView()
        {
            InitializeComponent();
        }

        public string Title => L.T("Setup_Title");

        public string Subtitle => L.T("Setup_Subtitle");

        public void Enter(WizardState state)
        {
            if (!_prefilled)
            {
                _prefilled = true;
                Prefill();
            }

            // Simple mode keeps the region, desktop and device profile at
            // their recommended values and does not ask about them.
            Visibility optional = state.SimpleMode ? Visibility.Collapsed : Visibility.Visible;
            RegionCard.Visibility = optional;
            DesktopCard.Visibility = optional;

            L.Refresh(LanguageBox);
            L.Refresh(KeyboardBox);
            if (_profile != null)
            {
                ProfileCheck.Content = L.F("Setup_Profile", _profile.Name);
            }
        }

        public string Leave(WizardState state)
        {
            if (!UserNamePattern.IsMatch(UserBox.Text))
            {
                return L.T("Setup_Error_User");
            }

            if (!ComputerNamePattern.IsMatch(HostBox.Text))
            {
                return L.T("Setup_Error_Host");
            }

            if (PasswordInput.SecurePassword.Length == 0)
            {
                return L.T("Setup_Error_Password");
            }

            if (PasswordInput.Password != ConfirmInput.Password)
            {
                return L.T("Setup_Error_Mismatch");
            }

            state.UserName = UserBox.Text;
            state.ComputerName = HostBox.Text;
            state.Language = L.SelectedId(LanguageBox);
            state.TimeZone = L.SelectedId(TimeZoneBox);
            state.Keyboard = L.SelectedId(KeyboardBox);
            state.Desktop = DesktopGnome.IsChecked == true ? "gnome"
                : DesktopHyprland.IsChecked == true ? "hyprland"
                : DesktopNone.IsChecked == true ? "none"
                : "plasma";
            bool useProfile = _profile != null && ProfileCheck.IsChecked == true;
            state.DeviceProfile = useProfile ? _profile.Name : null;
            state.DeviceProfileId = useProfile ? _profile.Id : null;
            state.SetUpWithClaude = ClaudeCheck.IsChecked == true;

            // From here on only the salted hash exists outside the input controls.
            state.PasswordHash = Sha512Crypt.Hash(PasswordInput.Password);
            return null;
        }

        // Starts from what Windows is set to: names, language and time zone.
        private void Prefill()
        {
            UserBox.Text = Sanitize(Environment.UserName, "_-");
            HostBox.Text = Sanitize(Environment.MachineName, "-");

            string language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            LanguageBox.SelectedIndex = language == "ko" ? 1 : language == "ja" ? 2 : 0;
            KeyboardBox.SelectedIndex = LanguageBox.SelectedIndex;

            string zone = TimeZoneInfo.Local.Id;
            TimeZoneBox.SelectedIndex = zone == "Korea Standard Time" ? 0 : zone == "Tokyo Standard Time" ? 1 : 2;

            _profile = DeviceInfo.FindProfile();
            if (_profile == null)
            {
                ProfilePanel.Visibility = Visibility.Collapsed;
            }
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
