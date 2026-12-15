using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace LinuxDeploy.Engine.Localization
{
    /// <summary>A language the interface can be shown in.</summary>
    public sealed class LanguageOption
    {
        public LanguageOption(string code, string nativeName)
        {
            Code = code;
            NativeName = nativeName;
        }

        public string Code { get; }

        public string NativeName { get; }
    }

    /// <summary>
    /// Looks up user-visible text in the embedded language files under
    /// Localization/Strings. XAML binds to the indexer, so changing
    /// <see cref="Language"/> updates every open screen.
    /// </summary>
    public sealed class Localizer : INotifyPropertyChanged
    {
        public const string FallbackLanguage = "en";

        private const string ResourcePrefix = "LinuxDeploy.Engine.Localization.Strings.";

        private readonly Dictionary<string, string> _fallback;
        private Dictionary<string, string> _current;
        private string _language;

        private Localizer()
        {
            _fallback = Load(FallbackLanguage);
            _current = _fallback;
            _language = FallbackLanguage;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public event EventHandler LanguageChanged;

        public static Localizer Instance { get; } = new Localizer();

        public static IReadOnlyList<LanguageOption> Languages { get; } = new[]
        {
            new LanguageOption("en", "English"),
            new LanguageOption("ko", "한국어"),
            new LanguageOption("ja", "日本語"),
        };

        public string Language
        {
            get => _language;
            set
            {
                if (value == _language)
                {
                    return;
                }

                _current = value == FallbackLanguage ? _fallback : Load(value);
                _language = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
                LanguageChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>The text for <paramref name="key"/>, or the key itself when it is unknown.</summary>
        public string this[string key]
        {
            get
            {
                if (_current.TryGetValue(key, out string text) || _fallback.TryGetValue(key, out text))
                {
                    return text;
                }

                return key;
            }
        }

        public string Format(string key, params object[] arguments)
        {
            return string.Format(CultureInfo.InvariantCulture, this[key], arguments);
        }

        /// <summary>Picks the interface language that matches the Windows display language.</summary>
        public static string DetectLanguage()
        {
            string system = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            foreach (LanguageOption option in Languages)
            {
                if (option.Code == system)
                {
                    return option.Code;
                }
            }

            return FallbackLanguage;
        }

        // Language files are "key = text" lines; "#" starts a comment and
        // "\n" stands for a line break.
        private static Dictionary<string, string> Load(string language)
        {
            var strings = new Dictionary<string, string>(StringComparer.Ordinal);
            Assembly assembly = typeof(Localizer).Assembly;
            using (Stream stream = assembly.GetManifestResourceStream(ResourcePrefix + language + ".txt"))
            {
                if (stream == null)
                {
                    return strings;
                }

                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        int separator = line.IndexOf('=');
                        if (separator <= 0 || line.TrimStart().StartsWith("#", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        string key = line.Substring(0, separator).Trim();
                        string text = line.Substring(separator + 1).Trim().Replace("\\n", "\n");
                        strings[key] = text;
                    }
                }
            }

            return strings;
        }
    }
}
