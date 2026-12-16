using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using LinuxDeploy.Engine.Hardware;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Interop;
using LinuxDeploy.Engine.Localization;
using LinuxDeploy.Engine.Profiles;
using LinuxDeploy.Engine.Serve;

namespace LinuxDeploy.Tests
{
    /// <summary>A made-up computer that notes what it was asked to do.</summary>
    internal sealed class FakeHost : SessionHost
    {
        private readonly TempFolder _folder;

        public FakeHost(TempFolder folder)
        {
            _folder = folder;
        }

        public InstallPlan Plan { get; private set; }

        public int Checks { get; private set; }

        public string[] Parts { get; set; } = { @"PCI\VEN_14C3&DEV_7925&CC_0280" };

        public override IList<HardwareDevice> Hardware()
        {
            return Parts?.Select(id => HardwareDevice.FromWindows("Part", null, new[] { id }, null)).ToList();
        }

        public bool WaitForCancel { get; set; }

        public bool Cancelled { get; private set; }

        public string JournalPath => _folder.File("journal.json");

        public override string ProgramsFile => _folder.File("programs.json");

        public override PreflightReport Check()
        {
            Checks++;
            return new PreflightReport
            {
                Firmware = FirmwareType.Uefi, SecureBoot = TriState.No, BitLocker = BitLockerState.Off,
                FastStartup = TriState.Yes, SystemDiskStyle = PartitionStyle.Gpt, OnAcPower = TriState.Yes, BatteryPercent = 90,
                SystemVolumeTotalBytes = 900UL << 30, SystemVolumeFreeBytes = 503UL << 30, EspSizeBytes = 100UL << 20,
            };
        }

        public override DeviceProfile FindProfile() => DeviceProfile.FindById("asus-rog-flow-z13-2025");

        public override string WifiName() => "home";

        public override Journal Journal() => new Journal(JournalPath);

        public override InstallResult Install(InstallPlan plan, IInstallReporter reporter, CancellationToken cancellation)
        {
            Plan = plan;
            reporter.StageChanged("download", StageState.Running);
            reporter.Progress("download", 0.5, "half");
            reporter.Log("tab\tand \"quotes\"\nand a second line");
            if (WaitForCancel)
            {
                Cancelled = cancellation.WaitHandle.WaitOne(10000);
                return new InstallResult { Outcome = InstallOutcome.Cancelled, Message = "stopped" };
            }

            return new InstallResult { Outcome = InstallOutcome.Completed };
        }

        public override InstallResult Undo(IInstallReporter reporter) => new InstallResult { Outcome = InstallOutcome.RolledBack };
    }

    public static class SessionTests
    {
        private const string Answers =
            "\"user\":\"hsp\",\"computer\":\"z13\",\"password\":\"hunter two\",\"confirm\":\"hunter two\",\"locale\":\"ko_KR\"," +
            "\"timezone\":\"Asia/Seoul\",\"keyboard\":\"kr\",\"desktop\":\"hyprland\",\"profile\":true,\"mirror\":\"auto\"," +
            "\"programs\":[\"browser/firefox\",\"ai/codex\"],\"linux\":200,\"filesystem\":\"ext4\",\"wifi\":true";

        public static void TheWindowLearnsAboutTheComputer()
        {
            IList<IDictionary<string, object>> answers = Talk(null, "{\"id\":1,\"do\":\"hello\",\"language\":\"ko\",\"window\":0}",
                "{\"id\":2,\"do\":\"check\"}", "{\"id\":3,\"do\":\"check\"}", "{\"id\":4,\"do\":\"programs\"}", "{\"id\":5,\"do\":\"wifi\"}");

            IDictionary<string, object> hello = Ok(answers, 1);
            Check.Equal("ko", hello["language"], "language");
            Check.Equal(true, hello["practice"], "practice mode unless unlocked");
            Check.Equal("ASUS ROG Flow Z13 (2025)", hello["profile"], "profile");
            Check.Equal(null, hello["pending"], "pending changes");

            IDictionary<string, object> check = Ok(answers, 2);
            Check.Equal(false, check["blocked"], "blocked");
            var disk = (IDictionary<string, object>)check["disk"];
            Check.Equal(480, disk["maximum"], "largest size leaves Windows its reserve");
            Check.Equal(200, disk["default"], "suggested size");

            var groups = ((System.Collections.IEnumerable)Ok(answers, 4)["groups"]).Cast<IDictionary<string, object>>().ToList();
            Check.Equal("웹 브라우저", groups[0]["name"], "texts in the chosen language");
            Check.Equal("home", Ok(answers, 5)["name"], "network");
        }

