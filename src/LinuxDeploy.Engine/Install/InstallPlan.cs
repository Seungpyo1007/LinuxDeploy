using System;
using System.Collections.Generic;
using System.Globalization;

namespace LinuxDeploy.Engine.Install
{
    /// <summary>
    /// Everything the install stages need, derived once from the wizard
    /// answers. The plan is passed to the elevated worker over a pipe and is
    /// never written to disk, because it carries the password hash.
    /// </summary>
    public sealed class InstallPlan
    {
        public const long Mebibyte = 1L << 20;
        public const long Gibibyte = 1L << 30;

        /// <summary>Partition holding the boot loader and kernels of Linux.</summary>
        public const long LinuxBootBytes = Gibibyte;

        /// <summary>
        /// Temporary partition holding the installer. It is taken from the
        /// Linux size and handed back to Linux after the first start.
        /// </summary>
        public const long StagingBytes = 2 * Gibibyte;

        public string Provider { get; set; } = "arch";

        public string Mirror { get; set; } = "auto";

        public string UserName { get; set; }

        /// <summary>Salted hash in crypt(3) format; never the password itself.</summary>
        public string PasswordHash { get; set; }

        public string ComputerName { get; set; }

        public string Locale { get; set; }

        public string TimeZone { get; set; }

        public string Keyboard { get; set; }

        public string Desktop { get; set; }

        public string FileSystem { get; set; }

        /// <summary>Id of the device profile to apply, or null for none.</summary>
        public string DeviceProfile { get; set; }

        /// <summary>Space the user gave to Linux, including the staging partition.</summary>
        public long LinuxBytes { get; set; }

        /// <summary>Size of the Windows volume when the plan was made (SAF-3).</summary>
        public long WindowsVolumeBytes { get; set; }

        public bool TurnOffFastStartup { get; set; }

        /// <summary>True when BitLocker protects the Windows volume.</summary>
        public bool BitLockerOn { get; set; }

        /// <summary>True when the user agreed to hand the current Wi-Fi network to the installer.</summary>
        public bool CopyWifi { get; set; }

        /// <summary>Packages of the chosen programs.</summary>
        public IList<string> ProgramPackages { get; set; } = new List<string>();

        /// <summary>Install scripts of the chosen programs, run as the new user.</summary>
        public IList<string> ProgramInstallers { get; set; } = new List<string>();

        /// <summary>What starts the chosen browser, or null.</summary>
        public string BrowserCommand { get; set; }

        /// <summary>The chosen browser's entry in the program menu, or null.</summary>
        public string BrowserFile { get; set; }

        /// <summary>Packages the parts of this computer need, drivers among them.</summary>
        public IList<string> HardwarePackages { get; set; } = new List<string>();

        public long ShrinkBytes => LinuxBytes + LinuxBootBytes;

        public long RootBytes => LinuxBytes - StagingBytes;

        /// <summary>Turns the plan into `key=value` lines for the worker pipe.</summary>
        public IList<string> ToLines()
        {
            var lines = new List<string>();
            void Add(string key, string value)
            {
                if (value != null)
                {
                    lines.Add(key + "=" + value);
                }
            }

            Add("provider", Provider);
            Add("mirror", Mirror);
            Add("user", UserName);
            Add("hash", PasswordHash);
            Add("host", ComputerName);
            Add("locale", Locale);
            Add("timezone", TimeZone);
            Add("keyboard", Keyboard);
            Add("desktop", Desktop);
            Add("filesystem", FileSystem);
            Add("profile", DeviceProfile);
            Add("linux-bytes", LinuxBytes.ToString(CultureInfo.InvariantCulture));
            Add("windows-bytes", WindowsVolumeBytes.ToString(CultureInfo.InvariantCulture));
            Add("fast-startup-off", TurnOffFastStartup ? "1" : "0");
            Add("bitlocker", BitLockerOn ? "1" : "0");
            Add("wifi", CopyWifi ? "1" : "0");
            Add("programs", string.Join(" ", ProgramPackages));
            Add("installers", string.Join(" ", ProgramInstallers));
            Add("browser", BrowserCommand);
            Add("browser-file", BrowserFile);
            Add("hardware", string.Join(" ", HardwarePackages));
            return lines;
        }

        /// <summary>Reverse of <see cref="ToLines"/>. Unknown keys are an error.</summary>
        public static InstallPlan FromLines(IEnumerable<string> lines)
        {
            var plan = new InstallPlan();
            foreach (string line in lines)
            {
                int split = line.IndexOf('=');
                if (split <= 0)
                {
                    throw new FormatException("Malformed plan line.");
                }

                string key = line.Substring(0, split);
                string value = line.Substring(split + 1);
                switch (key)
                {
                    case "provider": plan.Provider = value; break;
                    case "mirror": plan.Mirror = value; break;
                    case "user": plan.UserName = value; break;
                    case "hash": plan.PasswordHash = value; break;
                    case "host": plan.ComputerName = value; break;
                    case "locale": plan.Locale = value; break;
                    case "timezone": plan.TimeZone = value; break;
                    case "keyboard": plan.Keyboard = value; break;
                    case "desktop": plan.Desktop = value; break;
                    case "filesystem": plan.FileSystem = value; break;
                    case "profile": plan.DeviceProfile = value; break;
                    case "linux-bytes": plan.LinuxBytes = long.Parse(value, CultureInfo.InvariantCulture); break;
                    case "windows-bytes": plan.WindowsVolumeBytes = long.Parse(value, CultureInfo.InvariantCulture); break;
                    case "fast-startup-off": plan.TurnOffFastStartup = value == "1"; break;
                    case "bitlocker": plan.BitLockerOn = value == "1"; break;
                    case "wifi": plan.CopyWifi = value == "1"; break;
                    case "programs": plan.ProgramPackages = Words(value); break;
                    case "installers": plan.ProgramInstallers = Words(value); break;
                    case "browser": plan.BrowserCommand = value; break;
                    case "browser-file": plan.BrowserFile = value; break;
                    case "hardware": plan.HardwarePackages = Words(value); break;
                    default: throw new FormatException("Unknown plan key: " + key);
                }
            }

            return plan;
        }

        private static IList<string> Words(string value)
        {
            return value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
