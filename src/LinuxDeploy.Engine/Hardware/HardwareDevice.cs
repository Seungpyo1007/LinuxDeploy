using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LinuxDeploy.Engine.Hardware
{
    /// <summary>One part of the computer, named the way the bus it sits on names it.</summary>
    public sealed class HardwareDevice
    {
        private static readonly Regex Pci = new Regex(@"^PCI\\VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        private static readonly Regex Usb = new Regex(@"^USB\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        private static readonly Regex Acpi = new Regex(@"^ACPI\\VEN_([0-9A-Z]{3,4})&DEV_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        private static readonly Regex Hid = new Regex(@"^HID\\V(?:EN|ID)_([0-9A-Z]{3,4})&(?:DEV|PID)_([0-9A-F]{4})", RegexOptions.IgnoreCase);

        private static readonly Regex PciClass = new Regex(@"[\\&]CC_([0-9A-F]{4})", RegexOptions.IgnoreCase);
        private static readonly Regex UsbClass =
            new Regex(@"^USB\\(?:Dev)?Class_([0-9A-F]{2})&SubClass_([0-9A-F]{2})&Prot_([0-9A-F]{2})", RegexOptions.IgnoreCase);
        private static readonly Regex HidUsage = new Regex(@"^HID_DEVICE_UP:([0-9A-F]{4})_U:([0-9A-F]{4})", RegexOptions.IgnoreCase);

        /// <summary>pci, usb, acpi or hid.</summary>
        public string Bus { get; private set; }

        public string Vendor { get; private set; }

        public string Product { get; private set; }

        /// <summary>
        /// What the device says it is: class and subclass on PCI, class,
        /// subclass and protocol on USB, usage page and usage for HID.
        /// </summary>
        public string Class { get; private set; }

        /// <summary>The name Windows shows.</summary>
        public string Name { get; private set; }

        /// <summary>Where Windows files it, such as "Net".</summary>
        public string WindowsClass { get; private set; }

        /// <summary>For example "pci:14C3:7925".</summary>
        public string Id => Bus + ":" + Vendor + ":" + Product;

        /// <summary>Reads the ids Windows reports. Null for a device on none of the known buses.</summary>
        public static HardwareDevice FromWindows(string name, string windowsClass,
            IEnumerable<string> hardwareIds, IEnumerable<string> compatibleIds)
        {
            List<string> ids = (hardwareIds ?? new string[0]).ToList();
            List<string> all = ids.Concat(compatibleIds ?? new string[0]).ToList();
            return Create("pci", Pci, PciClass) ?? Create("usb", Usb, UsbClass)
                ?? Create("acpi", Acpi, null) ?? Create("hid", Hid, HidUsage);

            HardwareDevice Create(string bus, Regex idPattern, Regex classPattern)
            {
                Match id = ids.Select(text => idPattern.Match(text)).FirstOrDefault(match => match.Success);
                if (id == null)
                {
                    return null;
                }

                Match kind = classPattern == null ? null
                    : all.Select(text => classPattern.Match(text)).FirstOrDefault(match => match.Success);
                return new HardwareDevice
                {
                    Bus = bus,
                    Vendor = id.Groups[1].Value.ToUpperInvariant(),
                    Product = id.Groups[2].Value.ToUpperInvariant(),
                    Class = kind == null ? string.Empty
                        : string.Concat(kind.Groups.Cast<Group>().Skip(1).Select(group => group.Value)).ToUpperInvariant(),
                    Name = name ?? string.Empty,
                    WindowsClass = windowsClass ?? string.Empty,
                };
            }
        }
    }
}