        public static void AListNextToTheProgramIsReadByItself()
        {
            foreach (bool good in new[] { true, false })
            {
                string name = good ? "vlc" : "vlc; reboot";
                using (TempFolder folder = Check.Folder())
                {
                    var host = new FakeHost(folder);
                    File.WriteAllText(host.ProgramsFile,
                        "{\"groups\":[{\"id\":\"media\",\"name\":\"Video\",\"programs\":[{\"id\":\"vlc\",\"name\":\"VLC\",\"packages\":[\"" + name + "\"]}]}]}");
                    var output = new StringWriter();
                    new Session(new StringReader("{\"id\":1,\"do\":\"programs\"}"), output, host).Run();
                    var answer = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(output.ToString());
                    var programs = (IDictionary<string, object>)answer["ok"];
                    Check.Equal(good ? 4 : 3, ((System.Collections.ICollection)programs["groups"]).Count, name + ": groups");
                    Check.Equal(good, programs["error"] == null, name + ": told");
                }
            }
        }

        public static void TheCheckTellsWhatWillWorkInLinux()
        {
            foreach (string language in new[] { "ko", "ja", "en" })
            {
                Check.Equal("confirmed 0", Ask(language, @"PCI\VEN_14C3&DEV_7925&CC_0280"), language + ": Wi-Fi of the model");
                Check.Equal("unknown 1", Ask(language, @"PCI\VEN_14E4&DEV_43A0&CC_0280"), language + ": no network");
                Check.Equal(" 0", Ask(language, null), language + ": Windows does not tell");
            }

            string Ask(string language, string part)
            {
                using (TempFolder folder = Check.Folder())
                {
                    var host = new FakeHost(folder) { Parts = part == null ? null : new[] { part } };
                    var output = new StringWriter();
                    new Session(new StringReader("{\"id\":1,\"do\":\"hello\",\"language\":\"" + language + "\"}\n{\"id\":2,\"do\":\"check\"}"), output, host).Run();
                    var answer = (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(output.ToString().Trim().Split('\n').Last());
                    var report = (IDictionary<string, object>)answer["ok"];
                    var rows = ((object[])report["hardware"]).Cast<IDictionary<string, object>>().ToList();
                    int warnings = ((object[])report["checks"]).Cast<IDictionary<string, object>>()
                        .Count(check => ((string)check["term"]).Contains("Ethernet"));
                    Check.True(!(bool)report["blocked"], "a missing network blocks");
                    return string.Join(",", rows.Select(row => row["status"])) + " " + warnings;
                }
            }
        }

        public static void TheComputerIsCheckedAgainOnlyWhenAsked()
        {
            FakeHost host = null;
            Talk(created => host = created, "{\"do\":\"check\"}", "{\"do\":\"check\"}", "{\"do\":\"check\",\"again\":true}");
            Check.Equal(2, host.Checks, "checks");
        }

        public static void AccountsAreJudgedHere()
        {
            IList<IDictionary<string, object>> answers = Talk(null,
                "{\"id\":1,\"do\":\"hello\",\"language\":\"en\"}",
                "{\"id\":2,\"do\":\"account\"," + Answers + "}",
                "{\"id\":3,\"do\":\"account\"," + Answers.Replace("\"hsp\"", "\"HSP\"") + "}",
                "{\"id\":4,\"do\":\"account\"," + Answers.Replace("\"hsp\"", "\"hsp\\n\"") + "}",
                "{\"id\":5,\"do\":\"account\"," + Answers.Replace("\"confirm\":\"hunter two\"", "\"confirm\":\"hunter\"") + "}");

            Check.True(Find(answers, 2).ContainsKey("ok"), "good answers");
            Check.Equal(L.T("Setup_Error_User"), Find(answers, 3)["error"], "upper case");
            Check.Equal(L.T("Setup_Error_User"), Find(answers, 4)["error"], "line break");
            Check.Equal(L.T("Setup_Error_Mismatch"), Find(answers, 5)["error"], "passwords differ");
        }

        public static void AnInstallationIsPlannedAndReported()
        {
            FakeHost host = null;
            IList<IDictionary<string, object>> answers = Talk(created => host = created,
                "{\"id\":1,\"do\":\"hello\",\"language\":\"en\"}", "{\"id\":2,\"do\":\"install\"," + Answers + "}");

            Check.Equal("hsp", host.Plan.UserName, "user");
            Check.True(host.Plan.PasswordHash.StartsWith("$6$", StringComparison.Ordinal), "hash");
            Check.Equal("firefox firefox-i18n-ko openai-codex git", string.Join(" ", host.Plan.ProgramPackages), "packages");
            Check.Equal("firefox", host.Plan.BrowserCommand, "browser");
            Check.Equal(200 * InstallPlan.Gibibyte, host.Plan.LinuxBytes, "size");
            Check.Equal("asus-rog-flow-z13-2025", host.Plan.DeviceProfile, "profile");
            Check.True(host.Plan.CopyWifi && host.Plan.TurnOffFastStartup, "flags");

            Check.Equal("running", Event(answers, "stage")["state"], "stage");
            Check.Equal("half", Event(answers, "progress")["detail"], "progress");
            Check.Equal("tab\tand \"quotes\"\nand a second line", Event(answers, "log")["line"], "log line");
            Check.Equal("completed", Event(answers, "result")["outcome"], "result");
        }

        public static void ClosingTheWindowStopsTheWork()
        {
            FakeHost host = null;
            Talk(created => { host = created; created.WaitForCancel = true; },
                "{\"id\":1,\"do\":\"hello\"}", "{\"id\":2,\"do\":\"install\"," + Answers + "}");
            Check.True(host.Cancelled, "the work went on without a window");
        }

        public static void ThePasswordIsNeverRepeated()
        {
            string said = null;
            Talk(null, text => said = text, "{\"id\":1,\"do\":\"hello\"}", "{\"id\":2,\"do\":\"review\"," + Answers + "}",
                "{\"id\":3,\"do\":\"install\"," + Answers + "}",
                "{\"id\":4,\"do\":\"install\"," + Answers.Replace("\"linux\":200", "\"linux\":\"x\"") + "}",
                "{\"id\":5,\"do\":\"nonsense\"," + Answers + "}", "{\"id\":6,\"do\":\"account\",\"password\":\"hunter two\"");
            Check.True(!said.Contains("hunter"), "the password came back: " + said);
            Check.True(!said.Contains("$6$"), "the hash came back");
        }

        public static void MistakesAreAnsweredAndTheSessionGoesOn()
        {
            IList<IDictionary<string, object>> answers = Talk(null, "not json", "[1]", "{\"id\":7,\"do\":\"unknown\"}", "{\"id\":8}",
                "{\"id\":9,\"do\":\"install\"}", "{\"id\":10,\"do\":\"wifi\"}");
            Check.Equal(5, answers.Count(answer => answer.ContainsKey("error")), "errors");
            Check.True(Find(answers, 10).ContainsKey("ok"), "the session ended");
        }

        public static void ChangesOfAnEarlierRunAreTold()
        {
            IList<IDictionary<string, object>> answers = Talk(
                host => File.WriteAllText(host.JournalPath,
                    "{\"kind\":\"fast-startup\",\"previous\":\"1\"}\n{\"kind\":\"shrink\",\"old-size\":\"107374182400\",\"new-size\":\"53687091200\"}\n"),
                "{\"id\":1,\"do\":\"hello\",\"language\":\"en\"}", "{\"id\":2,\"do\":\"undo\"}");

            var pending = (IDictionary<string, object>)Ok(answers, 1)["pending"];
            Check.Equal(L.T("Manage_Status_Partial"), pending["status"], "status");
            Check.Equal(2, ((System.Collections.ICollection)pending["changes"]).Count, "changes");
            Check.Equal("rolledback", Event(answers, "result")["outcome"], "removal");
        }

        private static IList<IDictionary<string, object>> Talk(Action<FakeHost> prepare, params string[] lines)
        {
            return Talk(prepare, null, lines);
        }

        private static IList<IDictionary<string, object>> Talk(Action<FakeHost> prepare, Action<string> hear, params string[] lines)
        {
            string language = Localizer.Instance.Language;
            try
            {
                using (TempFolder folder = Check.Folder())
                {
                    var host = new FakeHost(folder);
                    prepare?.Invoke(host);
                    var output = new StringWriter();
                    new Session(new StringReader(string.Join("\n", lines)), output, host).Run();
                    hear?.Invoke(output.ToString());
                    return output.ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(line => (IDictionary<string, object>)new JavaScriptSerializer().DeserializeObject(line))
                        .ToList();
                }
            }
            finally
            {
                Localizer.Instance.Language = language;
            }
        }

        private static IDictionary<string, object> Find(IList<IDictionary<string, object>> answers, int id)
        {
            return answers.Single(answer => answer.TryGetValue("id", out object value) && Equals(value, id));
        }

        private static IDictionary<string, object> Ok(IList<IDictionary<string, object>> answers, int id)
        {
            IDictionary<string, object> answer = Find(answers, id);
            Check.True(answer.ContainsKey("ok"), "answer " + id + ": " + (answer.ContainsKey("error") ? answer["error"] : "nothing"));
            return (IDictionary<string, object>)answer["ok"];
        }

        private static IDictionary<string, object> Event(IList<IDictionary<string, object>> answers, string name)
        {
            return answers.First(answer => answer.TryGetValue("event", out object value) && Equals(value, name));
        }
    }
}
