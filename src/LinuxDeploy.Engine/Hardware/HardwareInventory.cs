using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;

namespace LinuxDeploy.Engine.Hardware
{
    /// <summary>Lists the parts of this computer. Reads only, and needs no administrator rights.</summary>
    public static class HardwareInventory
    {
        private const string Query = "SELECT Name, PNPClass, HardwareID, CompatibleID, Present FROM Win32_PnPEntity";

        /// <summary>The parts, or null when Windows does not tell.</summary>
        public static IList<HardwareDevice> Read()
        {
            try
            {
                var devices = new List<HardwareDevice>();
                using (var searcher = new ManagementObjectSearcher(Query))
                using (ManagementObjectCollection entries = searcher.Get())
                {
                    foreach (ManagementBaseObject entry in entries)
                    {
                        using (entry)
                        {
                            if (entry["Present"] is bool present && !present)
                            {
                                continue;
                            }

                            HardwareDevice device = HardwareDevice.FromWindows(entry["Name"] as string, entry["PNPClass"] as string,
                                entry["HardwareID"] as string[], entry["CompatibleID"] as string[]);
                            if (device != null)
                            {
                                devices.Add(device);
                            }
                        }
                    }
                }

                return devices;
            }
            catch (Exception error) when (error is ManagementException || error is COMException
                || error is UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
