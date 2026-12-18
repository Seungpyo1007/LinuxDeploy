using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using LinuxDeploy.Engine.BootMenu;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Localization;
using LinuxDeploy.Engine.Platform;
using LinuxDeploy.Engine.Profiles;
using LinuxDeploy.Engine.Programs;

namespace LinuxDeploy.Engine.Providers.Arch
{
    /// <summary>Arch Linux: image lookup and the unattended installer.</summary>
    public sealed class ArchProvider : IDistributionProvider
    {
        public const string ScriptPath = "linuxdeploy/install.sh";
        public const string ConfigPath = "linuxdeploy/config.env";

        /// <summary>Settings files for a new user's home folder, when the desktop needs any.</summary>
        public const string HomePath = "linuxdeploy/home/";

        /// <summary>The command that tells in Linux which parts have a driver (HW-7).</summary>
        public const string HardwarePath = "linuxdeploy/linuxdeploy-hardware";

        /// <summary>Where the guide to the first steps is put on the staging partition.</summary>
        public const string GuidePath = "linuxdeploy/guide/";

        /// <summary>Where the login screen for Hyprland is put on the staging partition.</summary>
        public const string LoginPath = "linuxdeploy/login/";

        /// <summary>Placeholder written instead of a secret in a dry run.</summary>
        public const string Redacted = "REDACTED";

        private const string ScriptResource = "LinuxDeploy.Engine.Providers.Arch.install.sh";
        private const string HardwareResource = "LinuxDeploy.Engine.Providers.Arch.linuxdeploy-hardware.sh";
        private const string GuideResources = "LinuxDeploy.Engine.Providers.Arch.guide/";
        private const string LoginResources = "LinuxDeploy.Engine.Providers.Arch.login/";
        private const string HomeResources = "LinuxDeploy.Engine.Providers.Arch.";
        private const string BootLoader = "EFI/BOOT/BOOTx64.EFI";

        // Where the live image mounts the partition it started from.
        // The script and its settings are read from that partition while the
        // installer runs, so the image must not be copied to memory and the
        // partition let go.
        private const string ScriptParameter = "copytoram=n script=/run/archiso/bootmnt/" + ScriptPath;

        private static readonly Regex LoaderEntry = new Regex(@"^loader/entries/[^/]+\.conf$", RegexOptions.IgnoreCase);
        private static readonly Regex UserPattern = new Regex("^[a-z][a-z0-9_-]{0,31}$");
        private static readonly Regex HostPattern = new Regex("^[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?$");
        private static readonly Regex HashPattern = new Regex(@"^\$6\$[./0-9A-Za-z]{1,16}\$[./0-9A-Za-z]{86}$");
        private static readonly Regex TimeZonePattern = new Regex("^[A-Za-z0-9_+-]+(/[A-Za-z0-9_+-]+){0,2}$");

        private static readonly HashSet<string> Locales = new HashSet<string> { "en_US", "ko_KR", "ja_JP" };
        private static readonly HashSet<string> Desktops = new HashSet<string> { "plasma", "gnome", "hyprland", "none" };
        private static readonly HashSet<string> FileSystems = new HashSet<string> { "ext4", "btrfs" };

        // Wizard keyboard id to console keymap and X11 layout.
        private static readonly Dictionary<string, string[]> Keyboards = new Dictionary<string, string[]>
        {
            ["us"] = new[] { "us", "us" },
            ["kr"] = new[] { "us", "kr" },
            ["jp"] = new[] { "jp106", "jp" },
        };

        private readonly Func<string, string> _fetch;

        public ArchProvider()
            : this(FetchText)
        {
        }

        /// <param name="fetch">Returns the text behind an address; replaced in tests.</param>
        public ArchProvider(Func<string, string> fetch)
        {
            _fetch = fetch;
        }

        public string Id => "arch";

        public string Name => "Arch Linux";

        public ImageInfo FindImage(string mirror, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            ArchRelease release = ArchReleases.ParseLatest(_fetch(ArchReleases.ListUrl));
            return new ImageInfo
            {
                Version = release.Version,
                FileName = release.IsoPath.Substring(release.IsoPath.LastIndexOf('/') + 1),
                Sha256 = release.Sha256,
                Urls = ArchReleases.Urls(release, mirror),
            };
        }

