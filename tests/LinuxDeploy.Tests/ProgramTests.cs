using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Programs;
using LinuxDeploy.Engine.Providers;
using LinuxDeploy.Engine.Providers.Arch;

namespace LinuxDeploy.Tests
{
    public static class ProgramTests
    {
        public static void TheBuiltInListIsComplete()
        {
            ProgramCatalog catalog = ProgramCatalog.BuiltIn();

            Check.Equal("browser,ai,editor", string.Join(",", catalog.Groups.Select(group => group.Id)), "groups");
            foreach (ProgramEntry program in catalog.Groups.SelectMany(group => group.Programs))
            {
                Check.Equal("en,ja,ko", string.Join(",", program.About.Keys.OrderBy(key => key, StringComparer.Ordinal)),
                    program.Id + ": languages");
            }

            ProgramGroup browsers = catalog.Groups[0];
            Check.True(browsers.Programs.All(program => program.Command != null && program.DesktopFile != null && program.NeedsDesktop),
                "a browser without its command or menu entry");
            Check.Equal("firefox", string.Join(",", catalog.Groups.SelectMany(group => group.Programs)
                .Where(program => program.Selected).Select(program => program.Id)), "ticked from the start");
        }

        public static void AFileAddsAndReplacesPrograms()
        {
            ProgramCatalog catalog = ProgramCatalog.BuiltIn();
            int browsers = catalog.Groups[0].Programs.Count;

            catalog.Add("{\"groups\":[" +
                "{\"id\":\"browser\",\"programs\":[{\"id\":\"qutebrowser\",\"name\":\"qutebrowser\",\"packages\":[\"qutebrowser\"]}," +
                "{\"id\":\"firefox\",\"name\":\"My Firefox\",\"packages\":[\"firefox\"]}]}," +
                "{\"id\":\"media\",\"name\":\"Video\",\"programs\":[{\"id\":\"vlc\",\"name\":\"VLC\",\"packages\":[\"vlc\"]}]}]}");

            Check.Equal(browsers + 1, catalog.Groups[0].Programs.Count, "browsers");
            Check.Equal("My Firefox", catalog.Groups[0].Programs[0].Name, "replaced");
            Check.Equal("Video", ProgramCatalog.TextIn(catalog.Groups.Last().Name, "ko"), "one text for every language");
        }

        public static void TheExampleInTheDocumentationWorks()
        {
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            while (folder != null && !File.Exists(Path.Combine(folder, "docs", "PROGRAMS.md")))
            {
                folder = Path.GetDirectoryName(folder);
            }

            string text = File.ReadAllText(Path.Combine(folder, "docs", "PROGRAMS.md"));
            ProgramCatalog catalog = ProgramCatalog.BuiltIn();
            catalog.Add(Regex.Match(text, "```json(.*?)```", RegexOptions.Singleline).Groups[1].Value);
            Check.Equal("media", catalog.Groups.Last().Id, "new group");
        }

        public static void AFileWithAMistakeChangesNothing()
        {
            const string Program = "{\"groups\":[{\"id\":\"browser\",\"programs\":[{\"id\":\"x\",\"name\":\"X\",\"packages\":[PACKAGES]EXTRA}]}]}";
            string[] files =
            {
                "not json",
                "[]",
                "{}",
                Program.Replace("PACKAGES", "\"good; reboot\"").Replace("EXTRA", string.Empty),
                Program.Replace("PACKAGES", "\"--config=/tmp/x\"").Replace("EXTRA", string.Empty),
                Program.Replace("PACKAGES", "\"good\\n\"").Replace("EXTRA", string.Empty),
                Program.Replace("PACKAGES", string.Empty).Replace("EXTRA", string.Empty),
                Program.Replace("PACKAGES", "\"good\"").Replace("EXTRA", ",\"command\":\"a b\""),
                Program.Replace("PACKAGES", "\"good\"").Replace("EXTRA", ",\"installer\":\"https://example.org/install.sh\""),
                "{\"groups\":[{\"id\":\"browser\",\"programs\":[{\"id\":\"x\",\"name\":\"X\",\"packages\":[\"x\"]}]},{\"id\":\"new\",\"programs\":[]}]}",
            };

            foreach (string file in files)
            {
                ProgramCatalog catalog = ProgramCatalog.BuiltIn();
                Check.Throws<InvalidDataException>(() => catalog.Add(file), file);
                Check.Equal(4, catalog.Groups[0].Programs.Count, "programs after: " + file);
            }
        }

