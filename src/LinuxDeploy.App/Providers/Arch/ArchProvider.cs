using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using LinuxDeploy.App.BootMenu;
using LinuxDeploy.App.Install;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Platform;
using LinuxDeploy.App.Profiles;

namespace LinuxDeploy.App.Providers.Arch
{
    /// <summary>Arch Linux: image lookup and the unattended installer.</summary>
    public sealed class ArchProvider : IDistributionProvider
    {
        public const string ScriptPath = "linuxdeploy/install.sh";
        public const string ConfigPath = "linuxdeploy/config.env";

        /// <summary>Settings files for a new user's home folder, when the desktop needs any.</summary>
        public const string HomePath = "linuxdeploy/home/";

        /// <summary>Beta: what opens Claude Code at the first login. Only there when it was chosen.</summary>
        public const string ClaudePath = "linuxdeploy/claude/";

        /// <summary>Placeholder written instead of a secret in a dry run.</summary>
        public const string Redacted = "REDACTED";

        private const string Resources = "LinuxDeploy.App.Providers.Arch.";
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
            foreach (KeyValuePair<string, string> file in LoadHomeFiles(request.Plan.Desktop))
            {
                content.Files[HomePath + file.Key] = new UTF8Encoding(false).GetBytes(file.Value);
            }

            foreach (KeyValuePair<string, byte[]> file in BootMenuFiles.Build(Name))
            {
                content.Files[file.Key] = file.Value;
            }

            if (request.Plan.SetUpWithClaude)
            {
                var text = new UTF8Encoding(false);
                content.Files[ClaudePath + "linuxdeploy-claude"] = text.GetBytes(LoadText("claude/linuxdeploy-claude"));
                content.Files[ClaudePath + "first-prompt.md"] = text.GetBytes(FirstPrompt(request.Plan));
            }

            return content;
        }

        /// <summary>What Claude Code is told when it opens for the first time.</summary>
        public static string FirstPrompt(InstallPlan plan)
        {
            DeviceProfile profile = plan.DeviceProfile == null ? null : DeviceProfile.FindById(plan.DeviceProfile);
            string language = plan.Locale == "ko_KR" ? "Korean" : plan.Locale == "ja_JP" ? "Japanese" : "English";
            return LoadText("claude/first-prompt.md")
                .Replace("{desktop}", plan.Desktop)
                .Replace("{device}", profile == null ? "not known" : profile.Name)
                .Replace("{language}", language);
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

            if (request.Wifi != null && !request.Wifi.Unsupported)
            {
                Add("LD_WIFI_SSID", request.Wifi.Name);
                if (!string.IsNullOrEmpty(request.Wifi.Key))
                {
                    Add("LD_WIFI_KEY", request.Redact ? Redacted : request.Wifi.Key);
                    Add("LD_WIFI_KEY_MGMT", request.Wifi.UsesSae ? "sae" : "wpa-psk");
                }
            }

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
        public static string LoadScript() => LoadText("install.sh");

        /// <summary>A text file of this provider, with Unix line endings.</summary>
        public static string LoadText(string name)
        {
            Assembly assembly = typeof(ArchProvider).Assembly;
            using (var reader = new StreamReader(assembly.GetManifestResourceStream(Resources + name), Encoding.UTF8))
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
            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(desktop))
            {
                return files;
            }

            Assembly assembly = typeof(ArchProvider).Assembly;
            string prefix = Resources + desktop + "/";
            foreach (string name in assembly.GetManifestResourceNames())
            {
                if (!name.StartsWith(prefix, StringComparison.Ordinal))
                {
                    continue;
                }

                using (var reader = new StreamReader(assembly.GetManifestResourceStream(name), Encoding.UTF8))
                {
                    files[name.Substring(prefix.Length)] = reader.ReadToEnd().Replace("\r\n", "\n");
                }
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