        public StagingContent BuildStaging(StagingRequest request)
        {
            IList<string> entries = request.ImagePaths.Where(path => LoaderEntry.IsMatch(path)).ToList();
            bool hasLoader = request.ImagePaths.Any(
                path => string.Equals(path, BootLoader, StringComparison.OrdinalIgnoreCase));
            if (!hasLoader || entries.Count == 0)
            {
                // A release that starts differently needs a new version of this provider.
                throw new InstallException(L.T("Install_Error_ImageLayout"));
            }

            var content = new StagingContent { BootLoaderPath = "\\" + BootLoader.Replace('/', '\\') };

            int patched = 0;
            foreach (string entry in entries)
            {
                string text = Latin(request.ReadImageFile(entry));
                string changed = AddScriptParameter(text);
                if (!ReferenceEquals(changed, text))
                {
                    patched++;
                    content.Files[entry] = Latin(changed);
                }
            }

            if (patched == 0)
            {
                throw new InstallException(L.T("Install_Error_ImageLayout"));
            }

            string loaderConfig = request.ImagePaths.FirstOrDefault(
                path => string.Equals(path, "loader/loader.conf", StringComparison.OrdinalIgnoreCase));
            if (loaderConfig != null)
            {
                content.Files[loaderConfig] = Latin(SkipMenu(Latin(request.ReadImageFile(loaderConfig))));
            }

            content.Files[ScriptPath] = new UTF8Encoding(false).GetBytes(LoadScript());
            content.Files[ConfigPath] = new UTF8Encoding(false).GetBytes(BuildConfig(request));
            content.Files[HardwarePath] = new UTF8Encoding(false).GetBytes(LoadHardwareCheck());
            if (request.Plan.Desktop != "none")
            {
                foreach (KeyValuePair<string, string> file in LoadGuideFiles())
                {
                    content.Files[GuidePath + file.Key] = new UTF8Encoding(false).GetBytes(file.Value);
                }
            }

            if (request.Plan.Desktop == "hyprland")
            {
                foreach (KeyValuePair<string, string> file in LoadLoginFiles())
                {
                    content.Files[LoginPath + file.Key] = new UTF8Encoding(false).GetBytes(file.Value);
                }
            }

            foreach (KeyValuePair<string, string> file in LoadHomeFiles(request.Plan.Desktop))
            {
                content.Files[HomePath + file.Key] = new UTF8Encoding(false).GetBytes(file.Value);
            }

            foreach (KeyValuePair<string, byte[]> file in BootMenuFiles.Build(Name))
            {
                content.Files[file.Key] = file.Value;
            }

            return content;
        }

        /// <summary>Adds the parameter that starts the unattended installer to every boot entry.</summary>
        public static string AddScriptParameter(string entry)
        {
            string[] lines = entry.Replace("\r\n", "\n").Split('\n');
            bool changed = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (Regex.IsMatch(lines[i], @"^options\s") && !lines[i].Contains("script="))
                {
                    lines[i] = lines[i].TrimEnd() + " " + ScriptParameter;
                    changed = true;
                }
            }

            return changed ? string.Join("\n", lines) : entry;
        }

        // Starts the default entry at once instead of showing the menu.
        private static string SkipMenu(string config)
        {
            // The image's menu beeps for screen reader users; nobody is
            // choosing anything here, so the beep goes as well.
            string[] lines = config.Replace("\r\n", "\n").Split('\n')
                .Where(line => !Regex.IsMatch(line, @"^beep\s"))
                .ToArray();
            bool found = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (Regex.IsMatch(lines[i], @"^timeout\s"))
                {
                    lines[i] = "timeout 0";
                    found = true;
                }
            }

