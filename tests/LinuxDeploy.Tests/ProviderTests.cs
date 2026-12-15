using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using LinuxDeploy.App.Install;
using LinuxDeploy.App.Payload;
using LinuxDeploy.App.Platform;
using LinuxDeploy.App.Profiles;
using LinuxDeploy.App.Providers;
using LinuxDeploy.App.Providers.Arch;
using LinuxDeploy.App.Security;

namespace LinuxDeploy.Tests
{
    /// <summary>Writes a small ISO 9660 image with a Joliet directory.</summary>
    internal static class IsoBuilder
    {
        private const int Sector = 2048;

        private sealed class Node
        {
            public string Name;
            public byte[] Content;
            public SortedDictionary<string, Node> Children = new SortedDictionary<string, Node>(StringComparer.Ordinal);
            public int Block;
            public bool IsFolder => Content == null;
        }

        public static void Write(string path, string label, IDictionary<string, byte[]> files)
        {
            var root = new Node { Name = string.Empty };
            foreach (KeyValuePair<string, byte[]> file in files)
            {
                Node node = root;
                string[] parts = file.Key.Split('/');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (!node.Children.TryGetValue(parts[i], out Node child))
                    {
                        child = new Node { Name = parts[i], Content = i == parts.Length - 1 ? file.Value : null };
                        node.Children.Add(parts[i], child);
                    }

                    node = child;
                }
            }

            // Descriptors take sectors 16 to 18; folders and files follow.
            int next = 20;
            var all = new List<Node>();
            void Allocate(Node node)
            {
                all.Add(node);
                node.Block = next;
                next += node.IsFolder ? 1 : Math.Max(1, (node.Content.Length + Sector - 1) / Sector);
                foreach (Node child in node.Children.Values)
                {
                    Allocate(child);
                }
            }

            Allocate(root);
            var image = new byte[next * Sector];

            byte[] rootRecord = Record(new byte[] { 0 }, root.Block, Sector, true);
            WriteDescriptor(image, 16, 1, label, rootRecord, false);
            WriteDescriptor(image, 17, 2, label, rootRecord, true);
            image[18 * Sector] = 255;
            Encoding.ASCII.GetBytes("CD001").CopyTo(image, 18 * Sector + 1);

            foreach (Node node in all)
            {
                if (!node.IsFolder)
                {
                    node.Content.CopyTo(image, node.Block * Sector);
                    continue;
                }

                int position = node.Block * Sector;
                void Append(byte[] record)
                {
                    record.CopyTo(image, position);
                    position += record.Length;
                }

                Append(Record(new byte[] { 0 }, node.Block, Sector, true));
                Append(Record(new byte[] { 1 }, node.Block, Sector, true));
                foreach (Node child in node.Children.Values)
                {
                    byte[] name = Encoding.BigEndianUnicode.GetBytes(child.IsFolder ? child.Name : child.Name + ";1");
                    Append(Record(name, child.Block, child.IsFolder ? Sector : child.Content.Length, child.IsFolder));
                }
            }

            File.WriteAllBytes(path, image);
        }

        private static void WriteDescriptor(byte[] image, int sector, byte type, string label, byte[] rootRecord, bool joliet)
        {
            int start = sector * Sector;
            image[start] = type;
            Encoding.ASCII.GetBytes("CD001").CopyTo(image, start + 1);
            image[start + 6] = 1;
            Encoding.ASCII.GetBytes(label.PadRight(32)).CopyTo(image, start + 40);
            if (joliet)
            {
                image[start + 88] = 0x25;
                image[start + 89] = 0x2F;
                image[start + 90] = 0x45;
            }

            BitConverter.GetBytes((ushort)Sector).CopyTo(image, start + 128);
            rootRecord.CopyTo(image, start + 156);
        }

