using System.Collections.Generic;
using LinuxDeploy.Engine.Interop;
using LinuxDeploy.Engine.Preflight;
using LinuxDeploy.Engine.Programs;

namespace LinuxDeploy.Engine.Wizard
{
    /// <summary>Answers collected across the wizard steps.</summary>
    public sealed class WizardState
    {
        public const int MinimumLinuxGib = 30;

        /// <summary>Free space Windows keeps after shrinking.</summary>
        public const int WindowsReserveGib = 20;

        public const int LinuxBootGib = 1;

        /// <summary>
        /// True when only the essential questions are asked and everything
        /// else keeps its recommended value.
        /// </summary>
        public bool SimpleMode { get; set; } = true;

        public PreflightReport Report { get; set; }

        public IReadOnlyList<PreflightCheck> Checks { get; set; }

        public string Distribution { get; set; } = "Arch Linux";

        // Choices from a fixed list are kept as ids ("auto", "en_US", "us",
        // "plasma") and turned into text only where they are shown.
        public string Mirror { get; set; } = "auto";

        public string UserName { get; set; }

        public string ComputerName { get; set; }

        public string Language { get; set; }

        public string TimeZone { get; set; }

        public string Keyboard { get; set; }

        public string Desktop { get; set; } = "plasma";

        /// <summary>Name of the device profile to apply, or null for none.</summary>
        public string DeviceProfile { get; set; }

        /// <summary>Packages the parts of this computer need, drivers among them.</summary>
        public IList<string> HardwarePackages { get; set; } = new List<string>();

        /// <summary>Programs to install along with Linux, in the order of the page.</summary>
        public IList<ProgramEntry> Programs { get; set; } = new List<ProgramEntry>();

        /// <summary>The browser links open in, or null when none was chosen.</summary>
        public ProgramEntry Browser { get; set; }

        public int LinuxSizeGib { get; set; }

        public string FileSystem { get; set; } = "ext4";

        public bool Encrypt { get; set; }

        /// <summary>Salted hash of the account password; the password itself is never kept.</summary>
        public string PasswordHash { get; set; }

        /// <summary>Id of the device profile to apply, or null for none.</summary>
        public string DeviceProfileId { get; set; }

        /// <summary>Name of the Wi-Fi network the computer is connected to, or null.</summary>
        public string WifiName { get; set; }

        /// <summary>True when the user agreed to hand that network to the installer.</summary>
        public bool CopyWifi { get; set; }

        /// <summary>
        /// Counts how often Install was pressed. The install step starts a
        /// run when the number changed, and not when it is merely shown again.
        /// </summary>
        public int InstallRequests { get; set; }

        /// <summary>
        /// Linux always gets a boot partition of its own, so the EFI system
        /// partition Windows starts from is never written to.
        /// </summary>
        public bool NeedsLinuxBootPartition => true;
    }
}
