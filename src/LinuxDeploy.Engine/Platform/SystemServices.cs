using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using LinuxDeploy.Engine.Interop;
using Microsoft.Win32;

namespace LinuxDeploy.Engine.Platform
{
    /// <summary>UEFI boot variables through the native core.</summary>
    public sealed class FirmwareService : IFirmwareService
    {
        public int CreateBootEntry(string description, DiskLayout disk, PartitionInfo partition, string loaderPath)
        {
            // The firmware counts places in the partition table on the disk;
            // the number Windows reports for a new partition is not that.
            var onDisk = new PartitionInfo
            {
                Number = GptTable.FindNumber(disk.DiskNumber, disk.SectorSize, partition.Id),
                Offset = partition.Offset,
                Size = partition.Size,
                Id = partition.Id,
            };
            return NativeCore.CreateBootEntry(description, Target(disk, onDisk), loaderPath);
        }

        public void DeleteBootEntry(int number) => NativeCore.DeleteBootEntry(number);

        public void SetBootNext(int number) => NativeCore.SetBootNext(number);

        public void ClearBootNext() => NativeCore.ClearBootNext();

        public int DeleteBootEntriesFor(Guid partition) => NativeCore.DeleteBootEntriesFor(partition);

        /// <summary>Describes a partition the way a boot option names it.</summary>
        public static BootTarget Target(DiskLayout disk, PartitionInfo partition)
        {
            return BootTarget.Create(partition.Number, partition.Offset / disk.SectorSize,
                partition.Size / disk.SectorSize, partition.Id);
        }
    }

    /// <summary>Windows settings and state outside the disk.</summary>
    public sealed class SystemSettings : ISystemSettings
    {
        private const string PowerKey = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power";
        private const string FastStartupValue = "HiberbootEnabled";

