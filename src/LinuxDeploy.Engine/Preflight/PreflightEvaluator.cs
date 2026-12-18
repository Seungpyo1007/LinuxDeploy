using System.Collections.Generic;
using System.Globalization;
using LinuxDeploy.Engine.Interop;
using LinuxDeploy.Engine.Localization;

namespace LinuxDeploy.Engine.Preflight
{
    /// <summary>Turns the raw facts from the native core into requirements.</summary>
    public static class PreflightEvaluator
    {
        private const ulong Mebibyte = 1024UL * 1024UL;
        private const ulong Gibibyte = 1024UL * Mebibyte;

        /// <summary>
        /// Smallest Linux installation (30 GiB) plus its boot partition (1 GiB)
        /// plus the space Windows keeps free afterwards (20 GiB).
        /// </summary>
        public const ulong MinimumFreeBytes = 51UL * Gibibyte;

        /// <summary>Below this the existing ESP cannot also hold a Linux kernel and initramfs.</summary>
        public const ulong ComfortableEspBytes = 300UL * Mebibyte;

        public const int LowBatteryPercent = 30;

        public static IReadOnlyList<PreflightCheck> Evaluate(PreflightReport report)
        {
            return new[]
            {
                EvaluateFirmware(report),
                EvaluateDiskStyle(report),
                EvaluateSecureBoot(report),
                EvaluateBitLocker(report),
                EvaluateFastStartup(report),
                EvaluateFreeSpace(report),
                EvaluateEsp(report),
                EvaluatePower(report),
            };
        }

        private static PreflightCheck EvaluateFirmware(PreflightReport report)
        {
            switch (report.Firmware)
            {
                case FirmwareType.Uefi:
                    return Pass("Firmware", L.T("Pre_Firmware_Pass"));
                case FirmwareType.Bios:
                    return Blocked("Firmware", L.T("Pre_Firmware_Bios"), "Help_Legacy");
                default:
                    return Blocked("Firmware", L.T("Pre_Firmware_Unknown"));
            }
        }

        private static PreflightCheck EvaluateDiskStyle(PreflightReport report)
        {
            switch (report.SystemDiskStyle)
            {
                case PartitionStyle.Gpt:
                    return Pass("Disk", L.T("Pre_Disk_Pass"));
                case PartitionStyle.Mbr:
                    return Blocked("Disk", L.T("Pre_Disk_Mbr"), "Help_Legacy");
                default:
                    return Blocked("Disk", L.T("Pre_Disk_Unknown"));
            }
        }

        private static PreflightCheck EvaluateSecureBoot(PreflightReport report)
        {
            switch (report.SecureBoot)
            {
                case TriState.No:
                    return Pass("SecureBoot", L.T("Pre_SecureBoot_Pass"));
                case TriState.Yes:
                    return Blocked("SecureBoot", L.T("Pre_SecureBoot_On"), "Help_SecureBoot");
                default:
                    return Warning("SecureBoot", L.T("Pre_SecureBoot_Unknown"), "Help_SecureBoot");
            }
        }

        private static PreflightCheck EvaluateBitLocker(PreflightReport report)
        {
            switch (report.BitLocker)
            {
                case BitLockerState.Off:
                    return Pass("BitLocker", L.T("Pre_BitLocker_Pass"));
                case BitLockerState.On:
                    return Warning("BitLocker", L.T("Pre_BitLocker_On"), "Help_BitLocker");
                case BitLockerState.Suspended:
                    return Warning("BitLocker", L.T("Pre_BitLocker_Suspended"), "Help_BitLocker");
                case BitLockerState.Converting:
                    return Blocked("BitLocker", L.T("Pre_BitLocker_Converting"), "Help_BitLockerWait");
                default:
                    return Warning("BitLocker", L.T("Pre_BitLocker_Unknown"), "Help_BitLocker");
            }
        }

        private static PreflightCheck EvaluateFastStartup(PreflightReport report)
        {
            switch (report.FastStartup)
            {
                case TriState.No:
                    return Pass("FastStartup", L.T("Pre_FastStartup_Pass"));
                case TriState.Yes:
                    return Warning("FastStartup", L.T("Pre_FastStartup_On"), handled: true);
                default:
                    return Warning("FastStartup", L.T("Pre_FastStartup_Unknown"));
            }
        }

        private static PreflightCheck EvaluateFreeSpace(PreflightReport report)
        {
            if (report.SystemVolumeTotalBytes == 0)
            {
                return Blocked("Space", L.T("Pre_Space_Unknown"));
            }

            string free = FormatGibibytes(report.SystemVolumeFreeBytes);
            string required = FormatGibibytes(MinimumFreeBytes);
            return report.SystemVolumeFreeBytes < MinimumFreeBytes
                ? Blocked("Space", L.F("Pre_Space_Low", free, required), "Help_Space")
                : Pass("Space", L.F("Pre_Space_Pass", free, required));
        }

        private static PreflightCheck EvaluateEsp(PreflightReport report)
        {
            if (report.EspSizeBytes == 0)
            {
                return Warning("Esp", L.T("Pre_Esp_Missing"));
            }

            string size = (report.EspSizeBytes / Mebibyte).ToString(CultureInfo.InvariantCulture);
            return report.EspSizeBytes < ComfortableEspBytes
                ? Warning("Esp", L.F("Pre_Esp_Small", size), handled: true)
                : Pass("Esp", L.F("Pre_Esp_Pass", size));
        }

        private static PreflightCheck EvaluatePower(PreflightReport report)
        {
            if (report.OnAcPower == TriState.Yes)
            {
                return Pass("Power", L.T("Pre_Power_Pass"));
            }

            if (report.BatteryPercent < 0)
            {
                return Warning("Power",
                    L.T(report.OnAcPower == TriState.Unknown ? "Pre_Power_Unknown" : "Pre_Power_NoAc"),
                    "Help_Power");
            }

            // A low battery does not block the wizard: the charge is checked
            // again right before the first change is made.
            return report.BatteryPercent < LowBatteryPercent
                ? Warning("Power", L.F("Pre_Power_Low", report.BatteryPercent, LowBatteryPercent), "Help_Power")
                : Warning("Power", L.F("Pre_Power_Battery", report.BatteryPercent), "Help_Power");
        }

        // The id selects the everyday name ("Pre_<id>") and the technical
        // name ("Pre_<id>_Term") of a check.
        private static PreflightCheck Pass(string id, string detail)
        {
            return Create(id, CheckStatus.Pass, detail, null, false);
        }

        private static PreflightCheck Warning(string id, string detail, string helpKey = null, bool handled = false)
        {
            return Create(id, CheckStatus.Warning, detail, helpKey, handled);
        }

        private static PreflightCheck Blocked(string id, string detail, string helpKey = null)
        {
            return Create(id, CheckStatus.Blocked, detail, helpKey, false);
        }

        private static PreflightCheck Create(string id, CheckStatus status, string detail, string helpKey,
            bool handled)
        {
            return new PreflightCheck(L.T("Pre_" + id), L.T("Pre_" + id + "_Term"), status, detail,
                helpKey == null ? null : L.T(helpKey), handled);
        }

        private static string FormatGibibytes(ulong bytes)
        {
            double gibibytes = bytes / (double)Gibibyte;
            return gibibytes.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
