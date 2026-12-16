using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using LinuxDeploy.Engine.Programs;

namespace LinuxDeploy.Engine.Hardware
{
    /// <summary>Which devices it is for, what to expect from them and what they need.</summary>
    public sealed class HardwareRule
    {
        internal HardwareRule()
        {
        }

        public string Kind { get; internal set; }

        public string Bus { get; internal set; }

        /// <summary>Start of <see cref="HardwareDevice.Class"/>, or null for any.</summary>
        public string Class { get; internal set; }

        public string WindowsClass { get; internal set; }

        /// <summary>Empty for any.</summary>
        public IList<string> Vendors { get; internal set; }

        /// <summary>Empty for any.</summary>
        public IList<string> Devices { get; internal set; }

        /// <summary>The list in known-ids.txt the device has to be in, or null.</summary>
        public string Listed { get; internal set; }

        public Expectation Expect { get; internal set; }

        /// <summary>Names the text that explains it, or null.</summary>
        public string Note { get; internal set; }

        public bool NeedsDesktop { get; internal set; }

        public IList<string> Packages { get; internal set; }
    }

    /// <summary>
    /// Tells what to expect from each part of a computer (docs/SPEC.md,
    /// HW-1 to HW-7). The first rule that fits a device counts.
    /// </summary>
    public sealed class HardwareRules
    {
        private const string RulesResource = "LinuxDeploy.Engine.Hardware.rules.json";
        private const string IdsResource = "LinuxDeploy.Engine.Hardware.known-ids.txt";

        private static readonly Regex NamePattern = new Regex(@"^[A-Za-z][A-Za-z-]{0,31}\z");
        private static readonly Regex BusPattern = new Regex(@"^(pci|usb|acpi|hid)\z");
        private static readonly Regex HexPattern = new Regex(@"^([0-9A-F]{2}){1,4}\z");
        private static readonly Regex IdPattern = new Regex(@"^[0-9A-F]{4}\z");

        private static readonly Lazy<HardwareRules> Embedded =
            new Lazy<HardwareRules>(() => Parse(ReadResource(RulesResource), ReadResource(IdsResource)));

        private readonly HashSet<string> _known;

        private HardwareRules(IList<HardwareRule> rules, HashSet<string> known)
        {
            Rules = rules;
            _known = known;
        }

        /// <summary>The rules that are part of the program.</summary>
        public static HardwareRules BuiltIn => Embedded.Value;

        public IList<HardwareRule> Rules { get; }

        /// <param name="devices">The parts of the computer.</param>
        /// <param name="confirmed">Ids of the parts that were seen working on this model.</param>
        public HardwareResult Evaluate(IEnumerable<HardwareDevice> devices, ICollection<string> confirmed = null)
        {
            var parts = new List<HardwarePart>();
            foreach (HardwareDevice device in devices)
            {
                HardwareRule rule = Rules.FirstOrDefault(item => Fits(item, device));

                // One camera or adapter shows up as several devices.
                if (rule == null || parts.Any(part => part.Kind == rule.Kind && part.Device.Id == device.Id))
                {
                    continue;
                }

                bool seen = confirmed != null && confirmed.Contains(device.Id);
                parts.Add(new HardwarePart(device, rule, seen ? Expectation.Confirmed : rule.Expect));
            }

            // In the order the rules name the kinds.
            List<string> kinds = Rules.Select(rule => rule.Kind).Distinct().ToList();
            return new HardwareResult(parts.OrderBy(part => kinds.IndexOf(part.Kind)).ToList());
        }

        /// <exception cref="InvalidDataException">A value is not what it should be.</exception>
        public static HardwareRules Parse(string json, string knownIds)
        {
            var known = new HashSet<string>(StringComparer.Ordinal);
            var lists = new HashSet<string>(StringComparer.Ordinal);
            foreach (string line in knownIds.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#'))
            {
                string[] words = line.Split(' ');
                if (words.Length < 4)
                {
                    throw new InvalidDataException("A line in the list of ids is too short: " + line);
                }

                lists.Add(words[0]);
                foreach (string device in words.Skip(3))
                {
                    known.Add(words[0] + " " + words[1] + ":" + words[2] + ":" + device);
                }
            }

            object[] entries = (new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>)?["rules"] as object[]
                ?? throw new InvalidDataException("The hardware rules are missing.");
            var rules = new List<HardwareRule>();
            foreach (object item in entries)
            {
                var entry = item as IDictionary<string, object> ?? throw new InvalidDataException("A rule must be an object.");
                string expect = Text(entry, "expect", NamePattern, true);

                // Only a report about a model can confirm anything.
                if (!Enum.TryParse(expect, true, out Expectation expectation) || expectation == Expectation.Confirmed)
                {
                    throw new InvalidDataException("Unknown expectation in a hardware rule: " + expect);
                }

                var rule = new HardwareRule
                {
                    Kind = Text(entry, "kind", NamePattern, true),
                    Bus = Text(entry, "bus", BusPattern, true),
                    Class = Text(entry, "class", HexPattern, false),
                    WindowsClass = Text(entry, "windowsClass", NamePattern, false),
                    Vendors = List(entry, "vendors", IdPattern),
                    Devices = List(entry, "devices", IdPattern),
                    Listed = Text(entry, "listed", NamePattern, false),
                    Expect = expectation,
                    Note = Text(entry, "note", NamePattern, false),
                    NeedsDesktop = entry.TryGetValue("needsDesktop", out object flag) && flag is bool needed && needed,
                    Packages = List(entry, "packages", ProgramCatalog.PackagePattern),
                };
                if (rule.Listed != null && !lists.Contains(rule.Listed))
                {
                    throw new InvalidDataException("There is no list of ids named " + rule.Listed + ".");
                }

                rules.Add(rule);
            }

            return new HardwareRules(rules, known);
        }

        private bool Fits(HardwareRule rule, HardwareDevice device)
        {
            return rule.Bus == device.Bus
                && (rule.Class == null || device.Class.StartsWith(rule.Class, StringComparison.Ordinal))
                && (rule.WindowsClass == null || rule.WindowsClass == device.WindowsClass)
                && (rule.Vendors.Count == 0 || rule.Vendors.Contains(device.Vendor))
                && (rule.Devices.Count == 0 || rule.Devices.Contains(device.Product))
                && (rule.Listed == null || _known.Contains(rule.Listed + " " + device.Id));
        }

        private static string ReadResource(string name)
        {
            using (var reader = new StreamReader(typeof(HardwareRules).Assembly.GetManifestResourceStream(name), Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static string Text(IDictionary<string, object> entry, string key, Regex pattern, bool needed)
        {
            return needed || entry.ContainsKey(key)
                ? Require(entry.TryGetValue(key, out object value) ? value as string : null, pattern, key)
                : null;
        }

        private static IList<string> List(IDictionary<string, object> entry, string key, Regex pattern)
        {
            if (!entry.TryGetValue(key, out object value))
            {
                return new List<string>();
            }

            return (value as object[] ?? throw new InvalidDataException("\"" + key + "\" must be a list."))
                .Select(item => Require(item as string, pattern, key)).ToList();
        }

        private static string Require(string value, Regex pattern, string what)
        {
            if (value == null || value.EndsWith("\n", StringComparison.Ordinal) || !pattern.IsMatch(value))
            {
                throw new InvalidDataException("Invalid " + what + " in a hardware rule: " + (value ?? "(missing)"));
            }

            return value;
        }
    }
}