        public bool? FastStartup
        {
            get
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(PowerKey))
                {
                    return key?.GetValue(FastStartupValue) is int value ? value != 0 : (bool?)null;
                }
            }
        }

        public void SetFastStartup(bool enabled)
        {
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(PowerKey, true))
            {
                if (key == null)
                {
                    throw new InvalidOperationException("The power settings key was not found.");
                }

                key.SetValue(FastStartupValue, enabled ? 1 : 0, RegistryValueKind.DWord);
            }
        }

        public PowerState ReadPower()
        {
            var state = new PowerState();
            if (GetSystemPowerStatus(out SystemPowerStatus status))
            {
                state.OnMains = status.AcLineStatus == 1 ? true : status.AcLineStatus == 0 ? false : (bool?)null;

                // 255 is "unknown"; flag 128 means the computer has no battery.
                state.BatteryPercent = status.BatteryLifePercent <= 100 && (status.BatteryFlag & 128) == 0
                    ? status.BatteryLifePercent
                    : -1;
            }

            return state;
        }

        public WifiNetwork ReadWifi(bool withKey) => Wlan.ReadConnected(withKey);

        public void Restart()
        {
            Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            });
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemPowerStatus
        {
            public byte AcLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public int BatteryLifeTime;
            public int BatteryFullLifeTime;
        }
    }

    /// <summary>The Wi-Fi network this computer is connected to, from the WLAN service.</summary>
    public static class Wlan
    {
        private const int CurrentConnection = 7;
        private const int Connected = 1;
        private const uint PlaintextKey = 4;

        // WLAN_INTERFACE_INFO: identifier, description (256 characters), state.
        private const int InterfaceSize = 16 + 512 + 4;

        // WLAN_CONNECTION_ATTRIBUTES: two enumerations, then the profile
        // name (256 characters), then the network name with its length.
        private const int ProfileNameOffset = 8;
        private const int SsidLengthOffset = 8 + 512;

        public static WifiNetwork ReadConnected(bool withKey)
        {
            IntPtr handle;
            try
            {
                if (WlanOpenHandle(2, IntPtr.Zero, out _, out handle) != 0)
                {
                    return null;
                }
            }
            catch (Exception error) when (error is DllNotFoundException || error is EntryPointNotFoundException)
            {
                // Windows editions without the wireless feature do not have the library.
                return null;
            }

            IntPtr list = IntPtr.Zero;
            try
            {
                if (WlanEnumInterfaces(handle, IntPtr.Zero, out list) != 0)
                {
                    return null;
                }

                int count = Marshal.ReadInt32(list);
                for (int i = 0; i < count; i++)
                {
                    IntPtr entry = list + 8 + i * InterfaceSize;
                    if (Marshal.ReadInt32(entry, 16 + 512) != Connected)
                    {
                        continue;
                    }

                    var id = (Guid)Marshal.PtrToStructure(entry, typeof(Guid));
                    WifiNetwork network = ReadConnection(handle, id, withKey);
                    if (network != null)
                    {
                        return network;
                    }
                }

                return null;
            }
            finally
            {
                if (list != IntPtr.Zero)
                {
                    WlanFreeMemory(list);
                }

                WlanCloseHandle(handle, IntPtr.Zero);
            }
        }

        private static WifiNetwork ReadConnection(IntPtr handle, Guid id, bool withKey)
        {
            if (WlanQueryInterface(handle, ref id, CurrentConnection, IntPtr.Zero, out _, out IntPtr data, out _) != 0)
            {
                return null;
            }

            string profile;
            var network = new WifiNetwork();
            try
            {
                profile = Marshal.PtrToStringUni(data + ProfileNameOffset);
                int length = Math.Min(Marshal.ReadInt32(data, SsidLengthOffset), 32);
                var ssid = new byte[length];
                Marshal.Copy(data + SsidLengthOffset + 4, ssid, 0, length);
                network.Name = Encoding.UTF8.GetString(ssid);
            }
            finally
            {
                WlanFreeMemory(data);
            }

            if (string.IsNullOrEmpty(network.Name))
            {
                return null;
            }

            uint flags = withKey ? PlaintextKey : 0;
            if (WlanGetProfile(handle, ref id, profile, IntPtr.Zero, out IntPtr xml, ref flags, out _) != 0)
            {
                network.Unsupported = true;
                return network;
            }

            try
            {
                ReadProfile(Marshal.PtrToStringUni(xml), network, withKey);
            }
            catch (XmlException)
            {
                network.Unsupported = true;
            }
            finally
            {
                WlanFreeMemory(xml);
            }

            return network;
        }

        // Only networks that are joined with nothing but a name and a key
        // can be handed to the installer.
        public static void ReadProfile(string xml, WifiNetwork network, bool withKey)
        {
            var document = new XmlDocument { XmlResolver = null };
            document.LoadXml(xml);

            string Value(string name)
            {
                return document.SelectSingleNode("//*[local-name()='" + name + "']")?.InnerText;
            }

            string authentication = Value("authentication");
            switch (authentication)
            {
                case "open":
                    // "open" with a key is the long broken WEP.
                    network.Unsupported = Value("keyMaterial") != null;
                    return;
                case "WPAPSK":
                case "WPA2PSK":
                    break;
                case "WPA3SAE":
                    network.UsesSae = true;
                    break;
                default:
                    network.Unsupported = true;
                    return;
            }

            if (!withKey)
            {
                return;
            }

            // Without elevation Windows hands out the key encrypted.
            if (Value("protected") != "false" || string.IsNullOrEmpty(Value("keyMaterial")))
            {
                network.Unsupported = true;
                return;
            }

            network.Key = Value("keyMaterial");
        }

        [DllImport("wlanapi.dll")]
        private static extern uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);

        [DllImport("wlanapi.dll")]
        private static extern uint WlanQueryInterface(IntPtr handle, ref Guid interfaceId, int code, IntPtr reserved,
            out uint size, out IntPtr data, out int valueType);

        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
        private static extern uint WlanGetProfile(IntPtr handle, ref Guid interfaceId, string profileName, IntPtr reserved,
            out IntPtr xml, ref uint flags, out uint access);

        [DllImport("wlanapi.dll")]
        private static extern void WlanFreeMemory(IntPtr memory);
    }
}
