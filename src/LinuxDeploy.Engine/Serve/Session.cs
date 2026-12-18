using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using LinuxDeploy.Engine.Hardware;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Interop;
using LinuxDeploy.Engine.Localization;
using LinuxDeploy.Engine.Platform;
using LinuxDeploy.Engine.Preflight;
using LinuxDeploy.Engine.Profiles;
using LinuxDeploy.Engine.Programs;
using LinuxDeploy.Engine.Security;
using LinuxDeploy.Engine.Wizard;

namespace LinuxDeploy.Engine.Serve
{
    /// <summary>What a session needs from the computer; replaced in tests.</summary>
    public class SessionHost
    {
        public virtual PreflightReport Check() => NativeCore.RunPreflight();

        public virtual DeviceProfile FindProfile() => DeviceInfo.FindProfile();

        /// <summary>The parts of the computer, or null when Windows does not tell.</summary>
        public virtual IList<HardwareDevice> Hardware() => HardwareInventory.Read();

        /// <summary>A list of programs that is read without being asked for (docs/PROGRAMS.md).</summary>
        public virtual string ProgramsFile => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ProgramCatalog.FileName);

        /// <summary>Name of the Wi-Fi network in use, or null.</summary>
        public virtual string WifiName()
        {
            WifiNetwork network = new SystemSettings().ReadWifi(false);
            return network == null || network.Unsupported || string.IsNullOrEmpty(network.Name) ? null : network.Name;
        }

        public virtual Journal Journal() => new Journal(AppPaths.JournalFile);

        /// <summary>
        /// A practice run stays in this process; a real one is handed to an
        /// elevated copy of the program.
        /// </summary>
        public virtual InstallResult Install(InstallPlan plan, IInstallReporter reporter, CancellationToken cancellation)
        {
            if (!Safety.DryRun)
            {
                return ElevatedWorker.Launch(plan.ToLines(), reporter, cancellation);
            }

            using (var logging = new LoggingReporter(reporter, "dry-run"))
            {
                return InstallFactory.Run(plan, true, logging, cancellation);
            }
        }

        public virtual InstallResult Undo(IInstallReporter reporter)
        {
            if (!Safety.DryRun)
            {
                return ElevatedWorker.Launch(new[] { ElevatedWorker.RollbackRequest }, reporter, CancellationToken.None);
            }

            using (var logging = new LoggingReporter(reporter, "dry-run-remove"))
            {
                return InstallFactory.Undo(true, logging);
            }
        }

        public virtual void Restart() => new SystemSettings().Restart();