            return found ? string.Join("\n", lines) : "timeout 0\n" + string.Join("\n", lines);
        }

        /// <summary>
        /// Settings for the installer as shell assignments. Every value is
        /// either checked against a strict pattern or quoted, because the
        /// file is read by a shell running as root.
        /// </summary>
        public static string BuildConfig(StagingRequest request)
        {
            InstallPlan plan = request.Plan;
            string hash = request.Redact ? Redacted : Require(plan.PasswordHash, HashPattern, "password hash");

            if (!Keyboards.TryGetValue(plan.Keyboard ?? string.Empty, out string[] keyboard))
            {
                throw new InvalidOperationException("Unknown keyboard: " + plan.Keyboard);
            }

            var text = new StringBuilder();
            void Add(string name, string value) => text.Append(name).Append('=').Append(Quote(value)).Append('\n');

            text.Append("# Written by LinuxDeploy. Read by install.sh.\n");
            Add("LD_USER", Require(plan.UserName, UserPattern, "user name"));
            Add("LD_HASH", hash);
            Add("LD_HOST", Require(plan.ComputerName, HostPattern, "computer name"));
            Add("LD_LOCALE", Require(plan.Locale, Locales, "language"));
            Add("LD_TIMEZONE", Require(plan.TimeZone, TimeZonePattern, "time zone"));
            Add("LD_KEYMAP", keyboard[0]);
            Add("LD_XKB", keyboard[1]);
            Add("LD_DESKTOP", Require(plan.Desktop, Desktops, "desktop"));
            Add("LD_FS", Require(plan.FileSystem, FileSystems, "file system"));

            Add("LD_BOOT_PARTUUID", PartUuid(request.LinuxBoot));
            Add("LD_BOOT_BYTES", request.LinuxBoot.Size.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Add("LD_ROOT_PARTUUID", PartUuid(request.LinuxRoot));
            Add("LD_ROOT_BYTES", request.LinuxRoot.Size.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Add("LD_STAGING_PARTUUID", PartUuid(request.Staging));
            Add("LD_WINDOWS_ESP_PARTUUID", request.WindowsEfi == null ? string.Empty : PartUuid(request.WindowsEfi));

            // Checked again here: the list may come from a file of the user's.
            Add("LD_PROGRAMS", string.Join(" ",
                plan.ProgramPackages.Select(package => Require(package, ProgramCatalog.PackagePattern, "package name"))));
            var installers = new HashSet<string>(ProgramCatalog.KnownInstallers());
            Add("LD_INSTALLERS", string.Join(" ",
                plan.ProgramInstallers.Select(installer => Require(installer, installers, "install script"))));
            if (plan.BrowserCommand != null)
            {
                Add("LD_BROWSER", Require(plan.BrowserCommand, ProgramCatalog.CommandPattern, "browser"));
            }

            if (plan.BrowserFile != null)
            {
                Add("LD_BROWSER_FILE", Require(plan.BrowserFile, ProgramCatalog.DesktopFilePattern, "browser entry"));
            }

            if (request.Wifi != null && !request.Wifi.Unsupported)
            {
                Add("LD_WIFI_SSID", request.Wifi.Name);
                if (!string.IsNullOrEmpty(request.Wifi.Key))
                {
                    Add("LD_WIFI_KEY", request.Redact ? Redacted : request.Wifi.Key);
                    Add("LD_WIFI_KEY_MGMT", request.Wifi.UsesSae ? "sae" : "wpa-psk");
                }
            }

            Add("LD_HARDWARE_PACKAGES", string.Join(" ",
                plan.HardwarePackages.Select(name => Require(name, ProgramCatalog.PackagePattern, "driver package"))));

            DeviceProfile profile = plan.DeviceProfile == null ? null : DeviceProfile.FindById(plan.DeviceProfile);
            if (profile != null)
            {
                Add("LD_PROFILE_ID", profile.Id);
                Add("LD_PROFILE_REPOS", string.Join(" ",
                    profile.Repositories.Select(repository => repository.Name + "|" + repository.Server + "|" + repository.Key)));
                Add("LD_PROFILE_PACKAGES", string.Join(" ", profile.Packages));
                Add("LD_PROFILE_SERVICES", string.Join(" ", profile.Services));
                Add("LD_PROFILE_KERNEL_PARAMS", string.Join(" ", profile.KernelParameters));
            }

            return text.ToString();
        }

        /// <summary>The installer script, with Unix line endings whatever the checkout used.</summary>
        public static string LoadScript() => ReadScript(ScriptResource);

        /// <summary>The command that tells in Linux which parts have a driver.</summary>
        public static string LoadHardwareCheck() => ReadScript(HardwareResource);

        private static string ReadScript(string resource)
        {
            Assembly assembly = typeof(ArchProvider).Assembly;
            using (var reader = new StreamReader(assembly.GetManifestResourceStream(resource), Encoding.UTF8))
            {
                return reader.ReadToEnd().Replace("\r\n", "\n");
            }
        }

        /// <summary>
        /// The settings a desktop is installed with, by path below the
        /// user's settings folder. Empty for desktops that set themselves up.
        /// </summary>
        public static IDictionary<string, string> LoadHomeFiles(string desktop)
        {
            return string.IsNullOrEmpty(desktop) ? new SortedDictionary<string, string>() : ReadFiles(HomeResources + desktop + "/");
        }

        /// <summary>The guide that opens at the first login, by file name.</summary>
        public static IDictionary<string, string> LoadGuideFiles() => ReadFiles(GuideResources);

        /// <summary>The login screen for Hyprland, by file name.</summary>
        public static IDictionary<string, string> LoadLoginFiles() => ReadFiles(LoginResources);

        private static IDictionary<string, string> ReadFiles(string prefix)
        {
            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in typeof(ArchProvider).Assembly.GetManifestResourceNames()
                .Where(name => name.StartsWith(prefix, StringComparison.Ordinal)))
            {
                files[name.Substring(prefix.Length)] = ReadScript(name);
            }

            return files;
        }

        /// <summary>Single-quotes a value for a POSIX shell.</summary>
        public static string Quote(string value)
        {
            foreach (char c in value)
            {
                if (c < 0x20 || c == 0x7F)
                {
                    throw new InvalidOperationException("A setting contains a control character.");
                }
            }

            return "'" + value.Replace("'", "'\\''") + "'";
        }

        // Linux lists partition identifiers in lowercase.
        private static string PartUuid(PartitionInfo partition)
        {
            return partition.Id.ToString("D").ToLowerInvariant();
        }

        private static string Require(string value, Regex pattern, string what)
        {
            if (value == null || !pattern.IsMatch(value))
            {
                throw new InvalidOperationException("Invalid " + what + ".");
            }

            return value;
        }

        private static string Require(string value, HashSet<string> allowed, string what)
        {
            if (value == null || !allowed.Contains(value))
            {
                throw new InvalidOperationException("Invalid " + what + ": " + value);
            }

            return value;
        }

        private static string Latin(byte[] bytes) => Encoding.GetEncoding(28591).GetString(bytes);

        private static byte[] Latin(string text) => Encoding.GetEncoding(28591).GetBytes(text);

        private static string FetchText(string url)
        {
            using (var client = new WebClient { Encoding = Encoding.UTF8 })
            {
                client.Headers[HttpRequestHeader.UserAgent] = "LinuxDeploy";
                return client.DownloadString(url);
            }
        }
    }
}
