using System;
using System.Runtime.InteropServices;

namespace LinuxDeploy.App.Interop
{
    /// <summary>Mirrors <c>ld_firmware_type</c> in linuxdeploy/core.h.</summary>
    public enum FirmwareType
    {
        Unknown = 0,
        Bios = 1,
        Uefi = 2,
    }

    /// <summary>P/Invoke surface of LinuxDeploy.Core.dll.</summary>
    internal static class NativeCore
    {
        private const string Library = "LinuxDeploy.Core.dll";

        [DllImport(Library, EntryPoint = "ld_core_version", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr CoreVersion();

        [DllImport(Library, EntryPoint = "ld_firmware_get_type", CallingConvention = CallingConvention.Cdecl)]
        private static extern FirmwareType FirmwareGetType();

        // The native string is static storage, so it is copied and never freed.
        public static string Version => Marshal.PtrToStringUni(CoreVersion());

        public static FirmwareType GetFirmwareType() => FirmwareGetType();
    }
}
