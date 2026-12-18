using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LinuxDeploy.Engine.Interop;
using LinuxDeploy.Engine.Programs;
using LinuxDeploy.Engine.Wizard;

namespace LinuxDeploy.Engine.Install
{
    /// <summary>Turns the wizard answers into an <see cref="InstallPlan"/>.</summary>
    public static class PlanBuilder
    {
        public static InstallPlan Build(WizardState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            var plan = new InstallPlan
            {
                Mirror = state.Mirror,
                UserName = state.UserName,
                PasswordHash = state.PasswordHash,
                ComputerName = state.ComputerName,
                Locale = state.Language,
                TimeZone = state.TimeZone,
                Keyboard = state.Keyboard,
                Desktop = state.Desktop,
                FileSystem = state.FileSystem,
                DeviceProfile = state.DeviceProfileId,
                LinuxBytes = state.LinuxSizeGib * InstallPlan.Gibibyte,
                WindowsVolumeBytes = (long)state.Report.SystemVolumeTotalBytes,
                TurnOffFastStartup = state.Report.FastStartup == TriState.Yes,
                BitLockerOn = state.Report.BitLocker != BitLockerState.Off,
                CopyWifi = state.CopyWifi,
                HardwarePackages = state.HardwarePackages,
            };

            AddPrograms(plan, state.Programs, state.Browser);
            Validate(plan, (long)state.Report.SystemVolumeFreeBytes);
            return plan;
        }

        /// <summary>Turns the chosen programs into what the installer needs to know.</summary>
        public static void AddPrograms(InstallPlan plan, IEnumerable<ProgramEntry> programs, ProgramEntry browser)
        {
            string language = plan.Locale.Substring(0, 2);
            List<ProgramEntry> chosen = programs.ToList();
            plan.ProgramPackages = chosen
                .SelectMany(program => program.LanguagePackages.TryGetValue(language, out IList<string> extra)
                    ? program.Packages.Concat(extra)
                    : program.Packages)
                .Distinct()
                .ToList();
            plan.ProgramInstallers = chosen.Where(program => program.Installer != null)
                .Select(program => program.Installer)
                .Distinct()
                .ToList();
            plan.BrowserCommand = browser?.Command;
            plan.BrowserFile = browser?.DesktopFile;
        }

        /// <summary>
        /// Rejects plans the stages must never see. The wizard checks the
        /// same limits; this is the second line of defence.
        /// </summary>
        public static void Validate(InstallPlan plan, long windowsFreeBytes)
        {
            long minimum = WizardState.MinimumLinuxGib * InstallPlan.Gibibyte;
            long reserve = WizardState.WindowsReserveGib * InstallPlan.Gibibyte;

            if (plan.LinuxBytes < minimum)
            {
                throw new InvalidOperationException("The Linux size is below the minimum.");
            }

            if (windowsFreeBytes - plan.ShrinkBytes < reserve)
            {
                throw new InvalidOperationException("The plan leaves Windows too little free space.");
            }

            if (plan.FileSystem != "ext4" && plan.FileSystem != "btrfs")
            {
                throw new InvalidOperationException("Unsupported file system: " + plan.FileSystem);
            }
        }

        /// <summary>
        /// Technical summary for the log. Never contains the password hash.
        /// </summary>
        public static IList<string> Describe(InstallPlan plan)
        {
            string Gib(long bytes) =>
                (bytes / (double)InstallPlan.Gibibyte).ToString("0.##", CultureInfo.InvariantCulture) + " GiB";

            return new List<string>
            {
                "provider: " + plan.Provider + ", mirror: " + plan.Mirror,
                "user: " + plan.UserName + ", host: " + plan.ComputerName,
                "locale: " + plan.Locale + ", time zone: " + plan.TimeZone + ", keyboard: " + plan.Keyboard,
                "desktop: " + plan.Desktop + ", file system: " + plan.FileSystem
                    + ", device profile: " + (plan.DeviceProfile ?? "none"),
                "programs: " + (plan.ProgramPackages.Count + plan.ProgramInstallers.Count == 0
                    ? "none" : string.Join(" ", plan.ProgramPackages.Concat(plan.ProgramInstallers))),
                "hardware: " + (plan.HardwarePackages.Count == 0 ? "none" : string.Join(" ", plan.HardwarePackages)),
                "Windows volume: " + Gib(plan.WindowsVolumeBytes) + ", shrink by " + Gib(plan.ShrinkBytes),
                "new partitions: boot " + Gib(InstallPlan.LinuxBootBytes) + ", root " + Gib(plan.RootBytes)
                    + ", staging " + Gib(InstallPlan.StagingBytes),
                "turn off Fast Startup: " + (plan.TurnOffFastStartup ? "yes" : "no")
                    + ", hand over Wi-Fi: " + (plan.CopyWifi ? "yes" : "no"),
            };
        }
    }
}