        public virtual void OpenLogs()
        {
            if (Directory.Exists(AppPaths.Logs))
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(AppPaths.Logs) { UseShellExecute = true });
            }
        }
    }

    /// <summary>
    /// Serves the window over standard input and output. Every message is
    /// one line of JSON. The window asks {"id": 1, "do": "check", ...} and
    /// gets {"id": 1, "ok": {...}} or {"id": 1, "error": "..."}; progress
    /// arrives in between as {"event": "stage", ...}. The window shows what
    /// it is told; every decision is made here. docs/ARCHITECTURE.md lists
    /// the requests.
    /// </summary>
    public sealed class Session
    {
        private static readonly Regex UserNamePattern = new Regex(@"\A[a-z][a-z0-9_-]{0,31}\z");
        private static readonly Regex ComputerNamePattern = new Regex(@"\A[A-Za-z0-9]([A-Za-z0-9-]{0,61}[A-Za-z0-9])?\z");

        private const double Gibibyte = 1024d * 1024d * 1024d;
        private const double Mebibyte = 1024d * 1024d;
        private const int DefaultLinuxGib = 200;
        private const int SizeStepGib = 5;

        private readonly TextReader _input;
        private readonly TextWriter _output;
        private readonly SessionHost _host;

        /// <summary>The language asked for on the command line, or null.</summary>
        private readonly string _language;
        private readonly ProgramCatalog _catalog = ProgramCatalog.BuiltIn();
        private readonly object _outputGate = new object();
        private readonly object _workGate = new object();

        private readonly string _programsError;

        private PreflightReport? _report;
        private HardwareResult _hardware;
        private CancellationTokenSource _cancellation;
        private Task _work;

        public Session(TextReader input, TextWriter output, SessionHost host, string language = null)
        {
            _input = input;
            _output = output;
            _host = host;
            _language = language;

            // A mistake in it is told with the list, not here: the window is
            // not listening yet.
            if (File.Exists(host.ProgramsFile))
            {
                _programsError = TryAdd(host.ProgramsFile);
            }
        }

        /// <summary>
        /// Answers until the window closes its end. Work that is under way
        /// then is cancelled and waited for, so nothing is left half done.
        /// </summary>
        public void Run()
        {
            string line;
            while ((line = _input.ReadLine()) != null)
            {
                Answer(line);
            }

            Task work;
            lock (_workGate)
            {
                _cancellation?.Cancel();
                work = _work;
            }

            work?.Wait();
        }

        private void Answer(string line)
        {
            object id = null;
            try
            {
                IDictionary<string, object> request = Parse(line);
                request.TryGetValue("id", out id);
                Send(new Dictionary<string, object> { ["id"] = id, ["ok"] = Do(Text(request, "do"), request) });
            }
            catch (RequestException error)
            {
                Send(new Dictionary<string, object> { ["id"] = id, ["error"] = error.Message });
            }
            catch (Exception error)
            {
                // Never the request itself: it can hold a password.
                Send(new Dictionary<string, object>
                {
                    ["id"] = id, ["error"] = L.T("Install_Error_Unexpected") + " " + error.GetType().Name + ": " + error.Message,
                });
            }
        }

        // What the parser says about a mistake repeats the line, and the line
        // can hold a password.
        private static IDictionary<string, object> Parse(string line)
        {
            object request = null;
            try
            {
                request = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(line);
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidOperationException)
            {
                // Told below.
            }

            return request as IDictionary<string, object> ?? throw new FormatException("A request must be a JSON object.");
        }

        private object Do(string name, IDictionary<string, object> request)
        {
            switch (name)
            {
                case "hello": return Hello(request);
                case "language": return SetLanguage(Text(request, "code"));
                case "check": return Check(Flag(request, "again"));
                case "pending": return Pending();
                case "account": return CheckAccount(request);
                case "programs": return Programs();
                case "add-programs": return AddPrograms(Text(request, "path"));
                case "wifi": return new Dictionary<string, object> { ["name"] = WifiName() };
                case "review": return Review(request);
                case "save-plan": return SavePlan(request);
                case "install": return Install(request);
                case "undo": return Start(reporter => _host.Undo(reporter));
                case "cancel":
                    lock (_workGate)
                    {
                        _cancellation?.Cancel();
                    }

                    return null;
                case "restart": _host.Restart(); return null;
                case "open-logs": _host.OpenLogs(); return null;
                default: throw new FormatException("Unknown request.");
            }
        }

        private object Hello(IDictionary<string, object> request)
        {
            string language = Text(request, "language");
            Localizer.Instance.Language = language ?? _language ?? Localizer.DetectLanguage();
            if (request.TryGetValue("window", out object window))
            {
                ElevatedWorker.Window = new IntPtr(Convert.ToInt64(window, CultureInfo.InvariantCulture));
            }

            string windows = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            string zone = TimeZoneInfo.Local.Id;
            DeviceProfile profile = _host.FindProfile();
            return new Dictionary<string, object>
            {
                ["version"] = NativeCore.Version,
                ["practice"] = Safety.DryRun,
                ["language"] = Localizer.Instance.Language,
                ["profile"] = profile?.Name,
                ["account"] = new Dictionary<string, object>
                {
                    ["user"] = Sanitize(Environment.UserName, "_-"),
                    ["computer"] = Sanitize(Environment.MachineName, "-"),
                    ["locale"] = windows == "ko" ? "ko_KR" : windows == "ja" ? "ja_JP" : "en_US",
                    ["keyboard"] = windows == "ko" ? "kr" : windows == "ja" ? "jp" : "us",
                    ["timezone"] = zone == "Korea Standard Time" ? "Asia/Seoul"
                        : zone == "Tokyo Standard Time" ? "Asia/Tokyo" : "UTC",
                },
                ["pending"] = Pending(),
            };
        }

        private static object SetLanguage(string code)
        {
            if (Localizer.Languages.All(option => option.Code != code))
            {
                throw new FormatException("Unknown language.");
            }

            Localizer.Instance.Language = code;
            return null;
        }

        private object Check(bool again)
        {
            if (again)
            {
                _report = null;
            }

            Inspect();

            PreflightReport report = _report.Value;
            List<PreflightCheck> checks = PreflightEvaluator.Evaluate(report).ToList();
            int passed = checks.Count(check => check.Status == CheckStatus.Pass);
            int blocked = checks.Count(check => check.Status == CheckStatus.Blocked);
            bool offline = _hardware != null && _hardware.NetworkMissing;
            int attention = checks.Count - passed + (offline ? 1 : 0);

            double free = report.SystemVolumeFreeBytes / Gibibyte;
            double available = free - WizardState.LinuxBootGib - WizardState.WindowsReserveGib;
            int maximum = Math.Max((int)(Math.Floor(available / SizeStepGib) * SizeStepGib), WizardState.MinimumLinuxGib);
            return new Dictionary<string, object>
            {
                ["title"] = L.T(blocked > 0 ? "Check_Title_Blocked" : attention > 0 ? "Check_Title_Usable" : "Check_Title_Ready"),
                ["subtitle"] = blocked > 0 ? L.F("Check_Sub_Blocked", blocked)
                    : attention > 0 ? L.F("Check_Sub_Usable", passed, attention) : L.F("Check_Sub_Ready", passed),
                ["blocked"] = blocked > 0,
                ["checks"] = checks.OrderByDescending(check => check.Status).Select(check => new Dictionary<string, object>
                {
                    ["name"] = check.Name, ["detail"] = check.Detail, ["help"] = check.Help, ["term"] = check.TermLine,
                    ["who"] = check.Responsibility, ["status"] = check.Status.ToString().ToLowerInvariant(),
                    ["handled"] = check.HandledAutomatically,
                }).Concat(offline ? new[] { OfflineWarning() } : new Dictionary<string, object>[0]).ToList(),
                ["hardware"] = HardwareRows(),
                ["disk"] = new Dictionary<string, object>
                {
                    ["windows"] = report.SystemVolumeTotalBytes / Gibibyte,
                    ["free"] = free,
                    ["esp"] = Math.Round(report.EspSizeBytes / Mebibyte),
                    ["boot"] = WizardState.LinuxBootGib,
                    ["reserve"] = WizardState.WindowsReserveGib,
                    ["minimum"] = WizardState.MinimumLinuxGib,
                    ["maximum"] = maximum,
                    ["default"] = Math.Min(DefaultLinuxGib, maximum),
                    ["step"] = SizeStepGib,
                },
            };
        }

        /// <summary>Changes of an earlier run that are still in place, or null.</summary>
        private object Pending()
        {
            Journal journal = _host.Journal();
            IList<JournalEntry> entries;
            try
            {
                entries = journal.Read();
            }
            catch (Exception)
            {
                // A journal that cannot be read still means something was changed.
                entries = journal.Exists ? new List<JournalEntry>() : null;
            }

            if (entries == null || (entries.Count == 0 && !journal.Exists))
            {
                return null;
            }

            // The boot entry is the last thing the setup writes.
            bool complete = entries.Any(entry => entry.Kind == JournalEntry.BootNext);
            return new Dictionary<string, object>
            {
                ["status"] = L.T(complete ? "Manage_Status_Pending" : "Manage_Status_Partial"),
                ["changes"] = JournalText.Describe(entries),
            };
        }

        private static object CheckAccount(IDictionary<string, object> request)
        {
            string password = Text(request, "password") ?? string.Empty;
            string problem = !UserNamePattern.IsMatch(Text(request, "user") ?? string.Empty) ? "Setup_Error_User"
                : !ComputerNamePattern.IsMatch(Text(request, "computer") ?? string.Empty) ? "Setup_Error_Host"
                : password.Length == 0 ? "Setup_Error_Password"
                : password != Text(request, "confirm") ? "Setup_Error_Mismatch"
                : null;
            if (problem != null)
            {
                throw new RequestException(L.T(problem));
            }

            return null;
        }

        private object Programs()
        {
            string language = Localizer.Instance.Language;
            return new Dictionary<string, object>
            {
                ["error"] = _programsError == null ? null : L.F("Programs_File_Error", _programsError),
                ["groups"] = _catalog.Groups.Select(group => new Dictionary<string, object>
                {
                    ["name"] = ProgramCatalog.TextIn(group.Name, language),
                    ["about"] = ProgramCatalog.TextIn(group.About, language),
                    ["programs"] = group.Programs.Select(program => new Dictionary<string, object>
                    {
                        ["id"] = group.Id + "/" + program.Id, ["name"] = program.Name,
                        ["about"] = ProgramCatalog.TextIn(program.About, language),
                        ["selected"] = program.Selected, ["needsDesktop"] = program.NeedsDesktop,
                    }).ToList(),
                }).ToList(),
            };
        }

        private object AddPrograms(string path)
        {
            string error = TryAdd(path);
            return error == null ? Programs() : throw new RequestException(L.F("Programs_File_Error", error));
        }

        // Returns what is wrong with the file, or null when it was added.
        private string TryAdd(string path)
        {
            try
            {
                _catalog.AddFile(path);
                return null;
            }
            catch (Exception error) when (error is InvalidDataException || error is IOException
                || error is UnauthorizedAccessException || error is ArgumentException)
            {
                return error.Message;
            }
        }

        private string WifiName()
        {
            try
            {
                return _host.WifiName();
            }
            catch (Exception)
            {
                return null;
            }
        }

        private object Review(IDictionary<string, object> request)
        {
            WizardState state = State(request, false);
            return new Dictionary<string, object>
            {
                ["choices"] = ReviewText.Choices(state).Select(row => new[] { row.Key, row.Value }).ToList(),
                ["changes"] = ReviewText.Changes(state).ToList(),
            };
        }

        private object SavePlan(IDictionary<string, object> request)
        {
            WizardState state = State(request, false);
            try
            {
                File.WriteAllText(Text(request, "path"), ReviewText.Plan(state), new UTF8Encoding(true));
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                throw new RequestException(error.Message);
            }

            return null;
        }

        private object Install(IDictionary<string, object> request)
        {
            CheckAccount(request);
            InstallPlan plan = PlanBuilder.Build(State(request, true));
            return Start(reporter => _host.Install(plan, reporter, _cancellation.Token));
        }

        // Runs the work on another thread; its end is told as an event.
        private object Start(Func<IInstallReporter, InstallResult> work)
        {
            lock (_workGate)
            {
                if (_cancellation != null)
                {
                    throw new RequestException(L.T("Install_Busy"));
                }

                _cancellation = new CancellationTokenSource();
                _work = Task.Run(() =>
                {
                    var reporter = new EventReporter(this);
                    InstallResult result;
                    try
                    {
                        result = work(reporter);
                    }
                    catch (Exception error)
                    {
                        reporter.Log("unexpected: " + error);
                        result = new InstallResult
                        {
                            Outcome = InstallOutcome.Failed, Message = L.T("Install_Error_Unexpected") + " " + error.Message,
                        };
                    }

                    lock (_workGate)
                    {
                        _cancellation.Dispose();
                        _cancellation = null;
                    }

                    Send(new Dictionary<string, object>
                    {
                        ["event"] = "result", ["outcome"] = result.Outcome.ToString().ToLowerInvariant(), ["message"] = result.Message,
                    });
                });
            }

            return null;
        }

        // Reads the computer once. The disks and the parts take about the same
        // time, so they are read at the same time.
        private void Inspect()
        {
            if (_report != null)
            {
                return;
            }

            Task<HardwareResult> hardware = Task.Run(() =>
            {
                IList<HardwareDevice> devices = _host.Hardware();
                return devices == null ? null : HardwareRules.BuiltIn.Evaluate(devices, _host.FindProfile()?.Confirmed);
            });
            PreflightReport report = _host.Check();
            _hardware = hardware.GetAwaiter().GetResult();
            _report = report;
        }

        private IList<Dictionary<string, object>> HardwareRows()
        {
            // A computer has several sound devices; one line is enough for them.
            return (_hardware?.Parts ?? new HardwarePart[0])
                .GroupBy(part => part.Kind == "sound" ? part.Kind + part.Expectation : part.Kind + part.Device.Id)
                .Select(parts => parts.First())
                .Select(part => new Dictionary<string, object>
                {
                    ["kind"] = L.T("Hardware_Kind_" + part.Kind),
                    ["name"] = part.Kind == "sound" ? string.Empty : part.Device.Name,
                    ["note"] = part.Rule.Note == null ? string.Empty : L.T("Hardware_Note_" + part.Rule.Note),
                    ["text"] = L.T("Hardware_" + part.Expectation),
                    ["status"] = part.Expectation.ToString().ToLowerInvariant(),
                }).ToList();
        }

        private static Dictionary<string, object> OfflineWarning()
        {
            return new Dictionary<string, object>
            {
                ["name"] = L.T("Hardware_Offline"), ["detail"] = L.T("Hardware_Offline_Detail"), ["help"] = L.T("Hardware_Offline_Help"),
                ["term"] = L.F("Check_Term", "Wi-Fi, Ethernet"), ["who"] = L.T("Check_Who_You"), ["status"] = "warning", ["handled"] = false,
            };
        }

        // The answers of the pages, turned into what the rest of the program
        // works with.
        private WizardState State(IDictionary<string, object> request, bool withPassword)
        {
            Inspect();

            string desktop = Text(request, "desktop");
            List<string> chosen = Texts(request, "programs");
            DeviceProfile profile = Flag(request, "profile") ? _host.FindProfile() : null;
            var programs = _catalog.Groups
                .SelectMany(group => group.Programs.Select(program => new { Group = group.Id, Program = program }))
                .Where(item => chosen.Contains(item.Group + "/" + item.Program.Id))
                .Where(item => desktop != "none" || !item.Program.NeedsDesktop)
                .ToList();
            return new WizardState
            {
                Report = _report.Value,
                Mirror = Text(request, "mirror"),
                UserName = Text(request, "user"),
                ComputerName = Text(request, "computer"),
                PasswordHash = withPassword ? Sha512Crypt.Hash(Text(request, "password")) : null,
                Language = Text(request, "locale"),
                TimeZone = Text(request, "timezone"),
                Keyboard = Text(request, "keyboard"),
                Desktop = desktop,
                DeviceProfile = profile?.Name,
                DeviceProfileId = profile?.Id,
                HardwarePackages = _hardware?.Packages(desktop != "none") ?? new List<string>(),
                Programs = programs.Select(item => item.Program).ToList(),
                Browser = programs.FirstOrDefault(item => item.Group == ProgramCatalog.BrowserGroup)?.Program,
                LinuxSizeGib = (int)Math.Round(Number(request, "linux")),
                FileSystem = Text(request, "filesystem"),
                CopyWifi = Flag(request, "wifi"),
                WifiName = Flag(request, "wifi") ? WifiName() : null,
            };
        }

        // Reduces a Windows name to characters valid in a Linux user or host name.
        private static string Sanitize(string value, string allowedSymbols)
        {
            string cleaned = new string(value.ToLowerInvariant()
                .Where(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || allowedSymbols.IndexOf(c) >= 0)
                .ToArray());
            return cleaned.Trim('-', '_');
        }

        private static string Text(IDictionary<string, object> request, string key)
        {
            return request.TryGetValue(key, out object value) ? value as string : null;
        }

        private static bool Flag(IDictionary<string, object> request, string key)
        {
            return request.TryGetValue(key, out object value) && value is bool flag && flag;
        }

        private static double Number(IDictionary<string, object> request, string key)
        {
            return request.TryGetValue(key, out object value) && value != null
                ? Convert.ToDouble(value, CultureInfo.InvariantCulture)
                : throw new FormatException("\"" + key + "\" is missing.");
        }

        private static List<string> Texts(IDictionary<string, object> request, string key)
        {
            return request.TryGetValue(key, out object value) && value is IEnumerable items && !(value is string)
                ? items.OfType<string>().ToList()
                : new List<string>();
        }

        private void Send(IDictionary<string, object> message)
        {
            string line = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(message);
            lock (_outputGate)
            {
                try
                {
                    _output.WriteLine(line);
                    _output.Flush();
                }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException)
                {
                    // The window is gone; there is nobody left to tell.
                }
            }
        }

        /// <summary>A refusal with a text for the user, already in their language.</summary>
        private sealed class RequestException : Exception
        {
            public RequestException(string message)
                : base(message)
            {
            }
        }

        private sealed class EventReporter : IInstallReporter
        {
            private readonly Session _session;

            public EventReporter(Session session)
            {
                _session = session;
            }

            public void StageChanged(string stageId, StageState state)
            {
                _session.Send(new Dictionary<string, object>
                {
                    ["event"] = "stage", ["stage"] = stageId, ["state"] = state.ToString().ToLowerInvariant(),
                });
            }

            public void Progress(string stageId, double fraction, string detail)
            {
                _session.Send(new Dictionary<string, object>
                {
                    ["event"] = "progress", ["stage"] = stageId, ["fraction"] = fraction, ["detail"] = detail,
                });
            }

            public void Log(string line)
            {
                _session.Send(new Dictionary<string, object> { ["event"] = "log", ["line"] = line });
            }
        }
    }
}
