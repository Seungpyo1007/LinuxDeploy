using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LinuxDeploy.Engine.Programs
{
    /// <summary>One program the user can tick.</summary>
    public sealed class ProgramEntry
    {
        internal ProgramEntry()
        {
        }

        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>Text by language code; "en" stands in for a missing one.</summary>
        public IDictionary<string, string> About { get; internal set; }

        /// <summary>Packages from the distribution's own repositories.</summary>
        public IList<string> Packages { get; internal set; }

        /// <summary>Further packages when Linux is installed in that language.</summary>
        public IDictionary<string, IList<string>> LanguagePackages { get; internal set; }

        /// <summary>For a browser: what starts it.</summary>
        public string Command { get; internal set; }

        /// <summary>For a browser: its entry in the program menu, which makes it the default.</summary>
        public string DesktopFile { get; internal set; }

        /// <summary>The maker's install script, run as the new user. Only in the built-in list.</summary>
        public string Installer { get; internal set; }

        public bool NeedsDesktop { get; internal set; }

        /// <summary>Ticked from the start.</summary>
        public bool Selected { get; internal set; }
    }

    /// <summary>Programs of one kind, shown under one heading.</summary>
    public sealed class ProgramGroup
    {
        internal ProgramGroup()
        {
        }

        public string Id { get; internal set; }

        public IDictionary<string, string> Name { get; internal set; }

        public IDictionary<string, string> About { get; internal set; }

        public IList<ProgramEntry> Programs { get; internal set; }
    }

    /// <summary>
    /// The programs LinuxDeploy offers to install. The list is a JSON file
    /// (docs/PROGRAMS.md): one is part of the program, and further ones can
    /// add to it. A package name ends up in a shell script that runs as
    /// root, so every value is held to a strict pattern when a file is read.
    /// </summary>
    public sealed class ProgramCatalog
    {
        /// <summary>A file of this name next to LinuxDeploy.exe is read by itself.</summary>
        public const string FileName = "programs.json";

        public const string BrowserGroup = "browser";

        /// <summary>Package names of Arch Linux.</summary>
        public static readonly Regex PackagePattern = new Regex(@"^[a-z0-9][a-z0-9@._+-]{0,63}$");

        public static readonly Regex CommandPattern = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._+-]{0,63}$");

        public static readonly Regex DesktopFilePattern = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\.desktop$");

        private const string Resource = "LinuxDeploy.Engine.Programs.programs.json";
        private const long LargestFile = 1024 * 1024;
        private const int LongestText = 200;

        private static readonly Regex IdPattern = new Regex("^[a-z0-9][a-z0-9-]{0,63}$");
        private static readonly Regex InstallerPattern = new Regex("^https://[A-Za-z0-9.-]+(/[A-Za-z0-9._/-]*)?$");
        private static readonly Regex LanguagePattern = new Regex("^[a-z]{2}$");

        private ProgramCatalog(IList<ProgramGroup> groups)
        {
            Groups = groups;
        }

        public IList<ProgramGroup> Groups { get; }

        /// <summary>The list that is part of the program.</summary>
        public static ProgramCatalog BuiltIn()
        {
            Assembly assembly = typeof(ProgramCatalog).Assembly;
            using (var reader = new StreamReader(assembly.GetManifestResourceStream(Resource), Encoding.UTF8))
            {
                return new ProgramCatalog(Parse(reader.ReadToEnd(), true));
            }
        }

        /// <summary>The install scripts the built-in list names; no others are ever run.</summary>
        public static IList<string> KnownInstallers()
        {
            return BuiltIn().Groups.SelectMany(group => group.Programs)
                .Where(program => program.Installer != null)
                .Select(program => program.Installer)
                .ToList();
        }

        /// <summary>
        /// Adds the programs of a file. A program or group with an id that is
        /// already there replaces or extends it. Nothing is changed when the
        /// file has a mistake.
        /// </summary>
        /// <exception cref="InvalidDataException">The file has a mistake; the message says which.</exception>
        public void AddFile(string path)
        {
            if (new FileInfo(path).Length > LargestFile)
            {
                throw new InvalidDataException("The file is too large.");
            }

            Add(File.ReadAllText(path, Encoding.UTF8));
        }

        public void Add(string json)
        {
            IList<ProgramGroup> additions = Parse(json, false);
            ProgramGroup nameless = additions.FirstOrDefault(
                added => added.Name.Count == 0 && Groups.All(item => item.Id != added.Id));
            if (nameless != null)
            {
                throw new InvalidDataException("The new group \"" + nameless.Id + "\" needs a name.");
            }

            foreach (ProgramGroup added in additions)
            {
                ProgramGroup group = Groups.FirstOrDefault(item => item.Id == added.Id);
                if (group == null)
                {
                    Groups.Add(added);
                    continue;
                }

                foreach (ProgramEntry program in added.Programs)
                {
                    ProgramEntry old = group.Programs.FirstOrDefault(item => item.Id == program.Id);
                    if (old == null)
                    {
                        group.Programs.Add(program);
                    }
                    else
                    {
                        group.Programs[group.Programs.IndexOf(old)] = program;
                    }
                }
            }
        }

        /// <summary>The text in a language, or in English.</summary>
        public static string TextIn(IDictionary<string, string> texts, string language)
        {
            return texts.TryGetValue(language, out string text) || texts.TryGetValue("en", out text)
                ? text
                : texts.Values.FirstOrDefault() ?? string.Empty;
        }

        private static IList<ProgramGroup> Parse(string json, bool builtIn)
        {
            object root;
            try
            {
                root = new JavaScriptSerializer().DeserializeObject(json);
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException)
            {
                // The message goes on with the whole file; the position is enough.
                throw new InvalidDataException("This is not valid JSON: " + Regex.Match(error.Message, @"^.*?(\(\d+\)|$)").Value, error);
            }

            var groups = new List<ProgramGroup>();
            foreach (IDictionary<string, object> item in Objects(root as IDictionary<string, object>, "groups"))
            {
                bool groupNeedsDesktop = Flag(item, "needsDesktop");
                var group = new ProgramGroup
                {
                    Id = Require(Text(item, "id"), IdPattern, "group id"),
                    Name = Texts(item, "name"),
                    About = Texts(item, "about"),
                    Programs = new List<ProgramEntry>(),
                };
                foreach (IDictionary<string, object> entry in Objects(item, "programs"))
                {
                    ProgramEntry program = ParseProgram(entry, builtIn);
                    program.NeedsDesktop |= groupNeedsDesktop;
                    if (group.Programs.Any(other => other.Id == program.Id))
                    {
                        throw new InvalidDataException("The id \"" + program.Id + "\" is there twice.");
                    }

                    group.Programs.Add(program);
                }

                groups.Add(group);
            }

            return groups;
        }

        private static ProgramEntry ParseProgram(IDictionary<string, object> entry, bool builtIn)
        {
            string id = Require(Text(entry, "id"), IdPattern, "program id");
            string name = Text(entry, "name");
            if (string.IsNullOrWhiteSpace(name) || name.Length > LongestText)
            {
                throw new InvalidDataException("\"" + id + "\" needs a name.");
            }

            var program = new ProgramEntry
            {
                Id = id,
                Name = name,
                About = Texts(entry, "about"),
                Packages = Packages(entry, "packages"),
                LanguagePackages = new Dictionary<string, IList<string>>(),
                Command = Optional(entry, "command", CommandPattern),
                DesktopFile = Optional(entry, "desktopFile", DesktopFilePattern),
                Installer = Optional(entry, "installer", InstallerPattern),
                NeedsDesktop = Flag(entry, "needsDesktop"),
                Selected = Flag(entry, "selected"),
            };

            if (program.Installer != null && !builtIn)
            {
                throw new InvalidDataException("\"" + id + "\": an install script can only be named by the built-in list.");
            }

            if (program.Packages.Count == 0 && program.Installer == null)
            {
                throw new InvalidDataException("\"" + id + "\" names no packages.");
            }

            if (entry.TryGetValue("languagePackages", out object value) && value is IDictionary<string, object> languages)
            {
                foreach (string language in languages.Keys)
                {
                    program.LanguagePackages[Require(language, LanguagePattern, "language")] = Packages(languages, language);
                }
            }

            return program;
        }

        private static IEnumerable<IDictionary<string, object>> Objects(IDictionary<string, object> parent, string key)
        {
            if (parent == null || !parent.TryGetValue(key, out object value) || !(value is IEnumerable items) || value is string)
            {
                throw new InvalidDataException("\"" + key + "\" is missing or is not a list.");
            }

            return items.Cast<object>().Select(item => item as IDictionary<string, object>
                ?? throw new InvalidDataException("\"" + key + "\" must hold objects in { }."));
        }

        private static IList<string> Packages(IDictionary<string, object> entry, string key)
        {
            var result = new List<string>();
            if (entry.TryGetValue(key, out object value))
            {
                if (!(value is IEnumerable items) || value is string)
                {
                    throw new InvalidDataException("\"" + key + "\" must be a list of package names.");
                }

                foreach (object item in items)
                {
                    result.Add(Require(item as string, PackagePattern, "package name"));
                }
            }

            return result;
        }

        // Either one text for every language or { "en": ..., "ko": ... }.
        private static IDictionary<string, string> Texts(IDictionary<string, object> entry, string key)
        {
            var result = new Dictionary<string, string>();
            if (entry.TryGetValue(key, out object value))
            {
                if (value is string text)
                {
                    result["en"] = text;
                }
                else if (value is IDictionary<string, object> texts)
                {
                    foreach (KeyValuePair<string, object> item in texts)
                    {
                        result[Require(item.Key, LanguagePattern, "language")] = item.Value as string ?? string.Empty;
                    }
                }
            }

            if (result.Values.Any(item => item.Length > LongestText))
            {
                throw new InvalidDataException("\"" + key + "\" has more than " + LongestText + " characters.");
            }

            return result;
        }

        private static string Text(IDictionary<string, object> entry, string key)
        {
            return entry.TryGetValue(key, out object value) ? value as string : null;
        }

        private static bool Flag(IDictionary<string, object> entry, string key)
        {
            return entry.TryGetValue(key, out object value) && value is bool flag && flag;
        }

        private static string Optional(IDictionary<string, object> entry, string key, Regex pattern)
        {
            return entry.ContainsKey(key) ? Require(Text(entry, key), pattern, key) : null;
        }

        private static string Require(string value, Regex pattern, string what)
        {
            // $ also matches before a final line break, which must not pass.
            if (value == null || value.EndsWith("\n", StringComparison.Ordinal) || !pattern.IsMatch(value))
            {
                throw new InvalidDataException("Invalid " + what + ": " + (value ?? "(missing)"));
            }

            return value;
        }
    }
}