        private static byte[] Record(byte[] name, int block, int size, bool folder)
        {
            int length = 33 + name.Length;
            length += length % 2;
            var record = new byte[length];
            record[0] = (byte)length;
            BitConverter.GetBytes(block).CopyTo(record, 2);
            BitConverter.GetBytes(size).CopyTo(record, 10);
            record[25] = (byte)(folder ? 0x02 : 0x00);
            record[28] = 1;
            record[32] = (byte)name.Length;
            name.CopyTo(record, 33);
            return record;
        }
    }

    internal static class Samples
    {
        public const string LoaderEntry =
            "title    Arch Linux install medium (x86_64, UEFI)\n" +
            "sort-key 01\n" +
            "linux    /arch/boot/x86_64/vmlinuz-linux\n" +
            "initrd   /arch/boot/x86_64/initramfs-linux.img\n" +
            "options  archisobasedir=arch archisosearchuuid=2026-12-01-12-00-00-00\n";

        public static IDictionary<string, byte[]> ImageFiles()
        {
            return new Dictionary<string, byte[]>
            {
                ["EFI/BOOT/BOOTx64.EFI"] = new byte[5000],
                ["loader/loader.conf"] = Encoding.ASCII.GetBytes("timeout 15\ndefault 01-archiso-x86_64-linux.conf\nbeep on\n"),
                ["loader/entries/01-archiso-x86_64-linux.conf"] = Encoding.ASCII.GetBytes(LoaderEntry),
                ["arch/x86_64/airootfs.sfs"] = Enumerable.Range(0, 7000).Select(i => (byte)(i % 251)).ToArray(),
                ["boot/2026-12-01-12-00-00-00.uuid"] = new byte[0],
            };
        }

        public static StagingRequest Request()
        {
            return new StagingRequest
            {
                Plan = new InstallPlan
                {
                    UserName = "hsp", PasswordHash = Sha512Crypt.Hash("not a real password"), ComputerName = "tablet",
                    Locale = "ko_KR", TimeZone = "Asia/Seoul", Keyboard = "kr", Desktop = "plasma", FileSystem = "ext4",
                    DeviceProfile = "asus-rog-flow-z13-2025", LinuxBytes = 200 * SampleDisk.Gibibyte,
                },
                LinuxBoot = Partition(4, PartitionTypes.EfiSystem, SampleDisk.Gibibyte),
                LinuxRoot = Partition(5, PartitionTypes.LinuxFileSystem, 198 * SampleDisk.Gibibyte),
                Staging = Partition(6, PartitionTypes.BasicData, 2 * SampleDisk.Gibibyte),
                WindowsEfi = Partition(1, PartitionTypes.EfiSystem, 100 * SampleDisk.Mebibyte),
            };
        }

        private static PartitionInfo Partition(int number, Guid type, long size)
        {
            return new PartitionInfo { Number = number, Type = type, Size = size, Id = Guid.NewGuid() };
        }

        /// <summary>Path of a bash to check shell syntax with, or null.</summary>
        public static string FindBash()
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return new[] { @"Git\bin\bash.exe", @"Git\usr\bin\bash.exe" }
                .Select(relative => Path.Combine(programs, relative))
                .FirstOrDefault(File.Exists);
        }

        public static string RunBash(string bash, string arguments, out int exitCode)
        {
            var start = new ProcessStartInfo(bash, arguments)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            };
            using (Process process = Process.Start(start))
            {
                string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit();
                exitCode = process.ExitCode;
                return output;
            }
        }
    }

    public static class PasswordHashTests
    {
        // Reference values produced by `openssl passwd -6`.
        public static void MatchesTheReferenceImplementation()
        {
            Check.Equal(
                "$6$saltstring$svn8UoSVapNtMuq1ukKS4tPQd8iKwSMHWjl/O817G3uBnIFNjnQJuesI68u4OTLiBFdcbYEdFCoEOfaS35inz1",
                Sha512Crypt.Hash("Hello world!", "saltstring"), "short password");
            Check.Equal(
                "$6$abcdefghijklmnop$ZW3yixa3ExXjp32Kntt.IV2krvDXw.nWdGkqpCo65dluAx.25kaQM.iYywVP3SFVNEaptdOkL99N6Nf98Bmnr/",
                Sha512Crypt.Hash(new string('a', 100), "abcdefghijklmnop"), "password longer than one block");
        }

        public static void EveryHashGetsItsOwnSalt()
        {
            string first = Sha512Crypt.Hash("same");
            string second = Sha512Crypt.Hash("same");

            Check.True(first != second, "two hashes of one password are equal");
            Check.Equal(first, Sha512Crypt.Hash("same", first.Split('$')[2]), "hash with the same salt");
        }
    }

    public static class ReleaseTests
    {
        public static void PicksTheLatestRelease()
        {
            string json = File.ReadAllText(Path.Combine(Check.Samples, "releases.json"));

            ArchRelease release = ArchReleases.ParseLatest(json);

            Check.Equal("2026.12.01", release.Version, "version");
            Check.Equal("/iso/2026.12.01/archlinux-2026.12.01-x86_64.iso", release.IsoPath, "path");
            Check.Equal("f8afaefe7db7f33017f6b510526f565867b4482977c68e8b2d3b6471f274f468", release.Sha256, "checksum");
        }

        public static void SkipsEntriesThatLookWrong()
        {
            const string json = "{\"latest_version\":\"2026.12.01\",\"releases\":["
                + "{\"version\":\"2026.12.01\",\"available\":true,\"iso_url\":\"/iso/../evil.iso\",\"sha256_sum\":\"" + "aa" + "\"},"
                + "{\"version\":\"2026.11.01\",\"available\":false,\"iso_url\":\"/iso/2026.11.01/archlinux-2026.11.01-x86_64.iso\",\"sha256_sum\":\"01bcdcf01af2f7d58f2794899c834770d25c9bfc945bd092b32bb66672a4a216\"},"
                + "{\"version\":\"2026.10.01\",\"available\":true,\"iso_url\":\"/iso/2026.10.01/archlinux-2026.10.01-x86_64.iso\",\"sha256_sum\":\"684ded26c63240ff4a41e8c25ee84ea6da233f557364821f13d12c2b0a9059a5\"}]}";

            Check.Equal("2026.10.01", ArchReleases.ParseLatest(json).Version, "version");
            Check.Throws<InvalidDataException>(() => ArchReleases.ParseLatest("{\"releases\":[]}"), "empty list");
            Check.Throws<InvalidDataException>(() => ArchReleases.ParseLatest("[]"), "wrong shape");
        }

        public static void RegionalMirrorsComeFirstAndWorldwideLast()
        {
            var release = new ArchRelease { IsoPath = "/iso/2026.12.01/archlinux-2026.12.01-x86_64.iso" };

            IList<string> automatic = ArchReleases.Urls(release, "auto");
            IList<string> japan = ArchReleases.Urls(release, "jp");

            Check.True(automatic[0].StartsWith("https://geo.mirror.pkgbuild.com/iso/", StringComparison.Ordinal), "automatic");
            Check.True(japan[0].Contains(".jp/"), "regional first");
            Check.Equal(automatic.Last(), japan.Last(), "same fallback");
            Check.True(japan.All(url => url.StartsWith("https://", StringComparison.Ordinal)), "https only");
        }

        public static void ProviderBuildsTheImageInfo()
        {
            string json = File.ReadAllText(Path.Combine(Check.Samples, "releases.json"));

            ImageInfo image = new ArchProvider(url => json).FindImage("auto", CancellationToken.None);

            Check.Equal("archlinux-2026.12.01-x86_64.iso", image.FileName, "file name");
            Check.Equal(3, image.Urls.Count, "mirrors");
        }
    }

    public static class ProfileTests
    {
        public static void ShippedProfileLoadsAndMatches()
        {
            DeviceProfile profile = DeviceProfile.FindByProduct("ROG Flow Z13 GZ302EA_GZ302EA");

            Check.True(profile != null, "no profile for the GZ302");
            Check.Equal("asus-rog-flow-z13-2025", profile.Id, "id");
            Check.True(profile.Packages.Contains("asusctl"), "packages");
            Check.Equal(null, DeviceProfile.FindByProduct("ThinkPad X1"), "other computer");
            Check.Equal(null, DeviceProfile.FindByProduct(null), "unknown computer");
        }

        public static void ValuesThatCouldBreakTheScriptAreRejected()
        {
            const string head = "{\"id\":\"x\",\"name\":\"X\",\"products\":[\"X\"],";

            DeviceProfile.Parse(head + "\"packages\":[\"good-package\"]}");
            Check.Throws<InvalidDataException>(
                () => DeviceProfile.Parse(head + "\"packages\":[\"bad; rm -rf /\"]}"), "package");
            Check.Throws<InvalidDataException>(
                () => DeviceProfile.Parse(head + "\"services\":[\"$(reboot).service\"]}"), "service");
            Check.Throws<InvalidDataException>(
                () => DeviceProfile.Parse(head + "\"kernelParameters\":[\"quiet\\\" x\"]}"), "kernel parameter");
            Check.Throws<InvalidDataException>(
                () => DeviceProfile.Parse(head + "\"repositories\":[{\"name\":\"r\",\"server\":\"http://plain.example\",\"key\":\"8F654886F17D497FEFE3DB448B15A6B0E9A3FA35\"}]}"),
                "repository without https");
        }
    }

    public static class ScriptTests
    {
        public static void ScriptHasUnixLineEndingsAndValidSyntax()
        {
            string script = ArchProvider.LoadScript();
            Check.True(script.StartsWith("#!/usr/bin/env bash\n", StringComparison.Ordinal), "first line");
            Check.True(!script.Contains("\r"), "carriage return in the script");

            string bash = Samples.FindBash();
            if (bash == null)
            {
                Console.WriteLine("      (no bash found; syntax not checked)");
                return;
            }

            using (TempFolder folder = Check.Folder())
            {
                File.WriteAllText(folder.File("install.sh"), script, new UTF8Encoding(false));
                string output = Samples.RunBash(bash, "-n \"" + folder.File("install.sh") + "\"", out int exitCode);
                Check.Equal(0, exitCode, "bash -n: " + output);
            }
        }

        public static void ConfigCarriesThePlan()
        {
            StagingRequest request = Samples.Request();

            string config = ArchProvider.BuildConfig(request);

            Check.True(config.Contains("LD_USER='hsp'\n"), "user");
            Check.True(config.Contains("LD_HASH='" + request.Plan.PasswordHash + "'\n"), "hash");
            Check.True(config.Contains("LD_LOCALE='ko_KR'\n"), "locale");
            Check.True(config.Contains("LD_KEYMAP='us'\n") && config.Contains("LD_XKB='kr'\n"), "keyboard");
            Check.True(config.Contains("LD_ROOT_BYTES='" + (198 * SampleDisk.Gibibyte) + "'\n"), "root size");
            Check.True(config.Contains("LD_ROOT_PARTUUID='" + request.LinuxRoot.Id.ToString("D").ToLowerInvariant() + "'\n"), "root id");
            Check.True(config.Contains("LD_PROFILE_PACKAGES='asusctl rog-control-center power-profiles-daemon'\n"), "profile packages");
            Check.True(config.Contains("LD_PROFILE_REPOS='g14|https://arch.asus-linux.org|8F654886F17D497FEFE3DB448B15A6B0E9A3FA35'\n"), "profile repository");
            Check.True(!config.Contains("LD_WIFI"), "Wi-Fi without consent");
            Check.True(!config.Contains("\r"), "carriage return");
        }

        public static void DryRunConfigHoldsNoSecrets()
        {
            StagingRequest request = Samples.Request();
            request.Redact = true;
            request.Wifi = new WifiNetwork { Name = "home", Key = "correct horse battery" };

            string config = ArchProvider.BuildConfig(request);

            Check.True(!config.Contains(request.Plan.PasswordHash), "hash");
            Check.True(!config.Contains("correct horse"), "Wi-Fi key");
            Check.True(config.Contains("LD_WIFI_SSID='home'\n"), "Wi-Fi name");
        }

        public static void UnexpectedValuesAreRejected()
        {
            StagingRequest request = Samples.Request();
            request.Plan.UserName = "root; reboot";
            Check.Throws<InvalidOperationException>(() => ArchProvider.BuildConfig(request), "user name");

            request = Samples.Request();
            request.Plan.PasswordHash = "plain text";
            Check.Throws<InvalidOperationException>(() => ArchProvider.BuildConfig(request), "password hash");

            request = Samples.Request();
            request.Plan.TimeZone = "../../etc/passwd";
            Check.Throws<InvalidOperationException>(() => ArchProvider.BuildConfig(request), "time zone");

            request = Samples.Request();
            request.Wifi = new WifiNetwork { Name = "two\nlines", Key = "k" };
            Check.Throws<InvalidOperationException>(() => ArchProvider.BuildConfig(request), "control character");
        }

        public static void QuotedValuesSurviveTheShell()
        {
            string bash = Samples.FindBash();
            if (bash == null)
            {
                Console.WriteLine("      (no bash found; quoting not checked in a shell)");
                return;
            }

            const string name = "Bob's \"café\" $HOME `id` \\ net";
            StagingRequest request = Samples.Request();
            request.Wifi = new WifiNetwork { Name = name, Key = "it's $(reboot)" };

            using (TempFolder folder = Check.Folder())
            {
                File.WriteAllText(folder.File("config.env"), ArchProvider.BuildConfig(request), new UTF8Encoding(false));
                File.WriteAllText(folder.File("print.sh"),
                    ". \"$1\"\nprintf '%s\\n%s\\n%s' \"$LD_WIFI_SSID\" \"$LD_WIFI_KEY\" \"$LD_HASH\" > \"$2\"\n");
                Samples.RunBash(bash, "\"" + folder.File("print.sh") + "\" \"" + folder.File("config.env") + "\" \""
                    + folder.File("out.txt") + "\"", out int exitCode);

                Check.Equal(0, exitCode, "exit code");
                Check.Equal(name + "\nit's $(reboot)\n" + request.Plan.PasswordHash,
                    File.ReadAllText(folder.File("out.txt"), Encoding.UTF8), "values read back by bash");
            }
        }

        public static void BootEntryGetsTheScriptParameterOnce()
        {
            string changed = ArchProvider.AddScriptParameter(Samples.LoaderEntry);

            Check.True(changed.Contains(
                "options  archisobasedir=arch archisosearchuuid=2026-12-01-12-00-00-00 copytoram=n script=/run/archiso/bootmnt/linuxdeploy/install.sh\n"),
                "parameter added");
            Check.True(ReferenceEquals(changed, ArchProvider.AddScriptParameter(changed)), "added twice");
        }
    }

    public static class ImageTests
    {
        public static void ReadsFilesThroughTheJolietDirectory()
        {
            using (TempFolder folder = Check.Folder())
            {
                IDictionary<string, byte[]> files = Samples.ImageFiles();
                IsoBuilder.Write(folder.File("test.iso"), "ARCH_202612", files);

                using (var reader = new IsoReader(folder.File("test.iso")))
                {
                    Check.Equal("ARCH_202612", reader.VolumeLabel, "label");
                    Check.Equal(string.Join(",", files.Keys.OrderBy(key => key, StringComparer.Ordinal)),
                        string.Join(",", reader.Files.Select(file => file.Path).OrderBy(key => key, StringComparer.Ordinal)), "paths");

                    IsoFile big = reader.Find("arch/x86_64/airootfs.sfs");
                    Check.Equal(7000L, big.Size, "size");
                    Check.True(reader.ReadAll(big).SequenceEqual(files["arch/x86_64/airootfs.sfs"]), "content");
                    Check.Equal(0, reader.ReadAll(reader.Find("boot/2026-12-01-12-00-00-00.uuid")).Length, "empty file");
                }
            }
        }

        public static void RejectsFilesThatAreNotImages()
        {
            using (TempFolder folder = Check.Folder())
            {
                File.WriteAllBytes(folder.File("short.iso"), new byte[100]);
                File.WriteAllBytes(folder.File("zero.iso"), new byte[40 * 2048]);

                Check.Throws<InvalidDataException>(() => new IsoReader(folder.File("short.iso")).Dispose(), "short file");
                Check.Throws<InvalidDataException>(() => new IsoReader(folder.File("zero.iso")).Dispose(), "no descriptors");
            }
        }

        public static void StagingAddsTheInstallerAndPatchesTheLoader()
        {
            using (TempFolder folder = Check.Folder())
            {
                IsoBuilder.Write(folder.File("test.iso"), "ARCH_202612", Samples.ImageFiles());
                using (var reader = new IsoReader(folder.File("test.iso")))
                {
                    StagingRequest request = Samples.Request();
                    request.ImagePaths = reader.Files.Select(file => file.Path).ToList();
                    request.ReadImageFile = path => reader.ReadAll(reader.Find(path));

                    StagingContent content = new ArchProvider(url => null).BuildStaging(request);

                    Check.Equal(@"\EFI\BOOT\BOOTx64.EFI", content.BootLoaderPath, "loader path");
                    Check.True(content.Files.ContainsKey("linuxdeploy/install.sh"), "script");
                    Check.True(content.Files.ContainsKey("linuxdeploy/config.env"), "config");
                    Check.True(!content.Files.Keys.Any(key => key.StartsWith("linuxdeploy/home/", StringComparison.Ordinal)),
                        "settings files for a desktop that needs none");

                    byte[] program = content.Files["linuxdeploy/boot/menu.efi"];
                    Check.True(program[0] == 'M' && program[1] == 'Z', "boot menu program");
                    CheckPictures(content.Files["linuxdeploy/boot/menu.bin"]);

                    Check.True(!content.Files.Keys.Any(key => key.Contains("claude")), "Claude Code without being asked");
                    request.Plan.SetUpWithClaude = true;
                    request.Plan.Desktop = "hyprland";
                    StagingContent hyprland = new ArchProvider(url => null).BuildStaging(request);
                    Check.Equal("fuzzel/fuzzel.ini,hypr/hypridle.conf,hypr/hyprland.lua,hypr/hyprlock.conf,kitty/kitty.conf,waybar/config.jsonc,waybar/style.css",
                        string.Join(",", hyprland.Files.Keys
                            .Where(key => key.StartsWith("linuxdeploy/home/", StringComparison.Ordinal))
                            .Select(key => key.Substring("linuxdeploy/home/".Length))
                            .OrderBy(key => key, StringComparer.Ordinal)), "Hyprland settings files");
                    Check.True(Encoding.UTF8.GetString(hyprland.Files["linuxdeploy/claude/linuxdeploy-claude"]).StartsWith("#!/usr/bin/env bash\n", StringComparison.Ordinal), "Claude Code starter");
                    string prompt = Encoding.UTF8.GetString(hyprland.Files["linuxdeploy/claude/first-prompt.md"]);
                    Check.True(prompt.Contains("desktop hyprland, device ASUS ROG Flow Z13") && prompt.Contains("Speak Korean.") && !prompt.Contains("{"), "first prompt: " + prompt);
                    Check.True(!Encoding.UTF8.GetString(hyprland.Files["linuxdeploy/home/hypr/hyprland.lua"]).Contains("\r"),
                        "line endings");
                    Check.True(Encoding.ASCII.GetString(content.Files["loader/entries/01-archiso-x86_64-linux.conf"])
                        .Contains(" script=/run/archiso/bootmnt/linuxdeploy/install.sh"), "boot entry");
                    Check.True(Encoding.ASCII.GetString(content.Files["loader/loader.conf"]).StartsWith("timeout 0\n", StringComparison.Ordinal),
                        "menu timeout");
                }
            }
        }

        public static void AnImageThatStartsDifferentlyIsRefused()
        {
            StagingRequest request = Samples.Request();
            request.ImagePaths = new List<string> { "EFI/BOOT/BOOTx64.EFI", "boot/grub/grub.cfg" };
            request.ReadImageFile = path => new byte[0];

            Check.Throws<InstallException>(() => new ArchProvider(url => null).BuildStaging(request), "no loader entries");
        }

        // Reads the file the way the boot menu does.
        private static void CheckPictures(byte[] file)
        {
            Check.Equal("LDMENU1\0", Encoding.ASCII.GetString(file, 0, 8), "first bytes");
            Check.Equal(4, BitConverter.ToInt32(file, 8), "stored size");
            int count = BitConverter.ToInt32(file, 12);
            Check.Equal(18, count, "number of pictures");
            int at = 16;
            for (int i = 0; i < count; i++)
            {
                int id = BitConverter.ToInt32(file, at);
                int size = BitConverter.ToInt32(file, at + 4) * BitConverter.ToInt32(file, at + 8) * BitConverter.ToInt32(file, at + 12);
                at += 20;
                Check.True(file.Skip(at).Take(size).Any(value => value != 0), "picture " + id + " is empty");
                at += size;
            }

            Check.Equal(file.Length, at, "length");
        }
    }
}
