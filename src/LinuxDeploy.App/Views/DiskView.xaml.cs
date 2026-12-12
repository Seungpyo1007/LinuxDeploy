using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class DiskView : UserControl, IWizardStep
    {
        private const double Gibibyte = 1024d * 1024d * 1024d;
        private const double Mebibyte = 1024d * 1024d;
        private const int DefaultLinuxGib = 200;
        private const int SliderStepGib = 5;

        // Share of the bar the two fixed end segments leave to Windows and Linux.
        private const double ResizableShare = 94;
        private const double BootShare = 4;

        private bool _initialized;
        private double _windowsGib;
        private double _freeGib;
        private int _bootGib;

        public DiskView()
        {
            InitializeComponent();
        }

        public string Title => "Make room for Linux";

        public string Subtitle => "Windows is only made smaller. No existing partition is deleted or formatted.";

        public void Enter(WizardState state)
        {
            _windowsGib = state.Report.SystemVolumeTotalBytes / Gibibyte;
            _freeGib = state.Report.SystemVolumeFreeBytes / Gibibyte;
            _bootGib = state.NeedsLinuxBootPartition ? WizardState.LinuxBootGib : 0;

            double available = _freeGib - _bootGib - WizardState.WindowsReserveGib;
            int maximum = (int)(Math.Floor(available / SliderStepGib) * SliderStepGib);
            maximum = Math.Max(maximum, WizardState.MinimumLinuxGib);

            SizeSlider.Maximum = maximum;
            if (!_initialized)
            {
                _initialized = true;
                SizeSlider.Value = Math.Min(DefaultLinuxGib, maximum);
            }

            NowWindowsText.Text = "Windows · " + Format(_windowsGib) + " GiB, " + Format(_freeGib) + " free";
            MinimumText.Text = WizardState.MinimumLinuxGib + " GiB minimum";
            MaximumText.Text = maximum + " GiB maximum";

            string esp = (state.Report.EspSizeBytes / Mebibyte).ToString("0", CultureInfo.InvariantCulture);
            LegendText.Text = "Grey: EFI system partition (" + esp + " MiB) and other small partitions, unchanged."
                + (_bootGib > 0 ? " Dark grey: new " + _bootGib + " GiB Linux boot partition." : string.Empty);

            UpdateLayoutPreview();
        }

        public string Leave(WizardState state)
        {
            int size = (int)SizeSlider.Value;
            if (_freeGib - _bootGib - size < WizardState.WindowsReserveGib)
            {
                return "There is not enough free space to keep " + WizardState.WindowsReserveGib
                    + " GiB free for Windows.";
            }

            state.LinuxSizeGib = size;
            state.FileSystem = (string)((ComboBoxItem)FileSystemBox.SelectedItem).Content;
            state.Encrypt = EncryptCheck.IsChecked == true;
            return null;
        }

        private void OnSizeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            // Raised once while the control is still being constructed.
            if (_initialized)
            {
                UpdateLayoutPreview();
            }
        }

        private void UpdateLayoutPreview()
        {
            int size = (int)SizeSlider.Value;
            double bootShare = _bootGib > 0 ? BootShare : 0;
            double shared = ResizableShare - bootShare;
            double linuxShare = shared * size / (_windowsGib - _bootGib);

            AfterWindowsColumn.Width = new GridLength(shared - linuxShare, GridUnitType.Star);
            AfterBootColumn.Width = new GridLength(bootShare, GridUnitType.Star);
            AfterLinuxColumn.Width = new GridLength(linuxShare, GridUnitType.Star);

            SizeText.Text = size + " GiB";
            AfterLinuxText.Text = "Linux · " + size + " GiB";
            AfterWindowsText.Text = "Windows · " + Format(_windowsGib - _bootGib - size) + " GiB";
            WindowsFreeText.Text = "Windows keeps " + Format(_freeGib - _bootGib - size) + " GiB free";
        }

        private static string Format(double gibibytes)
        {
            return gibibytes.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
