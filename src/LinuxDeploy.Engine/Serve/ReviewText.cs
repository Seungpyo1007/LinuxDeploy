using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Interop;
using LinuxDeploy.Engine.Localization;
using LinuxDeploy.Engine.Wizard;

namespace LinuxDeploy.Engine.Serve
{
    /// <summary>The plan in the user's words (REV-1 to REV-3).</summary>
    public static class ReviewText
    {
        private const double Gibibyte = 1024d * 1024d * 1024d;

        public static IList<KeyValuePair<string, string>> Choices(WizardState state)
        {
            return new[]
            {
                Row("Row_Distribution", state.Distribution),
                Row("Row_Mirror", L.T("Mirror_" + state.Mirror)),
                Row("Row_Desktop", L.T("Desktop_" + state.Desktop)),
                Row("Row_Programs", state.Programs.Count == 0
                    ? L.T("Review_None") : string.Join(", ", state.Programs.Select(program => program.Name))),
                Row("Row_User", state.UserName),
                Row("Row_ComputerName", state.ComputerName),
                Row("Row_Region", L.F("Review_Region",
                    L.T("Lang_" + state.Language), state.TimeZone, L.T("Kbd_" + state.Keyboard))),
                Row("Row_LinuxSize", L.F("Review_Size", state.LinuxSizeGib, state.FileSystem,
                    L.T(state.Encrypt ? "Review_Encrypted" : "Review_NotEncrypted"))),
                Row("Row_Drivers", state.HardwarePackages.Count == 0
                    ? L.T("Review_None") : string.Join(", ", state.HardwarePackages)),
                Row("Row_Profile", state.DeviceProfile ?? L.T("Review_None")),
            };
        }

        public static IEnumerable<string> Changes(WizardState state)
        {
            int boot = state.NeedsLinuxBootPartition ? WizardState.LinuxBootGib : 0;
            double before = state.Report.SystemVolumeTotalBytes / Gibibyte;
            double after = before - boot - state.LinuxSizeGib;

            if (state.Report.FastStartup == TriState.Yes)
            {
                yield return L.T("Change_FastStartup");
            }

            yield return L.F("Change_Shrink", Format(before), Format(after));
            yield return boot > 0 ? L.F("Change_Partitions_Boot", boot) : L.T("Change_Partitions");
            yield return L.T("Change_BootEntry");
            yield return L.T("Change_Restart");
        }

        /// <summary>The plan as a text file. Holds no password and no network key.</summary>
        public static string Plan(WizardState state)
        {
            var text = new StringBuilder();
            text.AppendLine("LinuxDeploy " + NativeCore.Version);
            text.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            text.AppendLine();
            text.AppendLine(L.T("Review_Choices"));
            foreach (KeyValuePair<string, string> row in Choices(state))
            {
                text.AppendLine("  " + row.Key + ": " + row.Value);
            }

            text.AppendLine();
            text.AppendLine(L.T("Review_Changes"));
            int number = 1;
            foreach (string change in Changes(state))
            {
                text.AppendLine("  " + number++ + ". " + change);
            }

            if (state.WifiName != null)
            {
                text.AppendLine();
                text.AppendLine(L.F("Review_SavePlan_Wifi", state.WifiName));
            }

            return text.ToString();
        }

        private static KeyValuePair<string, string> Row(string key, string value)
        {
            return new KeyValuePair<string, string>(L.T(key), value);
        }

        private static string Format(double gibibytes)
        {
            return gibibytes.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>What the journal records, in the user's words.</summary>
    public static class JournalText
    {
        public static IList<string> Describe(IEnumerable<JournalEntry> entries)
        {
            string Gib(string bytes)
            {
                long.TryParse(bytes, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value);
                return (value / (double)InstallPlan.Gibibyte).ToString("0.#", CultureInfo.InvariantCulture);
            }

            var lines = new List<string>();
            foreach (JournalEntry entry in entries)
            {
                switch (entry.Kind)
                {
                    case JournalEntry.FastStartup:
                        lines.Add(L.T("Manage_Change_FastStartup"));
                        break;
                    case JournalEntry.Shrink:
                        lines.Add(L.F("Manage_Change_Shrink", Gib(entry["old-size"]), Gib(entry["new-size"])));
                        break;
                    case JournalEntry.Partition:
                        string role = entry["role"];
                        if (role == "boot" || role == "root" || role == "staging")
                        {
                            lines.Add(L.F("Manage_Change_Partition_" + role, Gib(entry["size"])));
                        }

                        break;
                    case JournalEntry.BootEntry:
                        lines.Add(L.T("Manage_Change_BootEntry"));
                        break;
                }
            }

            return lines;
        }
    }
}