        public static void TheChoiceReachesTheInstaller()
        {
            ProgramCatalog catalog = ProgramCatalog.BuiltIn();
            StagingRequest request = Samples.Request();
            ProgramEntry[] chosen = catalog.Groups.SelectMany(group => group.Programs)
                .Where(program => program.Id == "firefox" || program.Id == "claude-code" || program.Id == "codex").ToArray();
            PlanBuilder.AddPrograms(request.Plan, chosen, chosen[0]);
            request.Plan = InstallPlan.FromLines(request.Plan.ToLines());

            string config = ArchProvider.BuildConfig(request);

            Check.True(config.Contains("LD_PROGRAMS='firefox firefox-i18n-ko git ripgrep openai-codex'\n"), "packages: " + config);
            Check.True(config.Contains("LD_INSTALLERS='https://claude.ai/install.sh'\n"), "install script");
            Check.True(config.Contains("LD_BROWSER='firefox'\nLD_BROWSER_FILE='firefox.desktop'\n"), "browser");

            request.Plan.ProgramInstallers = new[] { "https://example.org/install.sh" };
            Check.Throws<InvalidOperationException>(() => ArchProvider.BuildConfig(request), "unknown install script");
            request.Plan.ProgramInstallers = new string[0];
            request.Plan.ProgramPackages = new[] { "x;reboot" };
            Check.Throws<InvalidOperationException>(() => ArchProvider.BuildConfig(request), "package name");
        }

        public static void TheInstallerSetsThemUp()
        {
            StagingRequest request = Samples.Request();
            request.Plan.Desktop = "hyprland";
            request.Plan.ProgramPackages = new[] { "chromium", "openai-codex" };
            request.Plan.ProgramInstallers = new[] { "https://claude.ai/install.sh" };
            request.Plan.BrowserCommand = "chromium";
            request.Plan.BrowserFile = "chromium.desktop";
            using (ScriptSandbox box = ScriptRunTests.Open(request))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);
                Check.True(box.Read("target/etc/skel/.config/hypr/hyprland.lua").Contains("local browser  = \"chromium\"\n"), "shortcut");
                Check.True(box.Read("target/etc/skel/.config/mimeapps.list").Contains("x-scheme-handler/https=chromium.desktop\n"), "links");

                int user = box.Calls.ToList().FindIndex(call => call.Contains(" useradd "));
                int packages = box.Calls.ToList().FindIndex(call => call.Contains("pacman -S --noconfirm --needed chromium openai-codex"));
                int script = box.Calls.ToList().FindIndex(call => call.Contains(" su -l hsp -c ") && call.Contains("https://claude.ai/install.sh"));
                int register = box.IndexOf("efibootmgr --create");
                Check.True(user >= 0 && packages > user && script > packages && register > script,
                    "order:\n" + string.Join("\n", box.Calls));
            }
        }

        public static void WithoutProgramsNothingExtraIsInstalled()
        {
            using (ScriptSandbox box = ScriptRunTests.Open(Samples.Request()))
            {
                if (box == null)
                {
                    return;
                }

                box.Run();
                Check.Equal(0, box.ExitCode, "exit code: " + box.Output);
                Check.True(!box.Calls.Any(call => call.Contains("pacman -S ") || call.Contains(" su -l ")), "extra programs");
                Check.True(box.Read("target/etc/skel/.config/mimeapps.list") == null, "default browser");
            }
        }
    }
}
