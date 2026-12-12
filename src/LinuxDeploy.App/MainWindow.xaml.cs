using System.Windows;
using LinuxDeploy.App.Interop;

namespace LinuxDeploy.App
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            CoreVersionText.Text = "Core version: " + NativeCore.Version;
            FirmwareText.Text = "Firmware: " + NativeCore.GetFirmwareType();
        }
    }
}
