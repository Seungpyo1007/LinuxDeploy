using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace LinuxDeploy.App.Install
{
    /// <summary>One finished change, with what is needed to undo it.</summary>
    public sealed class JournalEntry
    {
        public const string Started = "started";
        public const string FastStartup = "fast-startup";
        public const string Shrink = "shrink";
        public const string Partition = "partition";
        public const string BootEntry = "boot-entry";
        public const string BootNext = "boot-next";
        public const string Staged = "staged";

        public JournalEntry(string kind, IDictionary<string, string> data)
        {
            Kind = kind;
            Data = new Dictionary<string, string>(data);
        }

        public string Kind { get; }

        public IReadOnlyDictionary<string, string> Data { get; }

        public string this[string key] => Data.TryGetValue(key, out string value) ? value : null;
    }

    /// <summary>
    /// Append-only record of changes made to the computer (INS-9). Each entry
    /// is one JSON line, flushed to disk before the next change starts, so a
    /// crash leaves a journal that still describes everything that was done.
    /// </summary>
    public sealed class Journal
    {
        private const string KindKey = "kind";

        private readonly string _path;

        public Journal(string path)
        {
            _path = path;
        }

        public string Path => _path;

        public bool Exists => File.Exists(_path);

        public void Append(string kind, params string[] keysAndValues)
        {
            if (keysAndValues.Length % 2 != 0)
            {
                throw new ArgumentException("Keys and values must come in pairs.", nameof(keysAndValues));
            }

            var data = new Dictionary<string, string> { [KindKey] = kind };
            for (int i = 0; i < keysAndValues.Length; i += 2)
            {
                data[keysAndValues[i]] = keysAndValues[i + 1];
            }

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path));
            string line = new JavaScriptSerializer().Serialize(data) + "\n";
            byte[] bytes = new UTF8Encoding(false).GetBytes(line);
            using (var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.Read))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }

        /// <summary>
        /// Reads every complete entry. A torn last line, left by a crash in
        /// the middle of a write, is ignored.
        /// </summary>
        public IList<JournalEntry> Read()
        {
            var entries = new List<JournalEntry>();
            if (!Exists)
            {
                return entries;
            }

            var serializer = new JavaScriptSerializer();
            foreach (string line in File.ReadAllLines(_path, Encoding.UTF8))
            {
                if (line.Trim().Length == 0)
                {
                    continue;
                }

                Dictionary<string, string> data;
                try
                {
                    data = serializer.Deserialize<Dictionary<string, string>>(line);
                }
                catch (ArgumentException)
                {
                    break;
                }
                catch (InvalidOperationException)
                {
                    break;
                }

                if (data == null || !data.TryGetValue(KindKey, out string kind))
                {
                    break;
                }

                data.Remove(KindKey);
                entries.Add(new JournalEntry(kind, data));
            }

            return entries;
        }

        public void Delete()
        {
            if (Exists)
            {
                File.Delete(_path);
            }
        }

        /// <summary>True when the journal records a change that rollback has to undo.</summary>
        public static bool HasChanges(IEnumerable<JournalEntry> entries)
        {
            return entries.Any(entry => entry.Kind != JournalEntry.Started);
        }
    }
}
