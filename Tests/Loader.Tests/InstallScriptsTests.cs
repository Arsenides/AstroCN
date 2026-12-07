// ABOUTME: Tests Install.sh and Uninstall.sh by running them against temp folders laid out like a Mac game install.
// ABOUTME: The full install test borrows the real game's data folders (read-only) and is skipped when the game is absent.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Xunit;

namespace MelvorModLoader.Tests
{
    public sealed class InstallScriptsTests : IDisposable
    {
        readonly string _root = Path.Combine(Path.GetTempPath(), "LoaderTests-" + Guid.NewGuid().ToString("N"));
        readonly string _game;
        // What the scripts get as MI2_GAME_DIR: the temp game folder unless a test spells it another way.
        string _mi2GameDir;
        readonly string _resources;
        readonly string _overrideCfg;

        public InstallScriptsTests()
        {
            _game = Path.Combine(_root, "Melvor Idle 2");
            _mi2GameDir = _game;
            _resources = Path.Combine(_game, "Melvor2.app", "Contents", "Resources");
            _overrideCfg = Path.Combine(_game, "Melvor2.app", "Contents", "MacOS", "override.cfg");
            Directory.CreateDirectory(_resources);
            Directory.CreateDirectory(Path.GetDirectoryName(_overrideCfg)!);
        }

        public void Dispose() => Directory.Delete(_root, recursive: true);

        [MacFact]
        public void Uninstall_removes_override_cfg_and_every_loader_folder_and_keeps_the_mods()
        {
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
            LinkGameData();
            string arch = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x86_64";
            string loader = Path.Combine(_resources, "data_MelvorModLoader_macos_" + arch);

            (int exitCode, string output) = Run("Install.sh");

            Assert.True(exitCode == 0, output);
            Assert.True(File.Exists(Path.Combine(loader, "MelvorModLoader.dll")), output);
            Assert.False(File.Exists(Path.Combine(loader, "createdump")));
            Assert.Equal("[dotnet]\n\nproject/assembly_name=\"MelvorModLoader\"\n", File.ReadAllText(_overrideCfg));
            foreach (string project in Directory.GetFiles(Path.Combine(RepoRoot(), "Mods"), "*.csproj", SearchOption.AllDirectories))
            {
                string mod = Path.GetFileNameWithoutExtension(project);
                Assert.True(File.Exists(Path.Combine(_game, "mods", mod, mod + ".dll")), mod + " was not built:\n" + output);
            }
            Assert.Contains("Installed.", output);
        }

        [MacGameFact]
        public void Install_drops_a_leftover_action_queue_source_folder_instead_of_building_it()
        {
            // Action Queue was renamed to Course in 0.6; a newer source zip unpacked over an older one still has it.
            LinkGameData();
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

        // The game's data folders are linked, not copied: the build only reads them.
        void LinkGameData()
        {
            foreach (string data in Directory.GetDirectories(MacGameFactAttribute.Resources, "data_GamesByMalcs.Melvor2_macos_*"))
                Directory.CreateSymbolicLink(Path.Combine(_resources, Path.GetFileName(data)), data);
        }

        // A repo with Install.sh and what the loader build needs, and no mods, so a test can change Mods/ freely.
        string CopyRepoWithoutMods()
        {
            string repo = Path.Combine(_root, "repo");
            foreach (string file in new[] { "Install.sh", "global.json", "Directory.Build.props", Path.Combine("Mods", "Directory.Build.props") })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(repo, file))!);
                File.Copy(Path.Combine(RepoRoot(), file), Path.Combine(repo, file));
            }
            foreach (string dir in new[] { "Loader", "Kit" })
                foreach (string file in Directory.GetFiles(Path.Combine(RepoRoot(), dir), "*", SearchOption.AllDirectories))
                {
                    string relative = Path.GetRelativePath(RepoRoot(), file);
                    if (relative.Split(Path.DirectorySeparatorChar) is var parts && (parts.Contains("bin") || parts.Contains("obj"))) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(repo, relative))!);
                    File.Copy(file, Path.Combine(repo, relative));
                }
            return repo;
        }

        (int ExitCode, string Output) Run(string script) => Run(script, Environment.GetEnvironmentVariable("PATH")!);

        (int ExitCode, string Output) Run(string script, string path) => Run(script, path, RepoRoot());

        // Runs a script from the given repo with MI2_GAME_DIR set to the temp game folder and the given PATH.
        (int ExitCode, string Output) Run(string script, string path, string repo)
        {
            var psi = new ProcessStartInfo("/bin/bash") { RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
            psi.ArgumentList.Add(Path.Combine(repo, script));
            psi.Environment["MI2_GAME_DIR"] = _mi2GameDir;
            psi.Environment["PATH"] = path;
            using Process run = Process.Start(psi)!;
            run.StandardInput.Close();
            var errors = run.StandardError.ReadToEndAsync();
            string output = run.StandardOutput.ReadToEnd();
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

        static string RepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(dir, "global.json")))
                dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("No global.json above " + AppContext.BaseDirectory);
            return dir;
        }
    }

    // The scripts are bash for the Mac game; on other systems these tests report as skipped.
    public sealed class MacFactAttribute : FactAttribute
    {
        public MacFactAttribute()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) Skip = "Install.sh and Uninstall.sh are for the Mac game.";
        }
    }

    // Needs the Mac game in its default Steam folder, whose DLLs the loader and mods compile against; skipped without it.
    public sealed class MacGameFactAttribute : FactAttribute
    {
        public static readonly string Resources = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Library", "Application Support", "Steam", "steamapps", "common", "Melvor Idle 2", "Melvor2.app", "Contents", "Resources");

        public MacGameFactAttribute()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) Skip = "Install.sh is for the Mac game.";
            else if (!Directory.Exists(Resources)) Skip = "Melvor Idle 2 is not installed in the default Steam folder.";
        }
    }
}
