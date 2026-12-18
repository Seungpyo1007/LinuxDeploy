using LinuxDeploy.Engine.Profiles;
using Microsoft.Win32;

namespace LinuxDeploy.Engine.Wizard
{
    /// <summary>Identifies the computer model to match a device profile.</summary>
    public static class DeviceInfo
    {
        private const string BiosKey = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS";

        /// <summary>Returns the device profile for this computer, or null.</summary>
        public static DeviceProfile FindProfile()
        {
            string product = Registry.GetValue(BiosKey, "SystemProductName", null) as string;
            return DeviceProfile.FindByProduct(product);
        }
    }
}
