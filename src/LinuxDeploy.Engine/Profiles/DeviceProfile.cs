using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LinuxDeploy.Engine.Profiles
{
    /// <summary>A package repository a device profile adds.</summary>
    public sealed class ProfileRepository
    {
        public string Name { get; set; }

        public string Server { get; set; }

        /// <summary>Fingerprint of the key that signs the repository.</summary>
        public string Key { get; set; }
    }

    /// <summary>
    /// Hardware-specific additions applied after the base installation
    /// (DEV-1 to DEV-4). Profiles are JSON files embedded in the program.
    /// </summary>
    public sealed class DeviceProfile
    {
        private const string ResourcePrefix = "LinuxDeploy.Engine.Profiles.";

        // Profile values end up in a shell script, so each kind is held to a
        // strict pattern when the file is read.
        private static readonly Regex IdPattern = new Regex("^[a-z0-9][a-z0-9-]{0,63}$");
        private static readonly Regex PackagePattern = new Regex(@"^[a-z0-9][a-z0-9@._+-]{0,63}$");
        private static readonly Regex ServicePattern = new Regex(@"^[A-Za-z0-9@._-]{1,64}\.(service|timer|socket)$");
        private static readonly Regex ParameterPattern = new Regex(@"^[A-Za-z0-9_.-]+(=[A-Za-z0-9_.,:-]+)?$");
        private static readonly Regex ServerPattern = new Regex(@"^https://[A-Za-z0-9.-]+(/[A-Za-z0-9._$/-]*)?$");
        private static readonly Regex KeyPattern = new Regex("^[0-9A-F]{40}$");
        private static readonly Regex DevicePattern = new Regex(@"^(pci|usb|acpi|hid):[0-9A-Z]{3,4}:[0-9A-F]{4}$");

        private static readonly Lazy<IList<DeviceProfile>> Embedded = new Lazy<IList<DeviceProfile>>(LoadEmbedded);

        public string Id { get; private set; }

        public string Name { get; private set; }

        /// <summary>Parts of the product name the profile applies to.</summary>
        public IList<string> Products { get; private set; }

        public IList<ProfileRepository> Repositories { get; private set; }

        public IList<string> Packages { get; private set; }

        public IList<string> Services { get; private set; }

        public IList<string> KernelParameters { get; private set; }

        /// <summary>Ids of the parts somebody saw working in Linux on this model, like "pci:14C3:7925".</summary>
        public IList<string> Confirmed { get; private set; }

        public static IList<DeviceProfile> All => Embedded.Value;

        public static DeviceProfile FindById(string id)
        {
            return All.FirstOrDefault(profile => profile.Id == id);
        }

        /// <summary>Returns the profile for a product name as the firmware reports it, or null.</summary>
        public static DeviceProfile FindByProduct(string product)
        {
            if (string.IsNullOrEmpty(product))
            {
                return null;
            }

            return All.FirstOrDefault(profile => profile.Products.Any(
                part => product.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        public static DeviceProfile Parse(string json)
        {
            if (!(new JavaScriptSerializer().DeserializeObject(json) is IDictionary<string, object> root))
            {
                throw new InvalidDataException("A device profile must be a JSON object.");
            }

            var profile = new DeviceProfile
            {
                Id = Require(Text(root, "id"), IdPattern, "id"),
                Name = Text(root, "name"),
                Products = List(root, "products", null),
                Packages = List(root, "packages", PackagePattern),
                Services = List(root, "services", ServicePattern),
                KernelParameters = List(root, "kernelParameters", ParameterPattern),
                Confirmed = List(root, "confirmed", DevicePattern),
                Repositories = new List<ProfileRepository>(),
            };

            if (string.IsNullOrWhiteSpace(profile.Name) || profile.Products.Count == 0)
            {
                throw new InvalidDataException("A device profile needs a name and at least one product.");
            }

            if (root.TryGetValue("repositories", out object value) && value is IEnumerable repositories)
            {
                foreach (object item in repositories)
                {
                    if (!(item is IDictionary<string, object> entry))
                    {
                        throw new InvalidDataException("A repository must be a JSON object.");
                    }

                    profile.Repositories.Add(new ProfileRepository
                    {
                        Name = Require(Text(entry, "name"), IdPattern, "repository name"),
                        Server = Require(Text(entry, "server"), ServerPattern, "repository server"),
                        Key = Require(Text(entry, "key"), KeyPattern, "repository key"),
                    });
                }
            }

            return profile;
        }

        private static IList<DeviceProfile> LoadEmbedded()
        {
            Assembly assembly = typeof(DeviceProfile).Assembly;
            var profiles = new List<DeviceProfile>();
            foreach (string name in assembly.GetManifestResourceNames().OrderBy(name => name, StringComparer.Ordinal))
            {
                if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal))
                {
                    continue;
                }

                using (var reader = new StreamReader(assembly.GetManifestResourceStream(name), Encoding.UTF8))
                {
                    profiles.Add(Parse(reader.ReadToEnd()));
                }
            }

            return profiles;
        }

        private static string Text(IDictionary<string, object> entry, string key)
        {
            return entry.TryGetValue(key, out object value) ? value as string : null;
        }

        private static IList<string> List(IDictionary<string, object> entry, string key, Regex pattern)
        {
            var result = new List<string>();
            if (entry.TryGetValue(key, out object value) && value is IEnumerable items && !(value is string))
            {
                foreach (object item in items)
                {
                    string text = item as string;
                    result.Add(pattern == null
                        ? text ?? throw new InvalidDataException("Expected text in " + key + ".")
                        : Require(text, pattern, key));
                }
            }

            return result;
        }

        private static string Require(string value, Regex pattern, string what)
        {
            if (value == null || !pattern.IsMatch(value))
            {
                throw new InvalidDataException("Invalid " + what + " in a device profile: " + (value ?? "(missing)"));
            }

            return value;
        }
    }
}
