using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LinuxDeploy.App.Platform;

namespace LinuxDeploy.App.Install
{
    /// <summary>
    /// Undoes what the journal records (RBK-2 to RBK-5). Only things named
    /// in the journal are touched. Steps that fail are reported and the
    /// journal is kept, so rollback can be tried again.
    /// </summary>
    public static class Rollback
    {
        /// <summary>Returns the problems met; empty when everything was undone.</summary>
        public static IList<string> Run(Journal journal, IStorageService storage, IFirmwareService firmware,
            ISystemSettings settings, Action<string> log)
        {
            IList<JournalEntry> entries = journal.Read();
            var problems = new List<string>();

            void Attempt(string what, Action action)
            {
                try
                {
                    log("rollback: " + what);
                    action();
                }
                catch (Exception error)
                {
                    problems.Add(what + ": " + error.Message);
                    log("rollback: " + what + " failed: " + error);
                }
            }

            List<Guid> partitions = entries
                .Where(entry => entry.Kind == JournalEntry.Partition)
                .Select(entry => Guid.Parse(entry["id"]))
                .ToList();

            // Windows must be what starts next before anything is deleted (RBK-3).
            if (entries.Any(entry => entry.Kind == JournalEntry.BootNext))
            {
                Attempt("clear the one-time boot selection", firmware.ClearBootNext);
            }

            foreach (JournalEntry entry in entries.Where(entry => entry.Kind == JournalEntry.BootEntry))
            {
                int number = int.Parse(entry["number"], CultureInfo.InvariantCulture);
                Attempt("delete boot option " + number.ToString("X4", CultureInfo.InvariantCulture),
                    () => firmware.DeleteBootEntry(number));
            }

            // Linux adds a boot option of its own once it is installed.
            foreach (Guid partition in partitions)
            {
                Attempt("delete boot options that start from partition " + partition,
                    () => firmware.DeleteBootEntriesFor(partition));
            }

            // Newest first, and only what still exists: the staging partition
            // is removed by Linux itself after a successful installation.
            foreach (Guid partition in Enumerable.Reverse(partitions))
            {
                Attempt("delete partition " + partition, () =>
                {
                    if (storage.ReadLayout().Find(partition) != null)
                    {
                        storage.DeletePartition(partition);
                    }
                });
            }

            JournalEntry shrink = entries.LastOrDefault(entry => entry.Kind == JournalEntry.Shrink);
            if (shrink != null)
            {
                Attempt("grow the Windows volume back", () =>
                {
                    long original = long.Parse(shrink["old-size"], CultureInfo.InvariantCulture);
                    long target = Math.Min(original, storage.GetMaximumWindowsSize());
                    if (target > storage.ReadLayout().Windows.Size)
                    {
                        storage.ResizeWindows(target);
                    }
                });
            }

            JournalEntry fastStartup = entries.FirstOrDefault(entry => entry.Kind == JournalEntry.FastStartup);
            if (fastStartup != null && fastStartup["previous"] == "1")
            {
                Attempt("turn Fast Startup back on", () => settings.SetFastStartup(true));
            }

            if (problems.Count == 0)
            {
                journal.Delete();
            }

            return problems;
        }
    }
}
