using System.IO;
using System.Linq;
using LinuxDeploy.Engine.Hardware;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Profiles;
using LinuxDeploy.Engine.Providers;
using LinuxDeploy.Engine.Providers.Arch;

namespace LinuxDeploy.Tests
{
    public static class HardwareTests
    {
        public static void TheIdsOfWindowsAreRead()
        {
            HardwareDevice wifi = HardwareDevice.FromWindows("Wi-Fi", "Net",
                new[] { @"PCI\VEN_14C3&DEV_7925&SUBSYS_63701A3B&REV_00", @"PCI\VEN_14C3&DEV_7925&CC_0280" }, null);
            Check.Equal("pci:14C3:7925 0280", wifi.Id + " " + wifi.Class, "PCI");

            HardwareDevice bluetooth = HardwareDevice.FromWindows("Bluetooth", "Bluetooth",
                new[] { @"USB\VID_13d3&PID_3608&REV_0100&MI_00" },
                new[] { @"USB\COMPAT_VID_13d3&Class_e0&SubClass_01&Prot_01", @"USB\Class_e0&SubClass_01&Prot_01" });
            Check.Equal("usb:13D3:3608 E00101", bluetooth.Id + " " + bluetooth.Class, "USB");

            HardwareDevice sensor = HardwareDevice.FromWindows("Sensor", "Sensor",
                new[] { @"HID\VEN_ITE&DEV_8353&Col02", @"HID\ITE8353&Col02", "HID_DEVICE_UP:0020_U:0001" }, null);
            Check.Equal("hid:ITE:8353 00200001", sensor.Id + " " + sensor.Class, "HID");

            Check.True(HardwareDevice.FromWindows("WAN Miniport", "Net", new[] { "ms_ndiswanip" }, null) == null, "no hardware");
            Check.True(HardwareDevice.FromWindows(null, null, null, null) == null, "no ids");
        }

        public static void EachGraphicsCardGetsItsDriver()
        {
            // Turing and later, then Pascal, whose vendor driver is not in Arch's repositories.
            ExpectPart(Pci("10DE", "1E02", "0300"), "graphics Works Nvidia nvidia-open,nvidia-utils,vulkan-nouveau");
            ExpectPart(Pci("10DE", "1B80", "0300"), "graphics Works NvidiaOld vulkan-nouveau");
            ExpectPart(Pci("1002", "1586", "0380"), "graphics Works  vulkan-radeon");
            ExpectPart(Pci("8086", "9A49", "0300"), "graphics Works  vulkan-intel");
            ExpectPart(Pci("8086", "FFFE", "0300"), "graphics Unknown  vulkan-intel");
            ExpectPart(Pci("5333", "8811", "0300"), "graphics Unknown  ");
        }

        public static void ALaptopWithTwoCardsGetsBothDrivers()
        {
            HardwareResult result = HardwareRules.BuiltIn.Evaluate(new[] { Pci("10DE", "25A2", "0302"), Pci("8086", "9A49", "0300") });
            Check.Equal("nvidia-open,nvidia-utils,vulkan-nouveau,vulkan-intel", string.Join(",", result.Packages(true)), "packages");
            Check.Equal(0, result.Packages(false).Count, "packages without a desktop");
        }

        public static void FingerprintReadersAreToldApart()
        {
            ExpectPart(Usb("27C6", "5117", "FF0000", "Biometric"), "fingerprint No  ");
            ExpectPart(Usb("04F3", "0C26", "FF0000", "Biometric"), "fingerprint Works  fprintd");
            ExpectPart(Usb("FFFF", "0001", "FF0000", "Biometric"), "fingerprint Unknown  ");
        }

        public static void OnlyTheModelConfirmsAPart()
        {
            DeviceProfile profile = DeviceProfile.FindByProduct("ROG Flow Z13 GZ302EA_GZ302EA");
            HardwareDevice[] devices = { Usb("13D3", "3608", "E00101", "Bluetooth"), Pci("14C3", "7925", "0280"), Pci("1002", "1586", "0380") };

            HardwareResult result = HardwareRules.BuiltIn.Evaluate(devices, profile.Confirmed);
            Check.Equal("graphics Confirmed,wifi Confirmed,bluetooth Works",
                string.Join(",", result.Parts.Select(part => part.Kind + " " + part.Expectation)), "on the model");
            Check.True(HardwareRules.BuiltIn.Evaluate(devices).Parts.All(part => part.Expectation == Expectation.Works), "elsewhere");
        }

