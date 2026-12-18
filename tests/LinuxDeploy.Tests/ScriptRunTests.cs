using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using LinuxDeploy.Engine.Platform;
using LinuxDeploy.Engine.Providers;
using LinuxDeploy.Engine.Providers.Arch;

namespace LinuxDeploy.Tests
{
    /// <summary>
    /// Runs the real install script in a sandbox folder. Every program that
    /// would touch the computer is replaced by a stand-in that writes down
    /// how it was called, and the fixed paths of the live system are pointed
    /// into the sandbox. This checks the script's order, its guards and the
    /// files it writes; it does not check that Arch Linux installs.
    /// </summary>
    internal sealed class ScriptSandbox : IDisposable
    {
        // One stand-in under many names. $SB is the sandbox folder.
        private const string Stub = @"#!/usr/bin/env bash
name=""$(basename ""$0"")""
printf '%s %s\n' ""$name"" ""$*"" >> ""$SB/calls.log""
case ""$name"" in
    blockdev) cat ""$SB/size/$(basename ""$2"")"" ;;
    lsblk)
        case ""$2"" in
            PARTTYPE) cat ""$SB/type/$(basename ""$3"")"" ;;
            PKNAME) echo sda ;;
        esac ;;
    findmnt) exit 1 ;;
    pacman) if [ ""$1"" = -Si ] && [ ""$2"" = gone ]; then exit 1; fi ;;
    blkid) echo 1A2B-3C4D ;;
    timedatectl) if [ ""$1"" = show ] && [ ! -e ""$SB/no-time"" ]; then echo yes; fi ;;
    curl) if [ -e ""$SB/offline"" ]; then exit 7; fi ;;
    mount)
        if [ ""$1"" = --mkdir ]; then mkdir -p ""${@: -1}""; fi
        # Writing is about to end: note what Windows would find now.
        if [ ""$2"" = remount,ro ]; then head -n 2 ""$SB/media/linuxdeploy/result.txt"" | tr '\n' ' ' >> ""$SB/progress.txt""; echo >> ""$SB/progress.txt""; fi ;;
    genfstab) echo '# file system table' ;;
    efibootmgr)
        if [ $# -eq 0 ]; then
            printf 'BootCurrent: 0003\nBootOrder: 0001,0000\nBoot0000* Windows Boot Manager\nBoot0001* Arch Linux\nBoot0003* LinuxDeploy installer\n'
        fi ;;
    pacstrap)
        t=""$2""
        mkdir -p ""$t/etc/systemd/system"" ""$t/etc/sudoers.d"" ""$t/etc/default"" ""$t/etc/grub.d"" ""$t/etc/systemd/system"" \
            ""$t/etc/NetworkManager/system-connections"" ""$t/usr/local/lib""
        printf 'GRUB_TIMEOUT=10\nGRUB_CMDLINE_LINUX_DEFAULT=""loglevel=3 quiet""\n' > ""$t/etc/default/grub""
        printf '#en_US.UTF-8 UTF-8\n#ko_KR.UTF-8 UTF-8\n' > ""$t/etc/locale.gen""
        : > ""$t/etc/grub.d/40_custom""
        printf '#!/bin/sh\n' > ""$t/etc/grub.d/31_efi_bootnext""
        : > ""$t/etc/pacman.conf""
        if [ -e ""$SB/pacstrap-fails"" ]; then exit 1; fi ;;
    arch-chroot)
        if [ ""$2"" = chpasswd ]; then cat > ""$SB/chpasswd.txt""; fi
        if [ ""$2"" = grub-mkconfig ] && [ ! -e ""$SB/no-kernel-line"" ]; then
            mkdir -p ""$1/boot/grub""
            printf 'menu {\n\tlinux\t/vmlinuz-linux root=UUID=5E6F rw  loglevel=3 quiet \n}\n' > ""$1/boot/grub/grub.cfg""
            : > ""$1/boot/amd-ucode.img""
            : > ""$1/boot/initramfs-linux.img""
        fi ;;
esac
exit 0
";

        private const string Driver = @"SB=""$(cd ""$(dirname ""$0"")"" && pwd)""
export SB
export PATH=""$SB/bin:$PATH""
sed -e ""s#/run/archiso/bootmnt#$SB/media#g"" \
    -e ""s#^TARGET=/mnt#TARGET=$SB/target#"" \
    -e ""s#^LOG=/tmp/linuxdeploy.log#LOG=$SB/log.txt#"" \
    -e ""s#/var/lib/iwd#$SB/iwd#g"" \
    -e ""s#/proc/cpuinfo#$SB/cpuinfo#g"" \
    -e ""s#/sys/class/block#$SB/sys#g"" \
    -e ""s#/dev/disk/by-partuuid#$SB/dev#g"" \
    -e 's#\[ -b #[ -e #g' \
    -e 's#seq 1 60#seq 1 2#' \
    -e 's#seq 1 30#seq 1 2#' \
    -e ""s#^\. /etc/linuxdeploy#. $SB/target/etc/linuxdeploy#"" \
    -e ""s#^rm -f /etc/linuxdeploy#rm -f $SB/target/etc/linuxdeploy#"" \
    -e ""s#^rm -f /etc/systemd#rm -f $SB/target/etc/systemd#"" \
    -e ""s#^rmdir /etc/linuxdeploy#rmdir $SB/target/etc/linuxdeploy#"" \
    -e ""s#^rm -rf /usr/local/lib#rm -rf $SB/target/usr/local/lib#"" \
    ""$SB/install.sh"" > ""$SB/install-test.sh""
bash ""$SB/install-test.sh"" > ""$SB/out.txt"" 2>&1
echo $? > ""$SB/exit.txt""
";

        // Runs the script the installer left for the first start of the new system.
        private const string FinishDriver = @"SB=""$(cd ""$(dirname ""$0"")"" && pwd)""
