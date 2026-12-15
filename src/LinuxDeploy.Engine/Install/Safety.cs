using System;
using System.Collections.Generic;
using System.IO;

namespace LinuxDeploy.Engine.Install
{
    /// <summary>
    /// The lock on real changes. Until the write path has been exercised in
    /// a virtual machine (SAF-2), every run is a dry run unless the program
    /// was started with <see cref="UnlockOption"/>.
    /// </summary>
    public static class Safety
    {
        public const string UnlockOption = "--unlock-disk-writes";
        public const string DryRunOption = "--dry-run";

        public static bool WritesUnlocked { get; private set; }

        /// <summary>True when changes are logged instead of made.</summary>
        public static bool DryRun => !WritesUnlocked;

        /// <summary>Reads and removes the two options from the arguments.</summary>
        public static void Configure(IList<string> args)
        {
            bool unlock = args.Remove(UnlockOption);
            bool dryRun = args.Remove(DryRunOption);

            // Asking for a dry run always wins.
            WritesUnlocked = unlock && !dryRun;
        }
    }

    /// <summary>Where the program keeps its files.</summary>
    public static class AppPaths
    {
        public static string Root { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LinuxDeploy");

        /// <summary>Downloaded installer images.</summary>
        public static string Cache => Path.Combine(Root, "cache");

        public static string Logs => Path.Combine(Root, "logs");

        /// <summary>Empty folders partitions are mounted on while files are copied.</summary>
        public static string Mounts => Path.Combine(Root, "mnt");

        /// <summary>Journal of real changes. Its presence switches the program to the manage view.</summary>
        public static string JournalFile => Path.Combine(Root, "journal.json");

        /// <summary>Everything a dry run produces, kept apart from real state.</summary>
        public static string DryRunRoot => Path.Combine(Root, "dry-run");

        public static string DryRunJournalFile => Path.Combine(DryRunRoot, "journal.json");

        public static string DryRunStaging => Path.Combine(DryRunRoot, "staging");
    }
}
