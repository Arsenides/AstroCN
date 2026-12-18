using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace MelvorModLoader.Tests
{
    /// <summary>
    /// Tests the Mac scripts (Install.sh, Uninstall.sh, Package.sh, Install-Release.sh, Tests/Launch.sh) on temp game
    /// folders. Tests that build use clones of the real game's data folders and are skipped when the game is
    /// absent.
    /// </summary>
    public sealed class MacScriptsTests : IDisposable
    {
        readonly string _root = Path.Combine(Path.GetTempPath(), "LoaderTests-" + Guid.NewGuid().ToString("N"));
        readonly string _game;
        // What the scripts get as MI2_GAME_DIR: the temp game folder unless a test spells it another way.
        string _mi2GameDir;
        // What Install-Release.sh gets as ASTROLABE_RELEASE_API: unset (GitHub) unless a test points it at a release file.
        string? _releaseApi;
        // What Tests/Launch.sh gets as MI2_LAUNCH_TIMEOUT, in seconds: short, as the stand-in game writes its log at once.
        string _launchTimeout = "10";
        // What Tests/Launch.sh gets as MI2_LAUNCH: a stand-in game when a test makes one, else nothing that opens, so a
        // test never starts the real game through Steam.
        string _launch;
        readonly string _resources;
        readonly string _overrideCfg;

        public MacScriptsTests()
        {
            _game = Path.Combine(_root, "Melvor Idle 2");
            _mi2GameDir = _game;
            _launch = Path.Combine(_root, "Nothing to open.app");
            _resources = Path.Combine(_game, "Melvor2.app", "Contents", "Resources");
            _overrideCfg = Path.Combine(_game, "Melvor2.app", "Contents", "MacOS", "override.cfg");
            Directory.CreateDirectory(_resources);
            Directory.CreateDirectory(Path.GetDirectoryName(_overrideCfg)!);
        }

        public void Dispose()
        {
            // Stand-in games that are still running; each one's command line is a path in _root.
            Tool(allowFailure: true, "/usr/bin/pkill", "-f", _root);
            Directory.Delete(_root, recursive: true);
        }

        // Install-Release.sh runs piped into bash, so it can't source a shared file: these blocks are copies by design.
        [Fact]
        public void The_scripts_that_check_for_a_running_game_check_the_same_way()
        {
            Assert.Equal(Block("Install.sh", "game_running() {"), Block("Install-Release.sh", "game_running() {"));
            Assert.Equal(Block("Install.sh", "game_running() {"), Block("Tests/Launch.sh", "game_running() {"));
            Assert.Equal(Block("Install.sh", "game_running() {"), Block("Uninstall.sh", "game_running() {"));
        }

        // The same reason: Install-Release.sh can't source the block Install.sh and Uninstall.sh use.
        [Fact]
        public void The_scripts_that_sign_the_game_again_do_it_the_same_way()
        {
            Assert.Equal(Block("Install.sh", "sign_game_again() {"), Block("Install-Release.sh", "sign_game_again() {"));
            Assert.Equal(Block("Install.sh", "sign_game_again() {"), Block("Uninstall.sh", "sign_game_again() {"));
        }

        [Fact]
        public void Every_mac_script_defaults_to_the_same_game_folder()
        {
            string[] scripts = { "Install.sh", "Uninstall.sh", "Package.sh", "Install-Release.sh", "Tests/Launch.sh" };
            var defaults = scripts.Select(script =>
                Regex.Match(File.ReadAllText(Path.Combine(Repo.Root(), script)), @"\$\{MI2_GAME_DIR:-([^}]+)\}").Groups[1].Value).ToArray();

            Assert.All(defaults, d => Assert.Equal("$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2", d));
        }

        // The lines of a script from the one starting with start through the next line that is only "}".
        static string Block(string script, string start)
        {
            string[] lines = File.ReadAllLines(Path.Combine(Repo.Root(), script));
            int from = Array.FindIndex(lines, line => line.StartsWith(start, StringComparison.Ordinal));
            Assert.True(from >= 0, script + " has no " + start);
            int to = Array.FindIndex(lines, from, line => line == "}");
            return string.Join("\n", lines[from..(to + 1)]);
        }

        [MacFact]
        public void Uninstall_removes_override_cfg_and_every_loader_folder_and_keeps_the_mods()
        {
            SignedGame();
            File.WriteAllText(_overrideCfg, "[dotnet]\n\nproject/assembly_name=\"MelvorModLoader\"\n");
            Directory.CreateDirectory(Path.Combine(_resources, "data_MelvorModLoader_macos_arm64"));
            Directory.CreateDirectory(Path.Combine(_resources, "data_MelvorModLoader_macos_x86_64"));
            string mod = Path.Combine(_game, "mods", "Anchor", "Anchor.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(mod)!);
            File.WriteAllText(mod, "");

            (int exitCode, string output) = Run("Uninstall.sh");

            Assert.True(exitCode == 0, output);
            Assert.False(File.Exists(_overrideCfg));
            Assert.False(Directory.Exists(Path.Combine(_resources, "data_MelvorModLoader_macos_arm64")));
            Assert.False(Directory.Exists(Path.Combine(_resources, "data_MelvorModLoader_macos_x86_64")));
            Assert.True(File.Exists(mod));
            Assert.Contains("Loader removed", output);
        }

        // Taking the loader's files out breaks the seal of a game signed with them in, as adding them broke the game's own.
        [MacFact]
        public void Uninstall_signs_the_game_again_so_macos_opens_it_without_the_loader()
        {
            string entitlements = SignedGame();
            Directory.CreateDirectory(Path.Combine(_resources, "data_MelvorModLoader_macos_arm64"));
            File.WriteAllText(Path.Combine(_resources, "data_MelvorModLoader_macos_arm64", "MelvorModLoader.dll"), "loader");
            File.WriteAllText(_overrideCfg, "[dotnet]\n");
            Tool("/usr/bin/codesign", "--force", "--deep", "--sign", "-", "--preserve-metadata=entitlements,flags,runtime", App);

            (int exitCode, string output) = Run("Uninstall.sh");

            Assert.True(exitCode == 0, output);
            AssertSignedAgain(entitlements, output);
        }

        [MacFact]
        public void Uninstall_stops_while_the_game_is_running()
        {
            File.WriteAllText(_overrideCfg, "[dotnet]\n");
            Directory.CreateDirectory(Path.Combine(_resources, "data_MelvorModLoader_macos_arm64"));
            using Process game = StartFakeGame(Path.Combine(_game, "Melvor2.app", "Contents", "MacOS", "Melvor2"));
            try
            {
                (int exitCode, string output) = Run("Uninstall.sh");

                Assert.NotEqual(0, exitCode);
                Assert.Contains("Close Melvor Idle 2 first.", output);
                Assert.True(File.Exists(_overrideCfg));
                Assert.True(Directory.Exists(Path.Combine(_resources, "data_MelvorModLoader_macos_arm64")));
                Assert.DoesNotContain("Loader removed", output);
            }
            finally
            {
                game.Kill();
                game.WaitForExit();
            }
        }

        [MacFact]
        public void Uninstall_stops_when_the_game_folder_has_no_melvor2_app()
        {
            Directory.Delete(Path.Combine(_game, "Melvor2.app"), recursive: true);

            (int exitCode, string output) = Run("Uninstall.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Melvor2.app was not found in \"" + _game + "\"", output);
            Assert.DoesNotContain("Loader removed", output);
        }

        [MacFact]
        public void Install_stops_when_the_game_folder_has_no_melvor2_app()
        {
            Directory.Delete(Path.Combine(_game, "Melvor2.app"), recursive: true);

            (int exitCode, string output) = Run("Install.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Melvor2.app was not found in \"" + _game + "\"", output);
            Assert.Contains("MI2_GAME_DIR", output);
            Assert.False(Directory.Exists(Path.Combine(_game, "mods")));
        }

        [MacFact]
        public void Install_stops_while_the_game_is_running()
        {
            using Process game = StartFakeGame(Path.Combine(_game, "Melvor2.app", "Contents", "MacOS", "Melvor2"));
            try
            {
                (int exitCode, string output) = Run("Install.sh");

                Assert.NotEqual(0, exitCode);
                Assert.Contains("Close Melvor Idle 2 first.", output);
                Assert.False(Directory.Exists(Path.Combine(_game, "mods")));
            }
            finally
            {
                game.Kill();
                game.WaitForExit();
            }
        }

        [MacFact]
        public void Install_stops_while_the_game_is_running_when_mi2_game_dir_ends_in_a_slash()
        {
            _mi2GameDir = _game + "/";
            using Process game = StartFakeGame(Path.Combine(_game, "Melvor2.app", "Contents", "MacOS", "Melvor2"));
            try
            {
                (int exitCode, string output) = Run("Install.sh");

                Assert.NotEqual(0, exitCode);
                Assert.Contains("Close Melvor Idle 2 first.", output);
            }
            finally
            {
                game.Kill();
                game.WaitForExit();
            }
        }

        [MacFact]
        public void Install_is_not_stopped_by_a_game_running_from_another_folder()
        {
            using Process game = StartFakeGame(Path.Combine(_root, "Other", "Melvor2.app", "Contents", "MacOS", "Melvor2"));
            try
            {
                // Without dotnet the script stops at the next check, so getting that far shows it went past this one.
                (int exitCode, string output) = Run("Install.sh", path: "/usr/bin:/bin");

                Assert.NotEqual(0, exitCode);
                Assert.DoesNotContain("Close Melvor Idle 2 first.", output);
                Assert.Contains("The .NET 10 SDK is needed", output);
            }
            finally
            {
                game.Kill();
                game.WaitForExit();
            }
        }

        [MacFact]
        public void Install_stops_without_override_cfg_or_mods_when_the_loader_build_fails()
        {
            // No game data folders, so the loader has no game DLLs to compile against.
            (int exitCode, string output) = Run("Install.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Loader build failed.", output);
            Assert.False(File.Exists(_overrideCfg));
            Assert.False(Directory.Exists(Path.Combine(_game, "mods")));
        }

        [MacFact]
        public void Install_stops_when_dotnet_is_not_installed()
        {
            (int exitCode, string output) = Run("Install.sh", path: "/usr/bin:/bin");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("The .NET 10 SDK is needed: https://dotnet.microsoft.com/download", output);
            Assert.False(Directory.Exists(Path.Combine(_game, "mods")));
        }

        [MacGameFact]
        public void Install_puts_the_loader_override_cfg_and_every_mod_in_the_game()
        {
            string entitlements = SignedGame();
            CloneGameData();
            string arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x86_64";
            string loader = Path.Combine(_resources, "data_MelvorModLoader_macos_" + arch);

            (int exitCode, string output) = Run("Install.sh");

            Assert.True(exitCode == 0, output);
            Assert.True(File.Exists(Path.Combine(loader, "MelvorModLoader.dll")), output);
            Assert.False(File.Exists(Path.Combine(loader, "createdump")));
            Assert.Equal("[dotnet]\n\nproject/assembly_name=\"MelvorModLoader\"\n", File.ReadAllText(_overrideCfg));
            foreach (string project in Directory.GetFiles(Path.Combine(Repo.Root(), "Mods"), "*.csproj", SearchOption.AllDirectories))
            {
                string mod = Path.GetFileNameWithoutExtension(project);
                Assert.True(File.Exists(Path.Combine(_game, "mods", mod, mod + ".dll")), mod + " was not built:\n" + output);
            }
            AssertSignedAgain(entitlements, output);
            Assert.Contains("Installed.", output);
        }

        [MacGameFact]
        public void Install_drops_a_leftover_action_queue_source_folder_instead_of_building_it()
        {
            // Action Queue was renamed to Course in 0.6; a newer source zip unpacked over an older one still has it.
            SignedGame();
            CloneGameData();
            string repo = CopyRepoWithoutMods();
            string actionQueue = Path.Combine(repo, "Mods", "ActionQueue");
            Directory.CreateDirectory(actionQueue);
            File.WriteAllText(Path.Combine(actionQueue, "ActionQueue.csproj"), "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            File.WriteAllText(Path.Combine(actionQueue, "Broken.cs"), "this does not compile");

            (int exitCode, string output) = Run("Install.sh", Environment.GetEnvironmentVariable("PATH")!, repo);

            Assert.True(exitCode == 0, output);
            Assert.False(Directory.Exists(actionQueue));
            Assert.False(Directory.Exists(Path.Combine(_game, "mods", "ActionQueue")));
        }

        [MacFact]
        public void Package_stops_when_the_game_folder_has_no_arm64_game_dll()
        {
            Directory.CreateDirectory(Path.Combine(_resources, "data_GamesByMalcs.Melvor2_macos_arm64"));
            string dist = Path.Combine(_root, "dist");

            (int exitCode, string output) = Run("Package.sh", Environment.GetEnvironmentVariable("PATH")!, Repo.Root(), dist);

            Assert.NotEqual(0, exitCode);
            Assert.Contains("The Mac game was not found in \"" + _game + "\"", output);
            Assert.False(Directory.Exists(dist));
        }

        [MacFact]
        public void Package_stops_when_dotnet_is_not_installed()
        {
            string data = Path.Combine(_resources, "data_GamesByMalcs.Melvor2_macos_arm64");
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "GamesByMalcs.Melvor2.dll"), "");
            string dist = Path.Combine(_root, "dist");

            (int exitCode, string output) = Run("Package.sh", "/usr/bin:/bin", Repo.Root(), dist);

            Assert.NotEqual(0, exitCode);
            Assert.Contains("The .NET 10 SDK is needed: https://dotnet.microsoft.com/download", output);
            Assert.False(Directory.Exists(dist));
        }

        [MacFact]
        public void Install_release_unpacks_the_zip_into_the_game_without_the_downloaded_mark()
        {
            SignedGame();
            string zip = ReleaseZip(markDownloaded: true);

            (int exitCode, string output) = RunPiped("Install-Release.sh", "file://" + zip);

            Assert.True(exitCode == 0, output);
            string dll = Path.Combine(_resources, "data_MelvorModLoader_macos_arm64", "MelvorModLoader.dll");
            Assert.Equal("loader", File.ReadAllText(dll));
            Assert.Equal("[dotnet]\n", File.ReadAllText(_overrideCfg));
            Assert.Equal("course", File.ReadAllText(Path.Combine(_game, "mods", "Course", "Course.dll")));
            Assert.Equal("the game", File.ReadAllText(Path.Combine(_resources, "Melvor2.pck")));
            Assert.False(HasDownloadedMark(dll), "the installed loader carries com.apple.quarantine");
            Assert.Contains("Installed.", output);
        }

        // The game's own signature seals every file in Melvor2.app, so with the loader's files added macOS calls the game
        // damaged and won't open it; signed again on this Mac, it opens.
        [MacFact]
        public void Install_release_signs_the_game_again_keeping_its_entitlements()
        {
            string entitlements = SignedGame();

            (int exitCode, string output) = RunPiped("Install-Release.sh", "file://" + ReleaseZip(markDownloaded: false));

            Assert.True(exitCode == 0, output);
            AssertSignedAgain(entitlements, output);
            Assert.Equal("loader", File.ReadAllText(Path.Combine(_resources, "data_MelvorModLoader_macos_arm64", "MelvorModLoader.dll")));
        }

        // Once someone cancels the "damaged" dialog, macOS refuses that Melvor2.app folder from then on, signed again or
        // not. A copy of it is a folder macOS has not refused, so the install leaves a copy in its place.
        [MacFact]
        public void Install_release_puts_a_copy_of_the_game_in_place_of_the_one_macos_refused()
        {
            SignedGame();
            string before = Inode(App);

            (int exitCode, string output) = RunPiped("Install-Release.sh", "file://" + ReleaseZip(markDownloaded: false));

            Assert.True(exitCode == 0, output);
            Assert.NotEqual(before, Inode(App));
            Assert.Equal(new[] { "Melvor2.app", "mods" }, Directory.GetFileSystemEntries(_game).Select(Path.GetFileName).Order());
        }

        [MacFact]
        public void Install_release_stops_and_says_so_when_the_game_cannot_be_signed_again()
        {
            // A Melvor2.app with no program in it: codesign has nothing to sign.
            (int exitCode, string output) = RunPiped("Install-Release.sh", "file://" + ReleaseZip(markDownloaded: false));

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Could not sign Melvor2.app again", output);
            Assert.DoesNotContain("Installed.", output);
            Assert.True(Directory.Exists(App));
        }

        [MacFact]
        public void Install_release_stops_when_the_game_folder_has_no_melvor2_app()
        {
            Directory.Delete(Path.Combine(_game, "Melvor2.app"), recursive: true);

            (int exitCode, string output) = RunPiped("Install-Release.sh", "file://" + ReleaseZip(markDownloaded: false));

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Melvor2.app was not found in \"" + _game + "\"", output);
            Assert.False(Directory.Exists(Path.Combine(_game, "mods")));
        }

        [MacFact]
        public void Install_release_stops_while_the_game_is_running()
        {
            using Process game = StartFakeGame(Path.Combine(_game, "Melvor2.app", "Contents", "MacOS", "Melvor2"));
            try
            {
                (int exitCode, string output) = RunPiped("Install-Release.sh", "file://" + ReleaseZip(markDownloaded: false));

                Assert.NotEqual(0, exitCode);
                Assert.Contains("Close Melvor Idle 2 first.", output);
                Assert.False(Directory.Exists(Path.Combine(_game, "mods")));
            }
            finally
            {
                game.Kill();
                game.WaitForExit();
            }
        }

        [MacFact]
        public void Install_release_stops_when_the_zip_cannot_be_downloaded()
        {
            string missing = Path.Combine(_root, "missing.zip");

            (int exitCode, string output) = RunPiped("Install-Release.sh", "file://" + missing);

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Could not download file://" + missing, output);
            Assert.False(Directory.Exists(Path.Combine(_game, "mods")));
        }

        [MacFact]
        public void Install_release_installs_the_latest_releases_mac_all_zip_by_default()
        {
            SignedGame();
            _releaseApi = LatestRelease(ReleaseZip("AstrolabeAll-Mac-9.9.9.zip", withMods: true, markDownloaded: false),
                ReleaseZip("AstrolabeLoader-Mac-9.9.9.zip", withMods: false, markDownloaded: false));

            (int exitCode, string output) = RunPiped("Install-Release.sh");

            Assert.True(exitCode == 0, output);
            Assert.Contains("AstrolabeAll-Mac-9.9.9.zip", output);
            Assert.True(File.Exists(Path.Combine(_game, "mods", "Course", "Course.dll")));
        }

        [MacFact]
        public void Install_release_with_loader_only_installs_the_mac_loader_zip()
        {
            SignedGame();
            _releaseApi = LatestRelease(ReleaseZip("AstrolabeAll-Mac-9.9.9.zip", withMods: true, markDownloaded: false),
                ReleaseZip("AstrolabeLoader-Mac-9.9.9.zip", withMods: false, markDownloaded: false));

            (int exitCode, string output) = RunPiped("Install-Release.sh", "--loader-only");

            Assert.True(exitCode == 0, output);
            Assert.True(File.Exists(Path.Combine(_resources, "data_MelvorModLoader_macos_arm64", "MelvorModLoader.dll")));
            Assert.False(Directory.Exists(Path.Combine(_game, "mods", "Course")));
        }

        [MacFact]
        public void Install_release_says_so_when_the_latest_release_has_no_mac_zip()
        {
            _releaseApi = LatestRelease();

            (int exitCode, string output) = RunPiped("Install-Release.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("The latest release has no AstrolabeAll-Mac zip yet.", output);
            Assert.False(Directory.Exists(Path.Combine(_game, "mods")));
        }

        [MacFact]
        public void Install_release_stops_on_an_option_it_does_not_know()
        {
            (int exitCode, string output) = RunPiped("Install-Release.sh", "--loaderonly");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Unknown option --loaderonly", output);
            Assert.False(Directory.Exists(Path.Combine(_game, "mods")));
        }

        [MacFact]
        public void Install_release_installs_a_downloaded_zip_given_by_its_path_without_the_downloaded_mark()
        {
            SignedGame();
            string zip = ReleaseZip("AstrolabeCourse-9.9.9.zip", withMods: true, markDownloaded: true);

            (int exitCode, string output) = RunPiped("Install-Release.sh", zip);

            Assert.True(exitCode == 0, output);
            string dll = Path.Combine(_game, "mods", "Course", "Course.dll");
            Assert.Equal("course", File.ReadAllText(dll));
            Assert.False(HasDownloadedMark(dll), "the installed mod carries com.apple.quarantine");
        }

        [MacFact]
        public void Install_release_stops_while_the_game_is_running_when_mi2_game_dir_ends_in_a_slash()
        {
            _mi2GameDir = _game + "/";
            using Process game = StartFakeGame(Path.Combine(_game, "Melvor2.app", "Contents", "MacOS", "Melvor2"));
            try
            {
                (int exitCode, string output) = RunPiped("Install-Release.sh", "file://" + ReleaseZip(markDownloaded: false));

                Assert.NotEqual(0, exitCode);
                Assert.Contains("Close Melvor Idle 2 first.", output);
            }
            finally
            {
                game.Kill();
                game.WaitForExit();
            }
        }

        [MacFact]
        public void Launch_stops_when_the_game_folder_has_no_melvor2_app()
        {
            Directory.Delete(Path.Combine(_game, "Melvor2.app"), recursive: true);

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Melvor2.app was not found in \"" + _game + "\"", output);
            Assert.Contains("MI2_GAME_DIR", output);
        }

        [MacFact]
        public void Launch_stops_while_the_game_is_running()
        {
            using Process game = StartFakeGame(Path.Combine(_game, "Melvor2.app", "Contents", "MacOS", "Melvor2"));
            try
            {
                (int exitCode, string output) = Run("Tests/Launch.sh");

                Assert.NotEqual(0, exitCode);
                Assert.Contains("Close Melvor Idle 2 first.", output);
            }
            finally
            {
                game.Kill();
                game.WaitForExit();
            }
        }

        [MacFact]
        public void Launch_passes_when_the_game_started_from_this_macs_data_folder()
        {
            string started = "Game started from " + ThisMacsGameData();
            StandInGame("19:27:39 Astrolabe Loader 0.5.8 on .NET 10.0.15", "19:27:39 " + started,
                "19:27:40 Loaded Anchor 0.3.2", "19:27:40 1 mod(s) loaded", "19:27:40 Game version 0.11.8");

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.True(exitCode == 0, output);
            Assert.Contains(started, output);
            // The stand-in has no window; the real game's is captured, which only a real launch can check.
            Assert.Contains("No screenshot: no Melvor2 window on screen.", output);
        }

        [MacFact]
        public void Launch_fails_with_the_log_when_the_game_does_not_start_in_time()
        {
            _launchTimeout = "1";
            StandInGame("19:27:39 Astrolabe Loader 0.5.8 on .NET 10.0.15");

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("No \"Game started from\" in the log after 1s", output);
            Assert.Contains("Astrolabe Loader 0.5.8 on .NET 10.0.15", output);
            // The stand-in is running and macOS refused nothing, so neither is named.
            Assert.DoesNotContain("Gatekeeper", output);
            Assert.DoesNotContain("_dyld_start", output);
        }

        // The loader's files added to the game after it was signed, as by an install or a Steam update over one.
        [MacFact]
        public void Launch_stops_before_starting_the_game_when_its_seal_is_broken()
        {
            StandInGame("19:27:39 Game started from " + ThisMacsGameData(), "19:27:40 Game version 0.11.8");
            File.WriteAllText(_overrideCfg, "[dotnet]\n");

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("a sealed resource is missing or invalid", output);
            Assert.Contains("macOS will call the game damaged; run the install again.", output);
            Assert.DoesNotContain("Starting ", output);
            Assert.False(File.Exists(Path.Combine(_game, "AstrolabeLoader.log")));
        }

        // syspolicyd's line when someone cancels the "damaged" dialog, and on every start of that bundle folder after.
        // macOS shows the dialog before it writes the line, so a test can't make a real one; a stand-in log prints it.
        [MacFact]
        public void Launch_names_a_gatekeeper_rejection_when_the_game_does_not_start_in_time()
        {
            _launchTimeout = "1";
            StandInGame(staysOpen: false);
            string bin = Path.Combine(_root, "bin");
            Directory.CreateDirectory(bin);
            string log = Path.Combine(bin, "log");
            File.WriteAllText(log, "#!/bin/bash\necho '2026-12-16 07:56:06.195 E  syspolicyd[703:d5ec94] " +
                "[com.apple.syspolicy.exec:default] Terminating process due to Gatekeeper rejection: 18076, <private>'\n");
            Tool("/bin/chmod", "+x", log);

            (int exitCode, string output) = Run("Tests/Launch.sh", bin + ":" + Environment.GetEnvironmentVariable("PATH"));

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Terminating process due to Gatekeeper rejection: 18076", output);
            Assert.Contains("macOS refused to open Melvor2.app", output);
        }

        // A game macOS holds before its first instruction, as it holds one behind the "damaged" dialog.
        [MacFact]
        public void Launch_names_a_game_macos_holds_before_it_starts()
        {
            _launchTimeout = "3";
            SignedGame();
            _launch = NothingApp();
            int held = 0;
            try
            {
                (int exitCode, string output) = Run("Tests/Launch.sh", onStarting: () =>
                    held = StartHeld(Path.Combine(App, "Contents", "MacOS", "Melvor2")));

                Assert.NotEqual(0, exitCode);
                Assert.Contains("Melvor2 is running but has not started (_dyld_start)", output);
            }
            finally
            {
                if (held != 0) Process.GetProcessById(held).Kill();
            }
        }

        [MacFact]
        public void Launch_fails_with_the_log_line_when_the_loader_could_not_start()
        {
            StandInGame("19:27:39 Astrolabe Loader 0.5.8 on .NET 10.0.15",
                "19:27:39 Could not start: System.IO.FileLoadException: assembly architecture is not compatible");

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Could not start: System.IO.FileLoadException: assembly architecture is not compatible", output);
            // Stopped on the line, rather than waiting out the timeout for a start that will never come.
            Assert.DoesNotContain("in the log after", output);
        }

        [MacFact]
        public void Launch_fails_when_the_game_started_from_the_other_cpus_data_folder()
        {
            string other = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "x86_64" : "arm64";
            string started = "Game started from " + Path.Combine(_resources, "data_GamesByMalcs.Melvor2_macos_" + other);
            StandInGame("19:27:39 " + started, "19:27:40 1 mod(s) loaded", "19:27:40 Game version 0.11.8");

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains(started, output);
            Assert.Contains("not this Mac's", output);
        }

        [MacFact]
        public void Launch_fails_with_the_log_lines_when_a_mod_failed_to_load()
        {
            StandInGame("19:27:39 Game started from " + ThisMacsGameData(), "19:27:40 FAILED Anchor: System.Exception: boom",
                "19:27:40 Loaded Course 0.15.1", "19:27:40 1 mod(s) loaded", "19:27:40 Game version 0.11.8");

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("FAILED Anchor: System.Exception: boom", output);
        }

        [MacFact]
        public void Launch_fails_with_the_log_line_when_the_loader_failed_after_the_game_started()
        {
            StandInGame("19:27:39 Game started from " + ThisMacsGameData(), "19:27:40 Loader failed: System.NullReferenceException: boom");

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Loader failed: System.NullReferenceException: boom", output);
            Assert.DoesNotContain("in the log after", output);
        }

        [MacFact]
        public void Launch_reads_the_log_of_this_start_not_the_last_ones()
        {
            File.WriteAllText(Path.Combine(_game, "AstrolabeLoader.log"), "18:00:00 Could not start: last time\n");
            StandInGame("19:27:39 Game started from " + ThisMacsGameData(), "19:27:40 0 mod(s) loaded", "19:27:40 Game version 0.11.8");

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.True(exitCode == 0, output);
            Assert.DoesNotContain("last time", output);
        }

        [MacFact]
        public void Launch_fails_when_the_game_quits_after_it_started()
        {
            StandInGame(staysOpen: false, "19:27:39 Game started from " + ThisMacsGameData(), "19:27:40 0 mod(s) loaded",
                "19:27:40 Game version 0.11.8");

            (int exitCode, string output) = Run("Tests/Launch.sh");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("The game quit after it started.", output);
        }

        string ThisMacsGameData() =>
            Path.Combine(_resources, "data_GamesByMalcs.Melvor2_macos_" + (RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x86_64"));

        void StandInGame(params string[] logLines) => StandInGame(staysOpen: true, logLines);

        // A Melvor2.app for the script to open in place of Steam's game, which writes the given lines as the loader's log.
        // Staying open, it then turns into a Melvor2 process running from Contents/MacOS, as the game is: it replaces
        // itself with a link to sleep and runs that, since a script's own process is named for bash, not Melvor2.
        void StandInGame(bool staysOpen, params string[] logLines)
        {
            string contents = Path.Combine(_game, "Melvor2.app", "Contents");
            string log = Path.Combine(_root, "log-to-write.txt");
            File.WriteAllLines(log, logLines);
            string melvor2 = Path.Combine(contents, "MacOS", "Melvor2");
            File.WriteAllText(melvor2, $"#!/bin/bash\ncp \"{log}\" \"{Path.Combine(_game, "AstrolabeLoader.log")}\"\n" +
                (staysOpen ? "ln -sf /bin/sleep \"$0\"\nexec \"$0\" 60\n" : ""));
            Tool("/bin/chmod", "+x", melvor2);
            // A bundle id of its own, so `open` starts this stand-in rather than bringing forward one already running.
            File.WriteAllText(Path.Combine(contents, "Info.plist"),
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict>" +
                "<key>CFBundleExecutable</key><string>Melvor2</string>" +
                $"<key>CFBundleIdentifier</key><string>test.astrolabe.{Guid.NewGuid():N}</string></dict></plist>\n");
            // Signed, as the game is, so its seal holds until a test breaks it.
            Tool("/usr/bin/codesign", "--force", "--sign", "-", App);
            _launch = Path.Combine(_game, "Melvor2.app");
        }

        // An app that opens and quits at once, for Tests/Launch.sh to open when a test starts the game itself.
        string NothingApp()
        {
            string contents = Path.Combine(_root, "Nothing.app", "Contents");
            Directory.CreateDirectory(Path.Combine(contents, "MacOS"));
            string program = Path.Combine(contents, "MacOS", "Nothing");
            File.WriteAllText(program, "#!/bin/bash\n");
            Tool("/bin/chmod", "+x", program);
            File.WriteAllText(Path.Combine(contents, "Info.plist"),
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict>" +
                "<key>CFBundleExecutable</key><string>Nothing</string>" +
                $"<key>CFBundleIdentifier</key><string>test.astrolabe.{Guid.NewGuid():N}</string></dict></plist>\n");
            return Path.Combine(_root, "Nothing.app");
        }

        // Starts the program suspended before its first instruction, as macOS holds a game it is assessing; returns its
        // process id. It runs only if resumed, so a test kills it.
        static int StartHeld(string program)
        {
            const short StartSuspended = 0x80; // POSIX_SPAWN_START_SUSPENDED, from <spawn.h>
            Assert.Equal(0, posix_spawnattr_init(out IntPtr attributes));
            try
            {
                Assert.Equal(0, posix_spawnattr_setflags(ref attributes, StartSuspended));
                Assert.Equal(0, posix_spawn(out int pid, program, IntPtr.Zero, ref attributes, new[] { program, "60", null }, new string?[] { null }));
                return pid;
            }
            finally
            {
                posix_spawnattr_destroy(ref attributes);
            }
        }

        [DllImport("libc")]
        static extern int posix_spawnattr_init(out IntPtr attributes);

        [DllImport("libc")]
        static extern int posix_spawnattr_setflags(ref IntPtr attributes, short flags);

        [DllImport("libc")]
        static extern int posix_spawnattr_destroy(ref IntPtr attributes);

        [DllImport("libc")]
        static extern int posix_spawn(out int pid, string path, IntPtr fileActions, ref IntPtr attributes, string?[] argv, string?[] envp);

        // A file:// URL to a latest-release reply in GitHub's format, listing the Windows and Linux zips and the given
        // Mac zips. The Windows and Linux zips don't exist, so installing one of them fails the test.
        string LatestRelease(params string[] macZips)
        {
            var assets = new[] { "AstrolabeAll-9.9.9.zip", "AstrolabeAll-Linux-9.9.9.zip", "AstrolabeLoader-9.9.9.zip" }
                .Select(name => Path.Combine(_root, "elsewhere", name)).Concat(macZips)
                .Select(zip => new Dictionary<string, string> { ["name"] = Path.GetFileName(zip), ["browser_download_url"] = "file://" + zip });
            string release = Path.Combine(_root, "latest.json");
            File.WriteAllText(release, JsonSerializer.Serialize(new { tag_name = "v9.9.9", assets }, new JsonSerializerOptions { WriteIndented = true }));
            return "file://" + release;
        }

        string ReleaseZip(bool markDownloaded) => ReleaseZip("AstrolabeAll-Mac-9.9.9.zip", withMods: true, markDownloaded);

        // A small zip laid out like a release zip, optionally marked as downloaded the way a browser marks it.
        string ReleaseZip(string name, bool withMods, bool markDownloaded)
        {
            string stage = Path.Combine(_root, "stage-" + name);
            string loader = Path.Combine(stage, "Melvor2.app", "Contents", "Resources", "data_MelvorModLoader_macos_arm64");
            Directory.CreateDirectory(loader);
            File.WriteAllText(Path.Combine(loader, "MelvorModLoader.dll"), "loader");
            Directory.CreateDirectory(Path.Combine(stage, "Melvor2.app", "Contents", "MacOS"));
            File.WriteAllText(Path.Combine(stage, "Melvor2.app", "Contents", "MacOS", "override.cfg"), "[dotnet]\n");
            if (withMods)
            {
                Directory.CreateDirectory(Path.Combine(stage, "mods", "Course"));
                File.WriteAllText(Path.Combine(stage, "mods", "Course", "Course.dll"), "course");
            }
            string zip = Path.Combine(_root, name);
            Tool("/usr/bin/ditto", "-c", "-k", stage, zip);
            if (markDownloaded) Tool("/usr/bin/xattr", "-w", "com.apple.quarantine", "0083;00000000;Safari;", zip);
            return zip;
        }

        string App => Path.Combine(_game, "Melvor2.app");

        // A Melvor2.app signed the way the game is: the hardened runtime and the game's entitlements (here signed ad hoc,
        // not by the game's developer). Returns its entitlements as codesign prints them.
        string SignedGame()
        {
            string contents = Path.Combine(App, "Contents");
            File.Copy("/bin/sleep", Path.Combine(contents, "MacOS", "Melvor2"));
            File.WriteAllText(Path.Combine(contents, "Info.plist"),
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict>" +
                "<key>CFBundleExecutable</key><string>Melvor2</string>" +
                "<key>CFBundleIdentifier</key><string>test.astrolabe.melvor2</string></dict></plist>\n");
            File.WriteAllText(Path.Combine(_resources, "Melvor2.pck"), "the game");
            string entitlements = Path.Combine(_root, "entitlements.plist");
            File.WriteAllText(entitlements,
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict>" +
                "<key>com.apple.security.cs.allow-jit</key><true/>" +
                "<key>com.apple.security.cs.allow-unsigned-executable-memory</key><true/>" +
                "<key>com.apple.security.cs.disable-library-validation</key><true/></dict></plist>\n");
            Tool("/usr/bin/codesign", "--force", "--sign", "-", "--options", "runtime", "--entitlements", entitlements, App);
            return Entitlements();
        }

        string Entitlements() => ToolOutput("/usr/bin/codesign", "-d", "--entitlements", "-", "--xml", App);

        // The game folder's identity on disk, which changes when a copy takes its place.
        string Inode(string path) => ToolOutput("/usr/bin/stat", "-f", "%i", path).Trim();

        // Melvor2.app verifies as macOS checks it before opening it, keeps the game's entitlements and the game's files,
        // and the install said what it did.
        void AssertSignedAgain(string entitlements, string output)
        {
            var verify = new ProcessStartInfo("/usr/bin/codesign") { RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (string arg in new[] { "--verify", "--deep", "--strict", App }) verify.ArgumentList.Add(arg);
            using Process run = Process.Start(verify)!;
            string result = run.StandardError.ReadToEnd();
            run.WaitForExit();
            Assert.True(run.ExitCode == 0, "Melvor2.app does not verify:\n" + result + "\n" + output);
            Assert.Equal(entitlements, Entitlements());
            Assert.Equal("the game", File.ReadAllText(Path.Combine(_resources, "Melvor2.pck")));
            Assert.Contains("Signed Melvor2.app again", output);
        }

        static string ToolOutput(string tool, params string[] args)
        {
            var psi = new ProcessStartInfo(tool) { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string arg in args) psi.ArgumentList.Add(arg);
            using Process run = Process.Start(psi)!;
            var errors = run.StandardError.ReadToEndAsync();
            string output = run.StandardOutput.ReadToEnd();
            run.WaitForExit();
            Assert.True(run.ExitCode == 0, tool + " failed:\n" + output + errors.Result);
            return output;
        }

        static bool HasDownloadedMark(string file) => Tool(allowFailure: true, "/usr/bin/xattr", "-p", "com.apple.quarantine", file) == 0;

        static int Tool(string tool, params string[] args) => Tool(allowFailure: false, tool, args);

        static int Tool(bool allowFailure, string tool, params string[] args)
        {
            var psi = new ProcessStartInfo(tool) { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string arg in args) psi.ArgumentList.Add(arg);
            using Process run = Process.Start(psi)!;
            string output = run.StandardOutput.ReadToEnd() + run.StandardError.ReadToEnd();
            run.WaitForExit();
            Assert.True(allowFailure || run.ExitCode == 0, tool + " failed:\n" + output);
            return run.ExitCode;
        }

        // Runs a script the way its one-line install does: piped into bash, with the arguments after "bash -s --".
        (int ExitCode, string Output) RunPiped(string script, params string[] args) =>
            Bash(new[] { "-s", "--" }.Concat(args), Environment.GetEnvironmentVariable("PATH")!,
                stdin: File.ReadAllText(Path.Combine(Repo.Root(), script)));

        [MacGameFact]
        public void Package_makes_mac_loader_and_all_zips_that_unpack_into_a_working_install()
        {
            CloneGameData();
            string dist = Path.Combine(_root, "dist");
            string version = XDocument.Load(Path.Combine(Repo.Root(), "Loader", "Loader.csproj")).Descendants("Version").First().Value;

            // An older Mac zip is replaced; the Windows zips Package.cmd made are not Package.sh's to remove.
            Directory.CreateDirectory(dist);
            File.WriteAllText(Path.Combine(dist, "AstrolabeLoader-Mac-0.0.1.zip"), "");
            File.WriteAllText(Path.Combine(dist, "AstrolabeLoader-0.0.1.zip"), "");

            (int exitCode, string output) = Run("Package.sh", Environment.GetEnvironmentVariable("PATH")!, Repo.Root(), dist);

            Assert.True(exitCode == 0, output);
            Assert.Equal(new[] { $"AstrolabeAll-Mac-{version}.zip", "AstrolabeLoader-0.0.1.zip", $"AstrolabeLoader-Mac-{version}.zip" },
                Directory.GetFiles(dist, "*.zip").Select(Path.GetFileName).Order());

            string loaderOnly = UnpackIntoAGame(Path.Combine(dist, $"AstrolabeLoader-Mac-{version}.zip"), "loader-only");
            AssertLoaderInstalled(loaderOnly);
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(loaderOnly, "mods")));

            string all = UnpackIntoAGame(Path.Combine(dist, $"AstrolabeAll-Mac-{version}.zip"), "all");
            AssertLoaderInstalled(all);
            foreach (string project in Directory.GetFiles(Path.Combine(Repo.Root(), "Mods"), "*.csproj", SearchOption.AllDirectories))
            {
                string mod = Path.GetFileNameWithoutExtension(project);
                Assert.True(File.Exists(Path.Combine(all, "mods", mod, mod + ".dll")), mod + " is not in the All zip");
                Assert.True(File.Exists(Path.Combine(all, "mods", mod, "README.md")), mod + "'s README is not in the All zip");
            }
        }

        // A game folder with a stand-in game in Melvor2.app, and the zip unpacked over it the way its README says.
        string UnpackIntoAGame(string zip, string name)
        {
            string game = Path.Combine(_root, name);
            string executable = Path.Combine(game, "Melvor2.app", "Contents", "MacOS", "Melvor2");
            Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
            File.WriteAllText(executable, "the game");
            var ditto = Process.Start("/usr/bin/ditto", new[] { "-x", "-k", zip, game })!;
            ditto.WaitForExit();
            Assert.Equal(0, ditto.ExitCode);
            Assert.Equal("the game", File.ReadAllText(executable));
            return game;
        }

        static void AssertLoaderInstalled(string game)
        {
            string loader = Path.Combine(game, "Melvor2.app", "Contents", "Resources", "data_MelvorModLoader_macos_arm64");
            Assert.True(File.Exists(Path.Combine(loader, "MelvorModLoader.dll")));
            Assert.False(File.Exists(Path.Combine(loader, "createdump")));
            Assert.Equal("[dotnet]\n\nproject/assembly_name=\"MelvorModLoader\"\n",
                File.ReadAllText(Path.Combine(game, "Melvor2.app", "Contents", "MacOS", "override.cfg")));
            Assert.True(File.Exists(Path.Combine(game, "Astrolabe Loader README.txt")));
        }

        // The game's data folders, as APFS clones: no time or space, and real folders, since codesign's strict check
        // (which macOS makes before opening the game) refuses a link out of the bundle.
        void CloneGameData()
        {
            foreach (string data in Directory.GetDirectories(MacGameFactAttribute.Resources, "data_GamesByMalcs.Melvor2_macos_*"))
                Tool("/bin/cp", "-c", "-R", data, Path.Combine(_resources, Path.GetFileName(data)));
        }

        // A repo with Install.sh and what the loader build needs, and no mods, so a test can change Mods/ freely.
        string CopyRepoWithoutMods()
        {
            string repo = Path.Combine(_root, "repo");
            foreach (string file in new[] { "Install.sh", "Directory.Build.props", Path.Combine("Mods", "Directory.Build.props") })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(repo, file))!);
                File.Copy(Path.Combine(Repo.Root(), file), Path.Combine(repo, file));
            }
            // The SDK pin, when the repo has one, so the copy builds with the same SDK.
            string pin = Path.Combine(Repo.Root(), "global.json");
            if (File.Exists(pin)) File.Copy(pin, Path.Combine(repo, "global.json"));
            foreach (string dir in new[] { "Loader", "Kit" })
                foreach (string file in Directory.GetFiles(Path.Combine(Repo.Root(), dir), "*", SearchOption.AllDirectories))
                {
                    string relative = Path.GetRelativePath(Repo.Root(), file);
                    if (relative.Split(Path.DirectorySeparatorChar) is var parts && (parts.Contains("bin") || parts.Contains("obj"))) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(repo, relative))!);
                    File.Copy(file, Path.Combine(repo, relative));
                }
            return repo;
        }

        (int ExitCode, string Output) Run(string script) => Run(script, Environment.GetEnvironmentVariable("PATH")!);

        (int ExitCode, string Output) Run(string script, string path) => Run(script, path, Repo.Root());

        // Runs a script and calls onStarting once it prints its "Starting " line (Tests/Launch.sh, just before it opens the
        // game), while it carries on.
        (int ExitCode, string Output) Run(string script, Action onStarting) =>
            Bash(new[] { Path.Combine(Repo.Root(), script) }, Environment.GetEnvironmentVariable("PATH")!, stdin: "", onStarting);

        // Runs a script from the given repo with the given PATH.
        (int ExitCode, string Output) Run(string script, string path, string repo, params string[] args) =>
            Bash(new[] { Path.Combine(repo, script) }.Concat(args), path, stdin: "");

        // Runs bash with MI2_GAME_DIR, ASTROLABE_RELEASE_API, MI2_LAUNCH_TIMEOUT and MI2_LAUNCH as the test set them, and the given PATH and stdin.
        (int ExitCode, string Output) Bash(IEnumerable<string> args, string path, string stdin, Action? onStarting = null)
        {
            var psi = new ProcessStartInfo("/bin/bash") { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
            foreach (string arg in args) psi.ArgumentList.Add(arg);
            psi.Environment["MI2_GAME_DIR"] = _mi2GameDir;
            if (_releaseApi == null) psi.Environment.Remove("ASTROLABE_RELEASE_API");
            else psi.Environment["ASTROLABE_RELEASE_API"] = _releaseApi;
            psi.Environment["MI2_LAUNCH_TIMEOUT"] = _launchTimeout;
            psi.Environment["MI2_LAUNCH"] = _launch;
            psi.Environment["PATH"] = path;
            using Process run = Process.Start(psi)!;
            run.StandardInput.Write(stdin);
            run.StandardInput.Close();
            var errors = run.StandardError.ReadToEndAsync();
            string output = "";
            if (onStarting != null)
            {
                string? line;
                while ((line = run.StandardOutput.ReadLine()) != null)
                {
                    output += line + "\n";
                    if (line.StartsWith("Starting ", StringComparison.Ordinal)) break;
                }
                onStarting();
            }
            output += run.StandardOutput.ReadToEnd();
            run.WaitForExit();
            return (run.ExitCode, output + errors.Result);
        }

        // A long-running process at the given path, as the game's is. A link, since macOS kills a copied system binary.
        static Process StartFakeGame(string melvor2)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(melvor2)!);
            File.CreateSymbolicLink(melvor2, "/bin/sleep");
            return Process.Start(melvor2, "60");
        }
    }

    // The scripts are bash for the Mac game; on other systems these tests report as skipped.
    public sealed class MacFactAttribute : FactAttribute
    {
        public MacFactAttribute()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) Skip = "The Mac scripts run only on macOS.";
        }
    }

    // Needs the Mac game in its default Steam folder, whose DLLs the loader and mods compile against; skipped without it.
    public sealed class MacGameFactAttribute : FactAttribute
    {
        public static readonly string Resources = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "Application Support", "Steam", "steamapps", "common", "Melvor Idle 2", "Melvor2.app", "Contents", "Resources");

        public MacGameFactAttribute()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) Skip = "The Mac scripts run only on macOS.";
            else if (!Directory.Exists(Resources)) Skip = "Melvor Idle 2 is not installed in the default Steam folder.";
        }
    }
}