        public static void AMissingNetworkIsNoticed()
        {
            HardwareDevice unknown = Pci("FFFF", "0001", "0280");
            HardwareDevice broadcom = Pci("14E4", "43A0", "0280");
            HardwareDevice cable = Pci("10EC", "8168", "0200");
            Check.True(Missing(unknown), "unknown Wi-Fi");
            Check.True(Missing(broadcom), "Wi-Fi with a driver of its own");
            Check.True(!Missing(unknown, cable), "a cable works");
            Check.True(!Missing(Pci("14C3", "7925", "0280")), "Wi-Fi works");
            Check.True(!Missing(Pci("10DE", "1E02", "0300")), "no adapter seen, such as in some virtual machines");

            bool Missing(params HardwareDevice[] devices) => HardwareRules.BuiltIn.Evaluate(devices).NetworkMissing;
        }

        public static void APartIsListedOnce()
        {
            HardwareDevice camera = Usb("0BDA", "636E", "0E0300", "Camera");
            Check.Equal(1, HardwareRules.BuiltIn.Evaluate(new[] { camera, camera }).Parts.Count, "parts");
        }

        public static void EveryRuleHasItsWordsInEachLanguage()
        {
            string folder = Path.Combine(Check.Samples, "..", "..", "..", "src", "LinuxDeploy.Engine", "Localization", "Strings");
            foreach (string language in new[] { "en", "ko", "ja" })
            {
                string texts = File.ReadAllText(Path.Combine(folder, language + ".txt"));
                foreach (string key in HardwareRules.BuiltIn.Rules.Select(rule => "Kind_" + rule.Kind)
                    .Concat(HardwareRules.BuiltIn.Rules.Where(rule => rule.Note != null).Select(rule => "Note_" + rule.Note))
                    .Concat(System.Enum.GetNames(typeof(Expectation))).Distinct())
                {
                    Check.True(texts.Contains("\nHardware_" + key + " = "), language + " has no text for " + key);
                }
            }
        }

        public static void TheInstallerGetsThePackagesOnlyWhenTheyAreSafe()
        {
            StagingRequest request = Samples.Request();
            request.Plan.HardwarePackages = new[] { "nvidia-open", "nvidia-utils" };
            request.Plan = InstallPlan.FromLines(request.Plan.ToLines());
            Check.True(ArchProvider.BuildConfig(request).Contains("LD_HARDWARE_PACKAGES='nvidia-open nvidia-utils'\n"), "packages");

            request.Plan.HardwarePackages = new[] { "mesa; reboot" };
            Check.Throws<System.InvalidOperationException>(() => ArchProvider.BuildConfig(request), "a package name with a command");
        }

        public static void AMistakeInTheRulesIsRefused()
        {
            const string Ids = "wifi pci 14C3 7925\n";
            Check.Equal(1, HardwareRules.Parse(Rule("\"packages\":[\"mesa\"]"), Ids).Rules.Count, "a good rule");
            foreach (string mistake in new[]
            {
                "\"packages\":[\"mesa; reboot\"]", "\"packages\":[\"mesa\\n\"]", "\"packages\":\"mesa\"", "\"vendors\":[\"14c3\"]",
                "\"listed\":\"nothing\"", "\"expect\":\"confirmed\"", "\"expect\":\"7\"", "\"class\":\"3\"",
            })
            {
                Check.Throws<InvalidDataException>(() => HardwareRules.Parse(Rule(mistake), Ids), mistake);
            }

            Check.Throws<InvalidDataException>(() => HardwareRules.Parse(Rule("\"note\":\"A\""), "wifi pci 14C3\n"), "a short line");

            // The last of two equal names counts.
            string Rule(string more) => "{\"rules\":[{\"kind\":\"wifi\",\"bus\":\"pci\",\"expect\":\"works\"," + more + "}]}";
        }

        private static void ExpectPart(HardwareDevice device, string expected)
        {
            HardwarePart part = HardwareRules.BuiltIn.Evaluate(new[] { device }).Parts.Single();
            Check.Equal(expected, part.Kind + " " + part.Expectation + " " + part.Rule.Note + " " + string.Join(",", part.Rule.Packages),
                device.Id);
        }

        private static HardwareDevice Pci(string vendor, string product, string kind)
        {
            return HardwareDevice.FromWindows("Part", null,
                new[] { @"PCI\VEN_" + vendor + "&DEV_" + product, @"PCI\VEN_" + vendor + "&CC_" + kind }, null);
        }

        private static HardwareDevice Usb(string vendor, string product, string kind, string windowsClass)
        {
            return HardwareDevice.FromWindows("Part", windowsClass, new[] { @"USB\VID_" + vendor + "&PID_" + product },
                new[] { @"USB\Class_" + kind.Substring(0, 2) + "&SubClass_" + kind.Substring(2, 2) + "&Prot_" + kind.Substring(4, 2) });
        }
    }
}
