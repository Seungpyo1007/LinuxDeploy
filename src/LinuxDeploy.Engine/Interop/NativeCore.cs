using System;
using System.Runtime.InteropServices;

namespace LinuxDeploy.Engine.Interop
{
    /// <summary>Mirrors <c>ld_status</c> in linuxdeploy/core.h.</summary>
    public enum CoreStatus
    {
        Ok = 0,
        InvalidArgument = 1,
        Internal = 2,
        AccessDenied = 3,
        BufferTooSmall = 4,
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

    /// <summary>Mirrors <c>ld_boot_target</c> in linuxdeploy/firmware.h.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BootTarget
    {
        public uint StructSize;
        public uint PartitionNumber;
        public ulong StartLba;
        public ulong SizeLba;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
        public byte[] PartitionGuid;

        public static BootTarget Create(int partitionNumber, long startLba, long sizeLba, Guid partition)
        {
            return new BootTarget
            {
                StructSize = (uint)Marshal.SizeOf(typeof(BootTarget)),
                PartitionNumber = (uint)partitionNumber,
                StartLba = (ulong)startLba,
                SizeLba = (ulong)sizeLba,

                // Guid.ToByteArray uses the byte order of the native GUID structure.
                PartitionGuid = partition.ToByteArray(),
            };
        }
    }

    /// <summary>P/Invoke surface of LinuxDeploy.Core.dll.</summary>
    public static class NativeCore
    {
        private const string Library = "LinuxDeploy.Core.dll";

        [DllImport(Library, EntryPoint = "ld_core_version", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr CoreVersion();

        [DllImport(Library, EntryPoint = "ld_preflight_run", CallingConvention = CallingConvention.Cdecl)]
        private static extern CoreStatus PreflightRun(ref PreflightReport report);

        [DllImport(Library, EntryPoint = "ld_boot_option_build", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private static extern CoreStatus BootOptionBuild(string description, ref BootTarget target, string loaderPath,
            byte[] buffer, uint capacity, out uint size);

        [DllImport(Library, EntryPoint = "ld_boot_entry_create", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)]
        private static extern CoreStatus BootEntryCreate(string description, ref BootTarget target, string loaderPath,
            out ushort number);

        [DllImport(Library, EntryPoint = "ld_boot_entry_delete", CallingConvention = CallingConvention.Cdecl)]
        private static extern CoreStatus BootEntryDelete(ushort number);

        [DllImport(Library, EntryPoint = "ld_boot_next_set", CallingConvention = CallingConvention.Cdecl)]
        private static extern CoreStatus BootNextSet(ushort number);

        [DllImport(Library, EntryPoint = "ld_boot_next_clear", CallingConvention = CallingConvention.Cdecl)]
        private static extern CoreStatus BootNextClear();

        [DllImport(Library, EntryPoint = "ld_boot_entries_delete_for_partition", CallingConvention = CallingConvention.Cdecl)]
        private static extern CoreStatus BootEntriesDeleteForPartition(byte[] partitionGuid, out uint removed);

        /// <summary>Bytes of the boot option the other calls would store. Changes nothing.</summary>
        public static byte[] BuildBootOption(string description, BootTarget target, string loaderPath)
        {
            var buffer = new byte[2048];
            Require(BootOptionBuild(description, ref target, loaderPath, buffer, (uint)buffer.Length, out uint size),
                "build the boot option");
            Array.Resize(ref buffer, (int)size);
            return buffer;
        }

        public static int CreateBootEntry(string description, BootTarget target, string loaderPath)
        {
            Require(BootEntryCreate(description, ref target, loaderPath, out ushort number), "create the boot option");
            return number;
        }

        public static void DeleteBootEntry(int number) => Require(BootEntryDelete((ushort)number), "delete the boot option");

        public static void SetBootNext(int number) => Require(BootNextSet((ushort)number), "select the boot option");

        public static void ClearBootNext() => Require(BootNextClear(), "clear the one-time boot selection");

        public static int DeleteBootEntriesFor(Guid partition)
        {
            Require(BootEntriesDeleteForPartition(partition.ToByteArray(), out uint removed), "delete boot options");
            return (int)removed;
        }

        private static void Require(CoreStatus status, string what)
        {
            if (status == CoreStatus.AccessDenied)
            {
                throw new UnauthorizedAccessException("Could not " + what + ": administrator rights are needed.");
            }

            if (status != CoreStatus.Ok)
            {
                throw new InvalidOperationException("Could not " + what + ": " + status);
            }
        }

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
