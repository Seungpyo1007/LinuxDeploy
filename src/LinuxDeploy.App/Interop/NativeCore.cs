using System;
using System.Runtime.InteropServices;

namespace LinuxDeploy.App.Interop
{
    /// <summary>Mirrors <c>ld_status</c> in linuxdeploy/core.h.</summary>
    public enum CoreStatus
    {
        Ok = 0,
        InvalidArgument = 1,
        Internal = 2,
    }

    /// <summary>Mirrors <c>ld_tristate</c> in linuxdeploy/core.h.</summary>
    public enum TriState
    {
        Unknown = 0,
        No = 1,
        Yes = 2,
    }

    /// <summary>Mirrors <c>ld_firmware_type</c> in linuxdeploy/core.h.</summary>
    public enum FirmwareType
    {
        Unknown = 0,
        Bios = 1,
        Uefi = 2,
    }

    /// <summary>Mirrors <c>ld_bitlocker_state</c> in linuxdeploy/preflight.h.</summary>
    public enum BitLockerState
    {
        Unknown = 0,
        Off = 1,
        On = 2,
        Suspended = 3,
        Converting = 4,
    }

    /// <summary>Mirrors <c>ld_partition_style</c> in linuxdeploy/preflight.h.</summary>
    public enum PartitionStyle
    {
        Unknown = 0,
        Mbr = 1,
        Gpt = 2,
    }

    /// <summary>Mirrors <c>ld_preflight_report</c> in linuxdeploy/preflight.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct PreflightReport
    {
        public uint StructSize;
        public FirmwareType Firmware;
        public TriState SecureBoot;
        public BitLockerState BitLocker;
        public TriState FastStartup;
        public PartitionStyle SystemDiskStyle;
        public TriState OnAcPower;
        public int BatteryPercent;
        public ulong SystemVolumeTotalBytes;
        public ulong SystemVolumeFreeBytes;
        public ulong EspSizeBytes;
    }

    /// <summary>P/Invoke surface of LinuxDeploy.Core.dll.</summary>
    internal static class NativeCore
    {
        private const string Library = "LinuxDeploy.Core.dll";

        [DllImport(Library, EntryPoint = "ld_core_version", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr CoreVersion();

        [DllImport(Library, EntryPoint = "ld_preflight_run", CallingConvention = CallingConvention.Cdecl)]
        private static extern CoreStatus PreflightRun(ref PreflightReport report);

        // The native string is static storage, so it is copied and never freed.
        public static string Version => Marshal.PtrToStringUni(CoreVersion());

        public static PreflightReport RunPreflight()
        {
            var report = new PreflightReport
            {
                StructSize = (uint)Marshal.SizeOf(typeof(PreflightReport)),
            };

            CoreStatus status = PreflightRun(ref report);
            if (status != CoreStatus.Ok)
            {
                throw new InvalidOperationException("Preflight failed in the native core: " + status);
            }

            return report;
        }
    }
}