export SB
export PATH=""$SB/bin:$PATH""
: > ""$SB/calls.log""
bash ""$SB/target/usr/local/lib/linuxdeploy/finish.sh"" > ""$SB/out.txt"" 2>&1
echo $? > ""$SB/exit.txt""
";

        private static readonly string[] Programs =
        {
            "mount", "umount", "systemctl", "sleep", "sync", "curl", "timedatectl", "udevadm", "blockdev", "lsblk",
            "findmnt", "mkfs.fat", "mkfs.ext4", "mkfs.btrfs", "pacstrap", "genfstab", "arch-chroot", "blkid",
            "efibootmgr", "pacman", "modprobe", "ln", "chmod", "dmesg", "parted", "growpart", "resize2fs", "btrfs",
        };

        private readonly TempFolder _folder = Check.Folder();
        private readonly string _bash;

        public ScriptSandbox(string bash, StagingRequest request)
        {
            _bash = bash;
            Request = request;

            foreach (string name in new[] { "bin", "media/linuxdeploy", "target", "dev", "size", "type", "sys" })
            {
                Directory.CreateDirectory(Path.Combine(_folder.Path, name));
            }

            foreach (string program in Programs)
            {
                Write("bin/" + program, Stub);
            }

            Write("run.sh", Driver);
            Write("run-finish.sh", FinishDriver);
            Write("install.sh", ArchProvider.LoadScript());
            Write("media/linuxdeploy/config.env", ArchProvider.BuildConfig(request));
            Write("media/linuxdeploy/linuxdeploy-hardware", ArchProvider.LoadHardwareCheck());
            Write("cpuinfo", "vendor_id : AuthenticAMD\n");
            if (request.Plan.Desktop == "hyprland")
            {
                Directory.CreateDirectory(PathOf("media/linuxdeploy/login"));
                foreach (KeyValuePair<string, string> file in ArchProvider.LoadLoginFiles())
                {
                    Write("media/linuxdeploy/login/" + file.Key, file.Value);
                }
            }

            if (request.Plan.Desktop != "none")
            {
                Directory.CreateDirectory(PathOf("media/linuxdeploy/guide"));
                foreach (KeyValuePair<string, string> file in ArchProvider.LoadGuideFiles())
                {
                    Write("media/linuxdeploy/guide/" + file.Key, file.Value);
                }
            }

            foreach (KeyValuePair<string, string> file in ArchProvider.LoadHomeFiles(request.Plan.Desktop))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf("media/linuxdeploy/home/" + file.Key)));
                Write("media/linuxdeploy/home/" + file.Key, file.Value);
            }

            AddPartition(request.LinuxBoot);
            AddPartition(request.LinuxRoot);
            AddPartition(request.Staging);
            AddPartition(request.WindowsEfi);
        }

        public StagingRequest Request { get; }

        public IList<string> Calls { get; private set; } = new List<string>();

        public string Output { get; private set; } = string.Empty;

        public int ExitCode { get; private set; } = -1;

        public static string Name(PartitionInfo partition) => partition.Id.ToString("D").ToLowerInvariant();

        /// <summary>The path the script sees for a partition.</summary>
        public string Device(PartitionInfo partition) => "/dev/" + Name(partition);

        public void Write(string relative, string text)
        {
            File.WriteAllText(Path.Combine(_folder.Path, relative), text.Replace("\r\n", "\n"), new UTF8Encoding(false));
        }

        public string PathOf(string relative) => Path.Combine(_folder.Path, relative);

        public string Read(string relative)
        {
            string path = Path.Combine(_folder.Path, relative);
            if (!File.Exists(path))
            {
                return null;
            }

            // The script's log writer can still hold its files for a moment.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        public string[] Files(string relative)
        {
            string path = Path.Combine(_folder.Path, relative);
            return Directory.Exists(path) ? Directory.GetFiles(path).Select(Path.GetFileName).ToArray() : new string[0];
        }

        /// <summary>Tells the stand-in system where a partition lies, in 512-byte sectors.</summary>
        public void Place(PartitionInfo partition, long startSector, long sectors)
        {
            Write("sys/" + Name(partition) + "/start", startSector.ToString(CultureInfo.InvariantCulture) + "\n");
            Write("sys/" + Name(partition) + "/size", sectors.ToString(CultureInfo.InvariantCulture) + "\n");
        }

        public void Run() => Run("run.sh");

        public void RunFirstStart() => Run("run-finish.sh");

        private void Run(string driverName)
        {
            string output = Samples.RunBash(_bash, "\"" + _folder.File(driverName).Replace('\\', '/') + "\"", out int driver);
            Output = (Read("out.txt") ?? string.Empty) + output;
            Check.Equal(0, driver, "the test driver itself: " + Output);
            ExitCode = int.Parse(Read("exit.txt").Trim(), CultureInfo.InvariantCulture);

            // Device paths are shortened so the checks read like the real thing.
            string calls = Read("calls.log") ?? string.Empty;
            Calls = calls.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => System.Text.RegularExpressions.Regex.Replace(line, @"/\S+/dev/", "/dev/"))
                .ToList();
        }

        public int IndexOf(string start)
        {
            for (int i = 0; i < Calls.Count; i++)
            {
                if (Calls[i].StartsWith(start, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        public void Dispose() => _folder.Dispose();

        private void AddPartition(PartitionInfo partition)
        {
            string name = Name(partition);
            Write("dev/" + name, string.Empty);
            Write("size/" + name, partition.Size.ToString(CultureInfo.InvariantCulture) + "\n");
            Write("type/" + name, partition.Type.ToString("D").ToLowerInvariant() + "\n");
            Directory.CreateDirectory(Path.Combine(_folder.Path, "sys", name));
            Write("sys/" + name + "/partition", partition.Number.ToString(CultureInfo.InvariantCulture) + "\n");
        }
    }

    public static class ScriptRunTests
    {
        public static void InstallsOntoTheTwoPartitionsAndRegistersLast()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                string boot = box.Device(box.Request.LinuxBoot);
                string root = box.Device(box.Request.LinuxRoot);

                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);

                int formatBoot = box.IndexOf("mkfs.fat -F 32 -n LINUXBOOT " + boot);
                int formatRoot = box.IndexOf("mkfs.ext4 -F -q -L linux " + root);
                int install = box.IndexOf("pacstrap -K ");
                int loader = box.Calls.ToList().FindIndex(call => call.Contains(" grub-install "));
                int register = box.IndexOf("efibootmgr --create --disk /dev/sda --part 4 ");
                Check.True(formatBoot >= 0 && formatRoot > formatBoot && install > formatRoot && loader > install
                    && register > loader, "order of the steps:\n" + string.Join("\n", box.Calls));

                // Nothing but the two Linux partitions is ever formatted.
                Check.Equal(2, box.Calls.Count(call => call.StartsWith("mkfs", StringComparison.Ordinal)), "format calls");

                // After the firmware knows Linux, only tidying up is left.
                Check.True(!box.Calls.Skip(register + 1).Any(call =>
                        call.StartsWith("arch-chroot", StringComparison.Ordinal)
                        || call.StartsWith("pacstrap", StringComparison.Ordinal)
                        || call.StartsWith("mkfs", StringComparison.Ordinal)),
                    "work after the boot entry was registered");
                Check.Equal("systemctl reboot", box.Calls.Last(), "last call");

                Check.True(box.Read("media/linuxdeploy/result.txt").StartsWith("status=ok\nstep=finished\n", StringComparison.Ordinal),
                    "result file: " + box.Read("media/linuxdeploy/result.txt"));
                Check.True(box.Read("target/var/log/linuxdeploy-install.log").Contains("==> Register Linux with the firmware"),
                    "the log was not kept in the new system");
                int hide = box.Calls.ToList().FindIndex(call => call.StartsWith("chmod -x ", StringComparison.Ordinal)
                    && call.EndsWith("/etc/grub.d/31_efi_bootnext", StringComparison.Ordinal));
                int menu = box.Calls.ToList().FindIndex(call => call.Contains(" grub-mkconfig "));
                Check.True(hide >= 0 && hide < menu, "firmware entries were not kept out of the menu");
                Check.Equal("0.0 0 0.0\n0\nLOCAL\n", box.Read("target/etc/adjtime"), "hardware clock setting");
                Check.True(!box.Calls.Any(call => call.Contains("hwclock")), "the hardware clock was written");
                Check.Equal("tablet\n", box.Read("target/etc/hostname"), "host name");
                Check.Equal("LANG=ko_KR.UTF-8\n", box.Read("target/etc/locale.conf"), "locale");
                Check.Equal("KEYMAP=us\n", box.Read("target/etc/vconsole.conf"), "console keyboard");
                Check.Equal("en_US.UTF-8 UTF-8\nko_KR.UTF-8 UTF-8\n", box.Read("target/etc/locale.gen"), "locales to build");
                Check.Equal("hsp:" + box.Request.Plan.PasswordHash + "\n", box.Read("chpasswd.txt"), "password hash");
                Check.True(box.Read("target/etc/default/grub").Contains("GRUB_TIMEOUT=5\n"), "menu timeout");
                Check.True(box.Read("target/etc/default/grub").Contains("GRUB_CMDLINE_LINUX_DEFAULT=\"loglevel=3\"\n"), "messages at the start");
                Check.True(box.Read("target/etc/grub.d/40_custom").Contains("search --no-floppy --fs-uuid --set=root 1A2B-3C4D"),
                    "Windows menu entry");
                Check.True(box.Read("target/etc/linuxdeploy/finish.conf")
                    .Contains("STAGING_PARTUUID=" + ScriptSandbox.Name(box.Request.Staging) + "\n"), "first-start settings");
                Check.True(box.Read("target/etc/pacman.conf").Contains("[g14]\nServer = https://arch.asus-linux.org\n"),
                    "device profile repository");
                Check.True(box.Calls.Any(call => call.Contains("pacman -Sy --noconfirm --needed asusctl rog-control-center")),
                    "device profile packages");
                Check.True(box.Calls.Any(call => call.StartsWith("pacstrap", StringComparison.Ordinal)
                    && call.Contains(" amd-ucode") && call.Contains(" plasma-meta") && !call.Contains("btrfs-progs")),
                    "package list");
            }
        }

        public static void TheBootMenuStartsTheKernelAndGrubStaysBehindIt()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                Directory.CreateDirectory(box.PathOf("media/linuxdeploy/boot"));
                box.Write("media/linuxdeploy/boot/menu.efi", "program");
                box.Write("media/linuxdeploy/boot/menu.bin", "pictures");
                box.Run();
                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);

                const string Folder = "target/boot/EFI/LinuxDeploy/";
                Check.Equal("program", box.Read(Folder + "menu.efi"), "program");
                Check.Equal("pictures", box.Read(Folder + "menu.bin"), "pictures");
                Check.Equal("timeout=5\nwindows=" + ScriptSandbox.Name(box.Request.WindowsEfi)
                    + "\nlinux=\\vmlinuz-linux\noptions=root=UUID=5E6F rw  loglevel=3 quiet initrd=\\amd-ucode.img"
                    + " initrd=\\initramfs-linux.img\nfallback=\\EFI\\Arch\\grubx64.efi\n", box.Read(Folder + "menu.conf"), "settings");

                // What is registered last is what starts.
                List<string> entries = box.Calls.Where(call => call.StartsWith("efibootmgr --create", StringComparison.Ordinal)).ToList();
                Check.Equal(2, entries.Count, "firmware entries");
                Check.True(entries[0].EndsWith(@"\EFI\Arch\grubx64.efi", StringComparison.Ordinal), "first entry: " + entries[0]);
                Check.True(entries[1].EndsWith(@"\EFI\LinuxDeploy\menu.efi", StringComparison.Ordinal), "second entry: " + entries[1]);
            }
        }

        public static void WithoutAKernelLineTheComputerStartsWithGrub()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                Directory.CreateDirectory(box.PathOf("media/linuxdeploy/boot"));
                box.Write("media/linuxdeploy/boot/menu.efi", "program");
                box.Write("media/linuxdeploy/boot/menu.bin", "pictures");
                box.Write("no-kernel-line", string.Empty);
                box.Run();
                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);
                Check.Equal(1, box.Calls.Count(call => call.StartsWith("efibootmgr --create", StringComparison.Ordinal)), "firmware entries");
                Check.True(box.Output.Contains("the computer starts with GRUB"), "the log does not say so");
            }
        }

        public static void HyprlandComesWithItsSettingsInTheNewHomeFolder()
        {
            StagingRequest request = Samples.Request();
            request.Plan.Desktop = "hyprland";
            using (ScriptSandbox box = Open(request))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);

                string install = box.Calls.First(call => call.StartsWith("pacstrap", StringComparison.Ordinal));
                foreach (string package in new[] { "hyprland", "sddm", "waybar", "fuzzel", "kitty", "hyprlock", "fcitx5-hangul" })
                {
                    Check.True((install + " ").Contains(" " + package + " "), "package " + package + ": " + install);
                }

                Check.True(!install.Contains("plasma-meta") && !install.Contains("fcitx5-mozc"), "packages of another choice");

                // The files are in place before the account is made, which copies them.
                string settings = "target/etc/skel/.config/";
                Check.True(box.Read(settings + "hypr/hyprland.lua").Contains("require(\"linuxdeploy\")"),
                    "main settings");
                Check.True(box.Read(settings + "waybar/config.jsonc") != null && box.Read(settings + "hypr/hyprlock.conf") != null,
                    "bar and lock screen settings");
                string chosen = box.Read(settings + "hypr/linuxdeploy.lua");
                Check.True(chosen.Contains("kb_layout = \"kr\"") && chosen.Contains("hl.exec_cmd(\"fcitx5 -d\")"), "choices: " + chosen);
                                string profile = box.Read(settings + "fcitx5/profile");
                Check.True(profile.Contains("DefaultIM=hangul\n") && profile.Contains("Default Layout=kr\n")
                    && profile.Contains("Name=keyboard-kr\n"), "input method: " + profile);
                Check.True(box.Calls.Any(call => call.Contains(" systemctl enable sddm.service")), "login screen");
            }
        }

        public static void TheScreenTurnsWithTheDevice()
        {
            StagingRequest request = Samples.Request();
            request.Plan.Desktop = "hyprland";
            using (ScriptSandbox box = Open(request))
            {
                if (box == null)
                {
                    return;
                }

                // What both programs really print, shortened.
                const string Monitor = "{\n    \"id\": 0,\n    \"name\": \"NAME\",\n    \"description\": \"x\",\n    \"width\": 2560,\n    \"height\": 1600,\n" +
                    "    \"refreshRate\": 180.00200,\n    \"activeWorkspace\": {\n        \"id\": 1,\n        \"name\": \"1\"\n    },\n" +
                    "    \"specialWorkspace\": {\n        \"name\": \"\"\n    },\n    \"scale\": 1.60,\n    \"transform\": 0\n}";
                box.Write("monitors.json", "[" + Monitor.Replace("NAME", "HDMI-A-1").Replace("2560", "1920") + "," + Monitor.Replace("NAME", "eDP-1") + "]\n");
                box.Write("sensor.txt", "    Waiting for iio-sensor-proxy to appear\n+++ iio-sensor-proxy appeared\n=== Has accelerometer (orientation: normal)\n" +
                    "    Accelerometer orientation changed: left-up\n    Accelerometer orientation changed: undefined\n" +
                    "    Accelerometer orientation changed: bottom-up\n    Accelerometer orientation changed: right-up\n");
                box.Write("bin/monitor-sensor", "#!/usr/bin/env bash\ncat \"$SB/sensor.txt\"\n");
                box.Write("bin/hyprctl", "#!/usr/bin/env bash\nif [ \"$1\" = monitors ]; then cat \"$SB/monitors.json\"; else printf '%s;' \"$2\" >> \"$SB/turns.txt\"; fi\n");
                Directory.CreateDirectory(box.PathOf("target/usr/local/lib/linuxdeploy"));
                box.Write("target/usr/local/lib/linuxdeploy/finish.sh", ArchProvider.LoadHomeFiles("hyprland")["hypr/rotate.sh"]);
                box.RunFirstStart();

                string[] turns = box.Read("turns.txt").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                Check.Equal(4, turns.Length, "turns: " + string.Join("\n", turns));
                for (int i = 0; i < 4; i++)
                {
                    int side = i;
                    Check.True(turns[i].Contains("output = \"eDP-1\", mode = \"2560x1600@180.00200\", position = \"auto\", scale = 1.60, transform = " + side + " }"),
                        "screen " + i + ": " + turns[i]);
                    Check.True(turns[i].Contains("touchdevice = { transform = " + side + " }, tablet = { transform = " + side + " }"), "touch " + i);
                }
            }
        }

        public static void EveryDesktopComesWithBluetooth()
        {
            foreach (string desktop in new[] { "hyprland", "plasma", "gnome", "none" })
            {
                StagingRequest request = Samples.Request();
                request.Plan.Desktop = desktop;
                using (ScriptSandbox box = Open(request))
                {
                    if (box == null)
                    {
                        return;
                    }

                    box.Run();
                    Check.Equal(0, box.ExitCode, desktop + ": " + box.Output);
                    string packages = box.Calls.First(call => call.StartsWith("pacstrap", StringComparison.Ordinal)) + " ";
                    Check.Equal(desktop != "none", packages.Contains(" bluez bluez-utils "), desktop + ": packages");
                    Check.Equal(desktop == "hyprland", packages.Contains(" blueman "), desktop + ": a window to pair devices");
                    Check.Equal(desktop != "none", box.Calls.Any(call => call.EndsWith("systemctl enable bluetooth.service", StringComparison.Ordinal)),
                        desktop + ": service");
                }
            }
        }

        public static void TheChosenDriversAreInstalled()
        {
            StagingRequest request = Samples.Request();
            request.Plan.HardwarePackages = new[] { "vulkan-radeon", "gone", "fprintd" };
            using (ScriptSandbox box = Open(request))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                string packages = box.Calls.First(call => call.StartsWith("pacstrap", StringComparison.Ordinal));
                Check.True(packages.EndsWith(" vulkan-radeon fprintd", StringComparison.Ordinal), "packages: " + packages);
                Check.True(box.Output.Contains("gone does not exist any more"), "nothing said about the missing package");
                Check.True(!File.Exists(box.PathOf("target/etc/systemd/system/linuxdeploy-nvidia.service")), "a check for NVIDIA");
            }
        }

        public static void ADriverFromNvidiaIsCheckedAtTheFirstStart()
        {
            foreach (bool works in new[] { true, false })
            {
                StagingRequest request = Samples.Request();
                request.Plan.HardwarePackages = new[] { "nvidia-open", "nvidia-utils", "vulkan-nouveau" };
                using (ScriptSandbox box = Open(request))
                {
                    if (box == null)
                    {
                        return;
                    }

                    box.Run();
                    Check.True(box.Calls.Any(call => call.EndsWith("systemctl enable linuxdeploy-nvidia.service", StringComparison.Ordinal)),
                        "the check is not enabled");
                    Check.True(box.Read("target/etc/mkinitcpio.conf.d/linuxdeploy-nvidia.conf").Contains("HOOKS=(${HOOKS[@]/kms/})"),
                        "the open source driver stays in the initramfs");

                    if (works)
                    {
                        Directory.CreateDirectory(box.PathOf("nvidia/0000_01"));
                    }

                    // The card's folder has a colon in its name, which Windows does not allow.
                    box.Write("target/usr/local/lib/linuxdeploy/finish.sh", box.Read("target/usr/local/lib/linuxdeploy-nvidia.sh")
                        .Replace("'/sys/bus/pci/drivers/nvidia/*:*'", "\"$SB/nvidia/*_*\"")
                        .Replace(" /etc/", " $SB/target/etc/")
                        .Replace(" /usr/local/", " $SB/target/usr/local/"));
                    box.RunFirstStart();

                    Check.Equal(!works, box.Calls.Contains("pacman -Rdd --noconfirm nvidia-open nvidia-utils"), "removed");
                    Check.Equal(!works, box.Calls.Contains("modprobe nouveau"), "open source driver started");
                    Check.Equal(works, File.Exists(box.PathOf("target/etc/mkinitcpio.conf.d/linuxdeploy-nvidia.conf")), "initramfs setting");
                    Check.True(!File.Exists(box.PathOf("target/etc/systemd/system/linuxdeploy-nvidia.service")), "it runs a second time");
                }
            }
        }

        public static void TheHardwareCheckTellsDriversAndNothingPersonal()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                string script = box.Read("target/usr/local/bin/linuxdeploy-hardware");
                Check.True(script != null, "the command is not installed");

                Device("bus/pci/devices/wifi", "class=0x028000", "vendor=0x14c3", "device=0x7925", "uevent=DRIVER=mt7925e");
                Device("bus/pci/devices/card", "class=0x038000", "vendor=0x1002", "device=0x1586", "uevent=PCI_ID=1002:1586");
                Device("bus/pci/devices/bridge", "class=0x060400", "vendor=0x1022", "device=0x150a", "uevent=DRIVER=pcieport");
                Device("bus/usb/devices", "idVendor=27c6", "idProduct=5110");
                Device("bus/usb/devices/reader", "bInterfaceClass=ff", "bInterfaceSubClass=00", "bInterfaceProtocol=00");
                Device("bus/iio/devices/iio0", "name=accel_3d");
                Device("class/dmi/id", "sys_vendor=Maker", "product_name=Model 1", "product_serial=SECRET-1", "product_uuid=SECRET-2");
                box.Write("readers.hwdb", "# Supported by libfprint\nusb:v27C6p5110*\n# Known unsupported devices\nusb:v27C6p5117*\n");
                script = script.Replace("/sys/", "$SB/hw/").Replace("iio:device*", "iio*")
                    .Replace("/usr/lib/udev/hwdb.d/60-autosuspend-libfprint-2.hwdb", "$SB/readers.hwdb");

                string report = Show("--report");
                Check.True(report.StartsWith("model: Maker Model 1\nkernel: ", StringComparison.Ordinal), "report: " + report);
                Check.True(report.Contains("\nfingerprint usb:27C6:5110 libfprint\ngraphics pci:1002:1586 -\nrotation sensor accel_3d\nwifi pci:14C3:7925 mt7925e\n"),
                    "parts: " + report);
                Check.True(!report.Contains("SECRET") && !report.Contains(Environment.UserName) && !report.Contains(Environment.MachineName),
                    "personal data: " + report);

                // A reader from the list of unsupported ones has no driver.
                box.Write("hw/bus/usb/devices/idProduct", "5117\n");
                string plain = Show(string.Empty);
                Check.True(plain.Contains("[OK] Wi-Fi: has a driver (mt7925e)") && plain.Contains("[--] Graphics: no driver (pci:1002:1586)")
                    && !plain.Contains("Fingerprint"), "for people: " + plain);

                void Device(string folder, params string[] files)
                {
                    Directory.CreateDirectory(box.PathOf("hw/" + folder));
                    foreach (string file in files)
                    {
                        int split = file.IndexOf('=');
                        box.Write("hw/" + folder + "/" + file.Substring(0, split), file.Substring(split + 1) + "\n");
                    }
                }

                string Show(string option)
                {
                    box.Write("target/usr/local/lib/linuxdeploy/finish.sh", "LANG=C\nset -- " + option + "\n" + script);
                    box.RunFirstStart();
                    return box.Output;
                }
            }
        }

        public static void TheGuideOpensAtTheFirstLogin()
        {
            foreach (string desktop in new[] { "hyprland", "plasma", "gnome", "none" })
            {
                StagingRequest request = Samples.Request();
                request.Plan.Desktop = desktop;
                using (ScriptSandbox box = Open(request))
                {
                    if (box == null)
                    {
                        return;
                    }

                    box.Run();
                    Check.Equal(0, box.ExitCode, desktop + ": " + box.Output);
                    string entry = box.Read("target/usr/share/applications/io.github.seungpyo1007.linuxdeploy.guide.desktop");
                    Check.Equal(desktop != "none", entry != null && entry.Contains("\nName=LinuxDeploy\n") && entry.Contains("\nExec=linuxdeploy-guide\n"), desktop + ": program menu");
                    Check.Equal(desktop != "none", box.Read("target/usr/share/linuxdeploy/guide/linuxdeploy-language") != null, desktop + ": language");
                    Check.Equal(desktop != "none", box.Read("target/usr/share/linuxdeploy/guide/icon.svg") != null, desktop + ": icon");
                    Check.Equal(desktop != "none", box.Read("target/usr/share/linuxdeploy/guide/linuxdeploy-guide") != null, desktop + ": program");

                    // Hyprland does not look into the folder for this; its own settings start the guide.
                    string auto = box.Read("target/etc/xdg/autostart/linuxdeploy-guide.desktop");
                    Check.Equal(desktop == "plasma" || desktop == "gnome", auto != null && auto.Contains("\nExec=linuxdeploy-guide --first\n"), desktop + ": login");
                    Check.Equal(desktop == "gnome", box.Calls.Any(call => call.Contains("glib-compile-schemas")), desktop + ": one welcome only");
                    string settings = box.Read("target/etc/skel/.config/hypr/hyprland.lua");
                    Check.Equal(desktop == "hyprland", settings != null && settings.Contains("exec_cmd(\"linuxdeploy-guide --first\")"),
                        desktop + ": Hyprland");
                }
            }
        }

        public static void TheGuideHasItsWordsInEachLanguage()
        {
            IDictionary<string, string> files = ArchProvider.LoadGuideFiles();
            string[] Keys(string language) => files[language + ".txt"].Split('\n').Where(line => line.Contains(" = "))
                .Select(line => line.Substring(0, line.IndexOf(" = ", StringComparison.Ordinal))).ToArray();

            string[] english = Keys("en");
            Check.Equal(english.Length, english.Distinct().Count(), "a text is there twice");
            Check.Equal(string.Join(",", english), string.Join(",", Keys("ko")), "Korean");
            Check.Equal(string.Join(",", english), string.Join(",", Keys("ja")), "Japanese");
            string program = files["linuxdeploy-guide"];
            foreach (System.Text.RegularExpressions.Match match in
                System.Text.RegularExpressions.Regex.Matches(program, "\\bt\\(\"([A-Z][A-Za-z_]+)\"\\)|\"((?:Keys?|Wall|Step)_[A-Za-z]+)\""))
            {
                string key = match.Groups[1].Value + match.Groups[2].Value;
                Check.True(key == "Key_" || english.Contains(key), "no text for " + key);
            }
        }

        // What the guide says about Hyprland's shortcuts must be what its settings do.
        public static void TheGuideKnowsTheShortcutsOfHyprland()
        {
            string settings = ArchProvider.LoadHomeFiles("hyprland")["hypr/hyprland.lua"];
            string program = ArchProvider.LoadGuideFiles()["linuxdeploy-guide"];
            string keys = program.Substring(program.IndexOf("KEYS = {", StringComparison.Ordinal));
            keys = keys.Substring(0, keys.IndexOf("\"plasma\"", StringComparison.Ordinal));
            foreach (string letter in new[] { "Space", "B", "E", "Q", "F", "V", "L" })
            {
                Check.True(keys.Contains("\"Super+" + letter + "\""), "the guide leaves out Super+" + letter);
                Check.True(settings.Contains("hl.bind(mod .. \" + " + letter + "\","), "Hyprland has no Super+" + letter);
            }
        }

        // The installer of a setup is replaced by one that overwrites settings, and one that stops halfway.
        public static void ASetupCanBeInstalledAndTakenBack()
        {
            foreach (bool works in new[] { true, false })
            {
                StagingRequest request = Samples.Request();
                request.Plan.Desktop = "hyprland";
                using (ScriptSandbox box = Open(request))
                {
                    if (box == null)
                    {
                        return;
                    }

                    foreach (string folder in new[] { "home/.config/hypr", "home/.config/other", "home/.config/chromium", "target/usr/local/lib/linuxdeploy" })
                    {
                        Directory.CreateDirectory(box.PathOf(folder));
                    }

                    box.Write("home/.config/hypr/hyprland.lua", "mine\n");
                    box.Write("home/.config/hypr/linuxdeploy.lua", "hl.env(\"XMODIFIERS\", \"@im=fcitx\")\n");
                    box.Write("home/.config/hypr/rotate.sh", "turn\n");
                    box.Write("home/.config/other/settings", "first\n");
                    box.Write("home/.config/chromium/data", "large\n");
                    box.Write("home/.bashrc", "alias mine=true\n");
                    box.Write("look.sh", ArchProvider.LoadGuideFiles()["linuxdeploy-look"]);
                    foreach (string name in new[] { "sudo", "yay", "dconf", "hyprctl" })
                    {
                        box.Write("bin/" + name, "#!/usr/bin/env bash\nexit 0\n");
                    }

                    box.Write("bin/pacman", "#!/usr/bin/env bash\nexit 1\n");
                    box.Write("bin/df", "#!/usr/bin/env bash\necho Avail; echo 99999999\n");
                    box.Write("bin/caelestia", "#!/usr/bin/env bash\nrm \"$HOME/.config/hypr/linuxdeploy.lua\"\necho theirs > \"$HOME/.config/hypr/hyprland.lua\"\n"
                        + "mkdir -p \"$HOME/.config/foot\"; echo new > \"$HOME/.config/foot/foot.ini\"\nexit " + (works ? 0 : 1) + "\n");

                    void Look(string arguments)
                    {
                        box.Write("target/usr/local/lib/linuxdeploy/finish.sh",
                            "export HOME=\"$SB/home\" LANG=C\nunset XDG_CONFIG_HOME XDG_DATA_HOME\nprintf '\\n\\n' | bash \"$SB/look.sh\" " + arguments + "\n");
                        box.RunFirstStart();
                    }

                    Look("install caelestia");
                    Check.Equal(works ? 0 : 1, box.ExitCode, "exit code: " + box.Output);
                    if (works)
                    {
                        Check.Equal("theirs\n", box.Read("home/.config/hypr/hyprland.lua"), "the setup");
                        Check.True(box.Read("home/.config/caelestia/hypr-user.lua").Contains("linuxdeploy/look.lua"), "not connected");
                        string own = box.Read("home/.config/linuxdeploy/look.lua");
                        Check.True(own.Contains("@im=fcitx") && own.Contains("linuxdeploy-guide") && own.Contains("rotate.sh"), "lost: " + own);

                        // Changed while the setup was in use, by a program that has nothing to do with it.
                        box.Write("home/.config/chromium/data", "larger\n");
                        Look("restore");
                        Check.Equal(0, box.ExitCode, "going back: " + box.Output);
                        Check.Equal("larger\n", box.Read("home/.config/chromium/data"), "browser data");
                    }

                    Check.Equal("mine\n", box.Read("home/.config/hypr/hyprland.lua"), "settings");
                    Check.True(box.Read("home/.config/hypr/linuxdeploy.lua") != null, "a removed file did not come back");
                    Check.Equal("first\n", box.Read("home/.config/other/settings"), "other programs");
                    Check.Equal("alias mine=true\n", box.Read("home/.bashrc"), "shell");
                    Check.True(box.Read("home/.config/foot/foot.ini") == null, "a file of the setup is left");
                    Check.True(Directory.GetFiles(box.PathOf("home/.local/share/linuxdeploy/look"), "foot.ini", SearchOption.AllDirectories).Length == 1,
                        "the file of the setup was deleted instead of moved away");
                    Look("current");
                    Check.Equal(string.Empty, box.Output.Trim(), "still named as in use");
                }
            }
        }

        public static void HyprlandGetsALoginScreen()
        {
            foreach (string desktop in new[] { "hyprland", "plasma" })
            {
                StagingRequest request = Samples.Request();
                request.Plan.Desktop = desktop;
                using (ScriptSandbox box = Open(request))
                {
                    if (box == null)
                    {
                        return;
                    }

                    box.Run();
                    Check.Equal(0, box.ExitCode, desktop + ": " + box.Output);
                    string settings = box.Read("target/etc/sddm.conf.d/linuxdeploy.conf");
                    Check.Equal(desktop == "hyprland", settings != null && settings.Contains("\nCurrent=linuxdeploy\n"), desktop + ": settings");
                    Check.Equal(desktop == "hyprland", box.Read("target/usr/share/sddm/themes/linuxdeploy/Main.qml") != null, desktop + ": screen");
                    Check.Equal(desktop == "hyprland", box.Read("target/usr/share/sddm/themes/linuxdeploy/Material.qml") != null, desktop + ": Material screen");
                    string unit = box.Read("target/etc/systemd/system/sddm.service.d/linuxdeploy.conf");
                    Check.Equal(desktop == "hyprland", unit != null && unit.Contains("ExecStartPre=-/usr/bin/python3 /usr/share/sddm/themes/linuxdeploy/boot-lines"), desktop + ": messages");
                    Check.Equal(desktop == "hyprland", box.Read("target/usr/share/sddm/themes/linuxdeploy/Boot.qml") != null, desktop + ": Boot.qml");
                    if (desktop == "hyprland")
                    {
                        // The keyboard on the screen is useless without its package.
                        string packages = box.Calls.First(call => call.StartsWith("pacstrap", StringComparison.Ordinal)) + " ";
                        Check.True(packages.Contains(" qt6-virtualkeyboard ") && packages.Contains(" archlinux-wallpaper "), packages);
                    }
                }
            }

            IDictionary<string, string> guide = ArchProvider.LoadGuideFiles();
            foreach (string language in new[] { "en", "ko", "ja" })
            {
                foreach (string name in new[] { "linuxdeploy", "material", "material-dark", "silent", "astronaut" })
                {
                    Check.True(guide[language + ".txt"].Contains("\nLogin_" + name + " = "), language + " has no text for " + name);
                    Check.True(guide["linuxdeploy-login"].Contains("'set " + name + "'"), name + " cannot be set");
                }

                // Every colour the guide offers has a name and is known to the command.
                foreach (string colour in new[] { "green", "teal", "blue", "violet", "pink", "red", "orange", "yellow" })
                {
                    Check.True(guide[language + ".txt"].Contains("\nColour_" + colour + " = "), language + " has no name for " + colour);
                    Check.True(guide["linuxdeploy-guide"].Contains("\"" + colour + "\""), "the guide does not offer " + colour);
                    Check.True(guide["linuxdeploy-login"].Contains(" " + colour + ") hue="), colour + " cannot be set");
                    Check.True(guide["guide.css"].Contains("button.dot." + colour + " "), colour + " has no dot");
                }
            }
        }

        public static void OtherDesktopsGetNoSettingsFiles()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);
                Check.Equal(0, box.Files("target/etc/skel/.config/hypr").Length, "Hyprland settings");
                Check.True(!box.Calls.Any(call => call.Contains("fcitx5")), "input method packages");
            }
        }

        public static void TheInstallerBootEntryIsRemovedAtTheEnd()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();

                int register = box.IndexOf("efibootmgr --create ");
                int remove = box.IndexOf("efibootmgr --bootnum 0003 --delete-bootnum");
                Check.True(register >= 0 && remove > register, "calls:\n" + string.Join("\n", box.Calls));
                Check.Equal(1, box.Calls.Count(call => call.Contains("--delete-bootnum")), "entries removed");
            }
        }

        public static void APartitionOfTheWrongSizeIsNeverFormatted()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Write("size/" + ScriptSandbox.Name(box.Request.LinuxRoot), "123456\n");
                box.Run();

                AssertStoppedBeforeAnyChange(box, "Check the target partitions");
            }
        }

        public static void APartitionOfTheWrongTypeIsNeverFormatted()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Write("type/" + ScriptSandbox.Name(box.Request.LinuxBoot), PartitionTypes.BasicData.ToString("D") + "\n");
                box.Run();

                AssertStoppedBeforeAnyChange(box, "Check the target partitions");
            }
        }

        public static void WithoutANetworkNothingIsTouched()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Write("offline", string.Empty);
                box.Run();

                AssertStoppedBeforeAnyChange(box, "Connect to the network");
                Check.True(box.Output.Contains("No connection yet. Trying for "), "the wait shows no sign of life");
            }
        }

        public static void HowFarItCameIsSavedAtEveryStep()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                string[] saved = box.Read("progress.txt").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                Check.Equal("status=running step=Connect to the network ", saved[0], "first record");
                Check.Equal("status=running step=Register Linux with the firmware ", saved[saved.Length - 2], "last step");
                Check.Equal("status=ok step=finished ", saved[saved.Length - 1], "last record");
            }
        }

        public static void TheHardwareClockIsLeftInLocalTime()
        {
            foreach (string trouble in new[] { null, "pacstrap-fails", "no-time" })
            {
                using (ScriptSandbox box = Open(Samples.Request()))
                {
                    if (box == null)
                    {
                        return;
                    }

                    if (trouble != null)
                    {
                        box.Write(trouble, string.Empty);
                    }

                    box.Run();
                    string[] clock = box.Calls.Where(call => call.StartsWith("timedatectl set-", StringComparison.Ordinal)
                        || call == "systemctl restart systemd-timesyncd.service").ToArray();
                    Check.Equal("timedatectl set-ntp true", clock[0], "the time is fetched first");
                    if (trouble == "no-time")
                    {
                        Check.Equal(1, clock.Length, "a clock nobody changed was written");
                        continue;
                    }

                    // After the time arrived, and again before the restart.
                    const string Local = "timedatectl set-timezone Asia/Seoul,timedatectl set-local-rtc 1,systemctl restart systemd-timesyncd.service";
                    Check.Equal(Local + "," + Local, string.Join(",", clock.Skip(1)), trouble ?? "a whole installation");
                    Check.True(box.IndexOf("timedatectl set-local-rtc") < box.IndexOf("mkfs"), "only after formatting");
                }
            }
        }

        public static void AFailedInstallationNeverReachesTheFirmware()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Write("pacstrap-fails", string.Empty);
                box.Run();

                Check.Equal(1, box.ExitCode, "exit code: " + box.Output);
                Check.True(box.IndexOf("efibootmgr") < 0, "the firmware was changed");
                Check.True(!box.Calls.Any(call => call.Contains("grub-install")), "the boot loader was installed");
                Check.True(box.Read("media/linuxdeploy/result.txt").StartsWith("status=failed\nstep=Install the system\n",
                    StringComparison.Ordinal), "result file: " + box.Read("media/linuxdeploy/result.txt"));
                Check.Equal("systemctl reboot", box.Calls.Last(), "last call");
            }
        }

        public static void WifiDetailsReachTheInstallerAndTheNewSystem()
        {
            StagingRequest request = Samples.Request();
            request.Plan.FileSystem = "btrfs";
            request.Wifi = new WifiNetwork { Name = "home net", Key = "pass phrase", UsesSae = true };

            using (ScriptSandbox box = Open(request))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();

                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);

                // iwd wants the name in hexadecimal when it has a space.
                Check.Equal("=686f6d65206e6574.psk", string.Join(",", box.Files("iwd")), "iwd file");
                Check.Equal("[Security]\nPassphrase=pass phrase\n", box.Read("iwd/=686f6d65206e6574.psk"), "iwd file content");
                Check.True(box.IndexOf("systemctl restart iwd.service") >= 0, "iwd was not restarted");

                string connection = box.Read("target/etc/NetworkManager/system-connections/linuxdeploy-wifi.nmconnection");
                Check.True(connection.Contains("ssid=home net\n") && connection.Contains("key-mgmt=sae\npsk=pass phrase\n"),
                    "connection for the new system: " + connection);

                Check.True(box.IndexOf("mkfs.btrfs -f -L linux " + box.Device(request.LinuxRoot)) >= 0, "btrfs format");
                Check.True(box.Read("target/etc/linuxdeploy/finish.conf").Contains("ROOT_FS=btrfs\n"), "first-start settings");
            }
        }

        public static void TheFirstStartGivesTheInstallerPartitionToLinux()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                box.Place(box.Request.LinuxRoot, 4096, 1000000);
                box.Place(box.Request.Staging, 1004096, 4194304);
                box.RunFirstStart();

                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);
                Check.Equal("parted -s /dev/sda rm 6|growpart /dev/sda 5|resize2fs " + box.Device(box.Request.LinuxRoot)
                    + "|systemctl disable linuxdeploy-finish.service",
                    string.Join("|", box.Calls.Where(call => !call.StartsWith("lsblk", StringComparison.Ordinal))), "calls");
                Check.True(box.Read("target/etc/linuxdeploy/finish.conf") == null, "the settings were left behind");
                Check.True(box.Read("target/usr/local/lib/linuxdeploy/finish.sh") == null
                    && box.Read("target/etc/systemd/system/linuxdeploy-finish.service") == null, "the first-start files were left behind");
            }
        }

        public static void TheFirstStartLeavesAPartitionThatIsNotNextToLinuxAlone()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();

                // Something else lies between the two.
                box.Place(box.Request.LinuxRoot, 4096, 1000000);
                box.Place(box.Request.Staging, 9004096, 4194304);
                box.RunFirstStart();

                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);
                Check.True(box.IndexOf("parted") < 0 && box.IndexOf("growpart") < 0 && box.IndexOf("resize2fs") < 0,
                    "calls:\n" + string.Join("\n", box.Calls));
                Check.True(box.IndexOf("systemctl disable linuxdeploy-finish.service") >= 0, "the service stays enabled");
            }
        }

        public static void TheFirstStartDoesNothingWhenTheInstallerPartitionIsGone()
        {
            using (ScriptSandbox box = Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                File.Delete(box.PathOf("dev/" + ScriptSandbox.Name(box.Request.Staging)));
                box.RunFirstStart();

                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);
                Check.True(box.IndexOf("parted") < 0 && box.IndexOf("growpart") < 0, "calls:\n" + string.Join("\n", box.Calls));
            }
        }

        private static void AssertStoppedBeforeAnyChange(ScriptSandbox box, string step)
        {
            Check.Equal(1, box.ExitCode, "exit code: " + box.Output);
            Check.True(!box.Calls.Any(call => call.StartsWith("mkfs", StringComparison.Ordinal)), "a partition was formatted");
            Check.True(box.IndexOf("pacstrap") < 0 && box.IndexOf("efibootmgr") < 0, "the installation went on");
            Check.True(box.Read("media/linuxdeploy/result.txt").StartsWith("status=failed\nstep=" + step + "\n",
                StringComparison.Ordinal), "result file: " + box.Read("media/linuxdeploy/result.txt"));
            Check.Equal("systemctl reboot", box.Calls.Last(), "last call");
        }

        internal static ScriptSandbox Open(StagingRequest request)
        {
            string bash = Samples.FindBash();
            if (bash == null)
            {
                Console.WriteLine("      (no bash found; the script was not run)");
                return null;
            }

            return new ScriptSandbox(bash, request);
        }
    }
}
