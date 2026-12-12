using System.Collections.Generic;
using System.Globalization;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Localization;

namespace LinuxDeploy.App.Preflight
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
            string name = L.T("Pre_Firmware");
            switch (report.Firmware)
            {
                case FirmwareType.Uefi:
                    return new PreflightCheck(name, CheckStatus.Pass, L.T("Pre_Firmware_Pass"));
                case FirmwareType.Bios:
                    return new PreflightCheck(name, CheckStatus.Blocked, L.T("Pre_Firmware_Bios"));
                default:
                    return new PreflightCheck(name, CheckStatus.Blocked, L.T("Pre_Firmware_Unknown"));
            }
        }

        private static PreflightCheck EvaluateDiskStyle(PreflightReport report)
        {
            string name = L.T("Pre_Disk");
            switch (report.SystemDiskStyle)
            {
                case PartitionStyle.Gpt:
                    return new PreflightCheck(name, CheckStatus.Pass, L.T("Pre_Disk_Pass"));
                case PartitionStyle.Mbr:
                    return new PreflightCheck(name, CheckStatus.Blocked, L.T("Pre_Disk_Mbr"));
                default:
                    return new PreflightCheck(name, CheckStatus.Blocked, L.T("Pre_Disk_Unknown"));
            }
        }

        private static PreflightCheck EvaluateSecureBoot(PreflightReport report)
        {
            string name = L.T("Pre_SecureBoot");
            switch (report.SecureBoot)
            {
                case TriState.No:
                    return new PreflightCheck(name, CheckStatus.Pass, L.T("Pre_SecureBoot_Pass"));
                case TriState.Yes:
                    return new PreflightCheck(name, CheckStatus.Blocked, L.T("Pre_SecureBoot_On"));
                default:
                    return new PreflightCheck(name, CheckStatus.Warning, L.T("Pre_SecureBoot_Unknown"));
            }
        }

        private static PreflightCheck EvaluateBitLocker(PreflightReport report)
        {
            string name = L.T("Pre_BitLocker");
            switch (report.BitLocker)
            {
                case BitLockerState.Off:
                    return new PreflightCheck(name, CheckStatus.Pass, L.T("Pre_BitLocker_Pass"));
                case BitLockerState.On:
                    return new PreflightCheck(name, CheckStatus.Warning, L.T("Pre_BitLocker_On"));
                case BitLockerState.Suspended:
                    return new PreflightCheck(name, CheckStatus.Warning, L.T("Pre_BitLocker_Suspended"));
                case BitLockerState.Converting:
                    return new PreflightCheck(name, CheckStatus.Blocked, L.T("Pre_BitLocker_Converting"));
                default:
                    return new PreflightCheck(name, CheckStatus.Warning, L.T("Pre_BitLocker_Unknown"));
            }
        }

        private static PreflightCheck EvaluateFastStartup(PreflightReport report)
        {
            string name = L.T("Pre_FastStartup");
            switch (report.FastStartup)
            {
                case TriState.No:
                    return new PreflightCheck(name, CheckStatus.Pass, L.T("Pre_FastStartup_Pass"));
                case TriState.Yes:
                    return new PreflightCheck(name, CheckStatus.Warning, L.T("Pre_FastStartup_On"),
                        handledAutomatically: true);
                default:
                    return new PreflightCheck(name, CheckStatus.Warning, L.T("Pre_FastStartup_Unknown"));
            }
        }

        private static PreflightCheck EvaluateFreeSpace(PreflightReport report)
        {
            string name = L.T("Pre_Space");
            if (report.SystemVolumeTotalBytes == 0)
            {
                return new PreflightCheck(name, CheckStatus.Blocked, L.T("Pre_Space_Unknown"));
            }

            string free = FormatGibibytes(report.SystemVolumeFreeBytes);
            string required = FormatGibibytes(MinimumFreeBytes);
            return report.SystemVolumeFreeBytes < MinimumFreeBytes
                ? new PreflightCheck(name, CheckStatus.Blocked, L.F("Pre_Space_Low", free, required))
                : new PreflightCheck(name, CheckStatus.Pass, L.F("Pre_Space_Pass", free, required));
        }

        private static PreflightCheck EvaluateEsp(PreflightReport report)
        {
            string name = L.T("Pre_Esp");
            if (report.EspSizeBytes == 0)
            {
                return new PreflightCheck(name, CheckStatus.Warning, L.T("Pre_Esp_Missing"));
            }

            string size = (report.EspSizeBytes / Mebibyte).ToString(CultureInfo.InvariantCulture);
            return report.EspSizeBytes < ComfortableEspBytes
                ? new PreflightCheck(name, CheckStatus.Warning, L.F("Pre_Esp_Small", size),
                    handledAutomatically: true)
                : new PreflightCheck(name, CheckStatus.Pass, L.F("Pre_Esp_Pass", size));
        }

        private static PreflightCheck EvaluatePower(PreflightReport report)
        {
            string name = L.T("Pre_Power");
            if (report.OnAcPower == TriState.Yes)
            {
                return new PreflightCheck(name, CheckStatus.Pass, L.T("Pre_Power_Pass"));
            }

            if (report.BatteryPercent < 0)
            {
                return new PreflightCheck(name, CheckStatus.Warning,
                    L.T(report.OnAcPower == TriState.Unknown ? "Pre_Power_Unknown" : "Pre_Power_NoAc"));
            }

            // A low battery does not block the wizard: the charge is checked
            // again right before the first change is made.
            return report.BatteryPercent < LowBatteryPercent
                ? new PreflightCheck(name, CheckStatus.Warning,
                    L.F("Pre_Power_Low", report.BatteryPercent, LowBatteryPercent))
                : new PreflightCheck(name, CheckStatus.Warning, L.F("Pre_Power_Battery", report.BatteryPercent));
        }

        private static string FormatGibibytes(ulong bytes)
        {
            double gibibytes = bytes / (double)Gibibyte;
            return gibibytes.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
