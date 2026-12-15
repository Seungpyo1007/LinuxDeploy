using System;
using System.Diagnostics.Eventing.Reader;
using LinuxDeploy.Engine.Localization;

namespace LinuxDeploy.Engine.Platform
{
    /// <summary>
    /// Which file keeps Windows from becoming smaller. Windows names it in
    /// the application log every time it works out how far a volume shrinks.
    /// </summary>
    public static class UnmovableFile
    {
        private const string Query =
            "*[System[Provider[@Name='Microsoft-Windows-Defrag'] and (EventID=259)"
            + " and TimeCreated[timediff(@SystemTime) <= 600000]]]";

        private const int VolumeField = 0;
        private const int FileField = 2;

        /// <summary>The file named last for this drive, or null when there is none or the log cannot be read.</summary>
        public static string Find(char driveLetter, Action<string> log)
        {
            try
            {
                var query = new EventLogQuery("Application", PathType.LogName, Query) { ReverseDirection = true };
                using (var reader = new EventLogReader(query))
                {
                    EventRecord record;
                    while ((record = reader.ReadEvent()) != null)
                    {
                        using (record)
                        {
                            if (record.Properties.Count > FileField
                                && Convert.ToString(record.Properties[VolumeField].Value).Contains(driveLetter + ":"))
                            {
                                return Convert.ToString(record.Properties[FileField].Value);
                            }
                        }
                    }
                }
            }
            catch (Exception error)
            {
                log("the file in the way could not be looked up: " + error.Message);
            }

            return null;
        }

        /// <summary>What the user can do about it, or null when nothing is known.</summary>
        public static string Advice(string file)
        {
            if (string.IsNullOrEmpty(file))
            {
                return null;
            }

            // Deleted while a program still had it open. It is gone for good
            // once that program ends, which a restart makes sure of.
            if (file.StartsWith(@"\$Extend\$Deleted\", StringComparison.OrdinalIgnoreCase))
            {
                return L.T("Install_Shrink_Restart");
            }

            // Where Windows keeps volume snapshots, such as those of
            // point-in-time restore, which takes one a day and keeps it for
            // 72 hours. Deleting them is for the user to decide, so the
            // program only says how they go away.
            return file.StartsWith(@"\System Volume Information\{", StringComparison.OrdinalIgnoreCase)
                ? L.T("Install_Shrink_RestorePoint")
                : L.F("Install_Shrink_File", file);
        }
    }
}