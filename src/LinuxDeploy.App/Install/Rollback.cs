using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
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
        private const int InstallerLogLines = 80;
        private const int InstallerLogBytes = 64 * 1024;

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

            List<JournalEntry> created = entries.Where(entry => entry.Kind == JournalEntry.Partition).ToList();
            List<Guid> partitions = created.Select(entry => Guid.Parse(entry["id"])).ToList();

            // A partition that was made but whose identifier never reached
            // the journal is recognised by the place written down beforehand.
            foreach (JournalEntry planned in entries.Where(entry => entry.Kind == JournalEntry.PartitionPlanned
                && !created.Any(done => done["role"] == entry["role"])))
            {
                Attempt("look for the " + planned["role"] + " partition that was not recorded", () =>
                {
                    long offset = long.Parse(planned["offset"], CultureInfo.InvariantCulture);
                    long size = long.Parse(planned["size"], CultureInfo.InvariantCulture);
                    PartitionInfo found = storage.ReadLayout().Partitions.FirstOrDefault(partition =>
                        partition.Offset == offset && Math.Abs(partition.Size - size) <= InstallPlan.Mebibyte);
                    if (found != null && !partitions.Contains(found.Id))
                    {
                        created.Add(new JournalEntry(JournalEntry.Partition, new Dictionary<string, string>
                        {
                            ["role"] = planned["role"],
                            ["id"] = found.Id.ToString("D"),
                            ["offset"] = planned["offset"],
                        }));
                        partitions.Add(found.Id);
                    }
                });
            }

            // The installer leaves its result on the staging partition,
            // which is about to go: this is the last chance to keep it.
            JournalEntry staged = entries.LastOrDefault(entry => entry.Kind == JournalEntry.Staged);
            if (staged != null)
            {
                KeepInstallerResult(Guid.Parse(staged["id"]), storage, log);
            }

            // Windows must be what starts next before anything is deleted
            // (RBK-3). The selection is cleared whenever a boot option was
            // made, because it is set before it is written down.
            if (entries.Any(entry => entry.Kind == JournalEntry.BootNext || entry.Kind == JournalEntry.BootEntry))
            {
                Attempt("clear the one-time boot selection", firmware.ClearBootNext);
            }

            // Boot options are found by the partition they start from, never
            // by the number written down when they were made: Linux removes
            // the installer's option itself, and the firmware may have given
            // that number to something else since. This also covers the
            // option Linux adds for itself once it is installed.
            foreach (Guid partition in partitions)
            {
                Attempt("delete boot options that start from partition " + partition,
                    () => firmware.DeleteBootEntriesFor(partition));
            }

            // Newest first, and only what still exists: the staging partition
            // is removed by Linux itself after a successful installation.
            foreach (JournalEntry entry in Enumerable.Reverse(created))
            {
                Guid partition = Guid.Parse(entry["id"]);
                Attempt("delete partition " + partition, () =>
                {
                    DiskLayout layout = storage.ReadLayout();
                    PartitionInfo found = layout.Find(partition);
                    bool placed = long.TryParse(entry["offset"], NumberStyles.Integer, CultureInfo.InvariantCulture, out long offset);

                    if (found != null)
                    {
                        // Its size may have changed (Linux grows into the
                        // installer's partition); its start never does.
                        if (placed && found.Offset != offset)
                        {
                            throw new InvalidOperationException("it is not where it was created, so it is left alone");
                        }

                        storage.DeletePartition(partition);
                        return;
                    }

                    // Gone is fine as long as nothing unknown took its place:
                    // otherwise Linux was set up again by other means, and
                    // saying "removed" would be untrue. Windows itself is not
                    // unknown: after an earlier, unfinished removal it has
                    // already grown back over the place.
                    Guid windows = layout.Windows == null ? Guid.Empty : layout.Windows.Id;
                    if (placed && long.TryParse(entry["size"], NumberStyles.Integer, CultureInfo.InvariantCulture, out long size)
                        && layout.Partitions.Any(other => !partitions.Contains(other.Id) && other.Id != windows
                            && other.Offset < offset + size && offset < other.End))
                    {
                        throw new InvalidOperationException(
                            "another partition, not made by this program, is in its place; remove that one by hand");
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

                    long now = storage.ReadLayout().Windows.Size;
                    if (now < original - InstallPlan.Mebibyte)
                    {
                        throw new InvalidOperationException(string.Format(CultureInfo.InvariantCulture,
                            "Windows has {0} of its {1} bytes back; something still lies behind it", now, original));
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

        // Copies what the unattended installer reported into the log (RBK-6).
        // Only informative, so nothing that goes wrong here stops the removal.
        private static void KeepInstallerResult(Guid partition, IStorageService storage, Action<string> log)
        {
            try
            {
                // Linux removes the partition once it is installed.
                if (storage.ReadLayout().Find(partition) == null)
                {
                    return;
                }

                string folder = Path.Combine(storage.Mount(partition), "linuxdeploy");
                try
                {
                    string result = Path.Combine(folder, "result.txt");
                    if (!File.Exists(result))
                    {
                        log("installer: it left no result, so it did not run or did not get to its end");
                        return;
                    }

                    foreach (string line in LastLines(result))
                    {
                        log("installer: " + line);
                    }

                    string output = Path.Combine(folder, "install.log");
                    if (File.Exists(output))
                    {
                        foreach (string line in LastLines(output))
                        {
                            log("installer| " + line);
                        }
                    }
                }
                finally
                {
                    storage.Unmount(partition);
                }
            }
            catch (Exception error)
            {
                log("installer: its result could not be read: " + error.Message);
            }
        }

        private static IEnumerable<string> LastLines(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                file.Seek(-Math.Min(file.Length, InstallerLogBytes), SeekOrigin.End);
                using (var reader = new StreamReader(file, Encoding.UTF8))
                {
                    string[] lines = reader.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    return lines.Skip(Math.Max(0, lines.Length - InstallerLogLines)).ToList();
                }
            }
        }
    }
}
