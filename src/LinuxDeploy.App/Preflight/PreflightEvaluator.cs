using System.Collections.Generic;
using System.Globalization;
using LinuxDeploy.App.Interop;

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
            const string name = "UEFI firmware";
            switch (report.Firmware)
            {
                case FirmwareType.Uefi:
                    return new PreflightCheck(name, CheckStatus.Pass, "Windows was booted in UEFI mode.");
                case FirmwareType.Bios:
                    return new PreflightCheck(name, CheckStatus.Blocked,
                        "Windows was booted in legacy BIOS mode. Only UEFI systems are supported.");
                default:
                    return new PreflightCheck(name, CheckStatus.Blocked, "The firmware type could not be determined.");
            }
        }

        private static PreflightCheck EvaluateDiskStyle(PreflightReport report)
        {
            const string name = "GPT system disk";
            switch (report.SystemDiskStyle)
            {
                case PartitionStyle.Gpt:
                    return new PreflightCheck(name, CheckStatus.Pass, "The system disk uses a GPT partition table.");
                case PartitionStyle.Mbr:
                    return new PreflightCheck(name, CheckStatus.Blocked,
                        "The system disk uses an MBR partition table. Only GPT disks are supported.");
                default:
                    return new PreflightCheck(name, CheckStatus.Blocked,
                        "The partition table of the system disk could not be read.");
            }
        }

        private static PreflightCheck EvaluateSecureBoot(PreflightReport report)
        {
            const string name = "Secure Boot";
            switch (report.SecureBoot)
            {
                case TriState.No:
                    return new PreflightCheck(name, CheckStatus.Pass, "Secure Boot is disabled.");
                case TriState.Yes:
                    return new PreflightCheck(name, CheckStatus.Blocked,
                        "Secure Boot is enabled and the installer cannot boot with it. " +
                        "Disable it in the firmware setup before installing.");
                default:
                    return new PreflightCheck(name, CheckStatus.Warning,
                        "The Secure Boot state could not be determined. Make sure it is disabled in the firmware setup.");
            }
        }

        private static PreflightCheck EvaluateBitLocker(PreflightReport report)
        {
            const string name = "BitLocker";
            switch (report.BitLocker)
            {
                case BitLockerState.Off:
                    return new PreflightCheck(name, CheckStatus.Pass, "The Windows volume is not encrypted.");
                case BitLockerState.On:
                    return new PreflightCheck(name, CheckStatus.Warning,
                        "The Windows volume is encrypted. Back up the recovery key first: changing boot " +
                        "settings makes Windows ask for it on the next start.");
                case BitLockerState.Suspended:
                    return new PreflightCheck(name, CheckStatus.Warning,
                        "BitLocker protection is suspended. Keep the recovery key at hand.");
                case BitLockerState.Converting:
                    return new PreflightCheck(name, CheckStatus.Blocked,
                        "The Windows volume is still being encrypted or decrypted. Wait until that finishes.");
                default:
                    return new PreflightCheck(name, CheckStatus.Warning,
                        "The BitLocker state could not be determined. If the volume is encrypted, " +
                        "back up the recovery key first.");
            }
        }

        private static PreflightCheck EvaluateFastStartup(PreflightReport report)
        {
            const string name = "Fast Startup";
            switch (report.FastStartup)
            {
                case TriState.No:
                    return new PreflightCheck(name, CheckStatus.Pass, "Fast Startup is disabled.");
                case TriState.Yes:
                    return new PreflightCheck(name, CheckStatus.Warning,
                        "Fast Startup is enabled. It leaves the Windows volume in a hibernated state that " +
                        "is unsafe to access from Linux, so it is turned off during installation.",
                        handledAutomatically: true);
                default:
                    return new PreflightCheck(name, CheckStatus.Warning,
                        "The Fast Startup setting could not be read.");
            }
        }

        private static PreflightCheck EvaluateFreeSpace(PreflightReport report)
        {
            const string name = "Free disk space";
            if (report.SystemVolumeTotalBytes == 0)
            {
                return new PreflightCheck(name, CheckStatus.Blocked,
                    "The free space on the Windows volume could not be read.");
            }

            string free = FormatGibibytes(report.SystemVolumeFreeBytes);
            string required = FormatGibibytes(MinimumFreeBytes);
            if (report.SystemVolumeFreeBytes < MinimumFreeBytes)
            {
                return new PreflightCheck(name, CheckStatus.Blocked,
                    free + " free on the Windows volume; at least " + required + " is required.");
            }

            return new PreflightCheck(name, CheckStatus.Pass,
                free + " free on the Windows volume (" + required + " required).");
        }

        private static PreflightCheck EvaluateEsp(PreflightReport report)
        {
            const string name = "EFI system partition";
            if (report.EspSizeBytes == 0)
            {
                return new PreflightCheck(name, CheckStatus.Warning,
                    "No EFI system partition was found on the system disk.");
            }

            string size = (report.EspSizeBytes / Mebibyte).ToString(CultureInfo.InvariantCulture) + " MiB";
            if (report.EspSizeBytes < ComfortableEspBytes)
            {
                return new PreflightCheck(name, CheckStatus.Warning,
                    "The EFI system partition is only " + size +
                    ". A separate boot partition will be created for Linux instead of sharing it.",
                    handledAutomatically: true);
            }

            return new PreflightCheck(name, CheckStatus.Pass, "The EFI system partition is " + size + ".");
        }

        private static PreflightCheck EvaluatePower(PreflightReport report)
        {
            const string name = "Power";
            if (report.OnAcPower == TriState.Yes)
            {
                return new PreflightCheck(name, CheckStatus.Pass, "The computer is plugged in.");
            }

            if (report.BatteryPercent < 0)
            {
                return report.OnAcPower == TriState.Unknown
                    ? new PreflightCheck(name, CheckStatus.Warning, "The power source could not be determined.")
                    : new PreflightCheck(name, CheckStatus.Warning, "The computer is not on AC power.");
            }

            string percent = report.BatteryPercent.ToString(CultureInfo.InvariantCulture) + "%";
            // A low battery does not block the wizard: the charge is checked
            // again right before the first change is made.
            if (report.BatteryPercent < LowBatteryPercent)
            {
                return new PreflightCheck(name, CheckStatus.Warning,
                    "Running on battery at " + percent + ". Installation will not start below " +
                    LowBatteryPercent.ToString(CultureInfo.InvariantCulture) + "% without the charger.");
            }

            return new PreflightCheck(name, CheckStatus.Warning,
                "Running on battery at " + percent + ". Plug in the charger before installing.");
        }

        private static string FormatGibibytes(ulong bytes)
        {
            double gibibytes = bytes / (double)Gibibyte;
            return gibibytes.ToString("0.#", CultureInfo.InvariantCulture) + " GiB";
        }
    }
}
