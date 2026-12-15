using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LinuxDeploy.Engine.Providers.Arch
{
    /// <summary>One entry of the Arch Linux release list.</summary>
    public sealed class ArchRelease
    {
        public string Version { get; set; }

        /// <summary>Path of the image below a mirror, such as "/iso/2026.12.01/archlinux-2026.12.01-x86_64.iso".</summary>
        public string IsoPath { get; set; }

        public string Sha256 { get; set; }
    }

    /// <summary>
    /// Reads the release list published at archlinux.org and knows the
    /// mirrors. The checksum always comes from archlinux.org over HTTPS; the
    /// image itself may come from any mirror because it is checked against
    /// that checksum (SAF-5).
    /// </summary>
    public static class ArchReleases
    {
        public const string ListUrl = "https://archlinux.org/releng/releases/json/";

        private static readonly Regex VersionPattern = new Regex(@"^\d{4}\.\d{2}\.\d{2}$");
        private static readonly Regex HashPattern = new Regex("^[0-9a-f]{64}$");
        private static readonly Regex PathPattern = new Regex(@"^/iso/[0-9.]+/archlinux-[0-9.]+-x86_64\.iso$");

        private static readonly string[] Worldwide =
        {
            "https://geo.mirror.pkgbuild.com",
            "https://mirrors.kernel.org/archlinux",
            "https://mirror.rackspace.com/archlinux",
        };

        private static readonly Dictionary<string, string[]> Regional = new Dictionary<string, string[]>
        {
            ["kr"] = new[] { "https://ftp.lanet.kr/pub/archlinux", "https://mirror.funami.tech/arch" },
            ["jp"] = new[] { "https://ftp.jaist.ac.jp/pub/Linux/ArchLinux", "https://ftp.tsukuba.wide.ad.jp/Linux/archlinux" },
        };

        /// <summary>Picks the latest release that is still offered for download.</summary>
        public static ArchRelease ParseLatest(string json)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            var root = serializer.DeserializeObject(json) as IDictionary<string, object>;
            if (root == null || !(root.TryGetValue("releases", out object list) && list is IEnumerable releases))
            {
                throw new InvalidDataException("The release list has an unexpected format.");
            }

            string latest = root.TryGetValue("latest_version", out object value) ? value as string : null;
            ArchRelease newest = null;

            foreach (object item in releases)
            {
                if (!(item is IDictionary<string, object> entry))
                {
                    continue;
                }

                var release = new ArchRelease
                {
                    Version = Text(entry, "version"),
                    IsoPath = Text(entry, "iso_url"),
                    Sha256 = Text(entry, "sha256_sum"),
                };
                bool available = entry.TryGetValue("available", out object flag) && flag is bool isAvailable && isAvailable;

                // Values end up in file names and addresses, so anything that
                // does not look exactly as expected is skipped.
                if (!available || release.Version == null || !VersionPattern.IsMatch(release.Version)
                    || release.Sha256 == null || !HashPattern.IsMatch(release.Sha256)
                    || release.IsoPath == null || !PathPattern.IsMatch(release.IsoPath))
                {
                    continue;
                }

                if (release.Version == latest)
                {
                    return release;
                }

                if (newest == null || string.CompareOrdinal(release.Version, newest.Version) > 0)
                {
                    newest = release;
                }
            }

            return newest ?? throw new InvalidDataException("The release list offers no usable image.");
        }

        /// <summary>Download addresses for a release, starting with the chosen region.</summary>
        public static IList<string> Urls(ArchRelease release, string mirror)
        {
            var urls = new List<string>();
            if (mirror != null && Regional.TryGetValue(mirror, out string[] regional))
            {
                foreach (string server in regional)
                {
                    urls.Add(server + release.IsoPath);
                }
            }

            // The worldwide mirrors are the fallback for every choice.
            foreach (string server in Worldwide)
            {
                urls.Add(server + release.IsoPath);
            }

            return urls;
        }

        private static string Text(IDictionary<string, object> entry, string key)
        {
            return entry.TryGetValue(key, out object value) ? value as string : null;
        }
    }
}
