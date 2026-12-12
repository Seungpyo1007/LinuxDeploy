using System;
using Microsoft.Win32;

namespace LinuxDeploy.App.Wizard
{
    /// <summary>Identifies the computer model to match a device profile.</summary>
    public static class DeviceInfo
    {
        private const string BiosKey = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS";

        /// <summary>Returns the matching device profile name, or null.</summary>
        public static string FindProfile()
        {
            string product = Registry.GetValue(BiosKey, "SystemProductName", null) as string;
            if (product != null && product.IndexOf("GZ302", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "ASUS ROG Flow Z13 (2025)";
            }

            return null;
        }
    }
}
