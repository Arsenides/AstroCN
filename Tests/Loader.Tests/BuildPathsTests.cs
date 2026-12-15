using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;

namespace MelvorModLoader.Tests
{
    /// <summary>
    /// Tests the build's game paths (GameData, LoaderOut, RuntimeIdentifier) for Windows and Mac game installs. Runs
    /// dotnet msbuild -getProperty on Loader.csproj against temp folders laid out like each install.
    /// </summary>
    public sealed class BuildPathsTests : IDisposable
    {
        readonly string _game = Path.Combine(Path.GetTempPath(), "LoaderTests-" + Guid.NewGuid().ToString("N"), "Melvor Idle 2");

        public BuildPathsTests() => Directory.CreateDirectory(_game);

        public void Dispose() => Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);

        [Theory]
        [InlineData("arm64", "osx-arm64")]
        [InlineData("x86_64", "osx-x64")]
        public void A_mac_install_builds_the_loader_into_the_app_bundle_for_the_given_cpu(string arch, string runtime)
        {
            Directory.CreateDirectory(Path.Combine(_game, "Melvor2.app"));
            string resources = Path.Combine(_game, "Melvor2.app", "Contents", "Resources");

            JsonElement p = Evaluate("-p:GameArch=" + arch);

            Assert.Equal(Path.Combine(resources, "data_GamesByMalcs.Melvor2_macos_" + arch), p.GetProperty("GameData").GetString());
            Assert.Equal(Path.Combine(resources, "data_MelvorModLoader_macos_" + arch), p.GetProperty("LoaderOut").GetString());
            Assert.Equal(runtime, p.GetProperty("RuntimeIdentifier").GetString());
        }

        [Fact]
        public void A_game_folder_without_melvor2_app_builds_for_windows()
        {
            JsonElement p = Evaluate();

            Assert.Equal(Path.Combine(_game, "data_GamesByMalcs.Melvor2_windows_x86_64"), p.GetProperty("GameData").GetString());
            Assert.Equal(Path.Combine(_game, "data_MelvorModLoader_windows_x86_64"), p.GetProperty("LoaderOut").GetString());
            Assert.Equal("win-x64", p.GetProperty("RuntimeIdentifier").GetString());
        }

        [Fact]
        public void Without_mi2_game_dir_a_mac_uses_the_game_in_its_default_steam_folder()
        {
            string home = Path.GetDirectoryName(_game)!;
            string steamGame = Path.Combine(home, "Library", "Application Support", "Steam", "steamapps", "common", "Melvor Idle 2");
            Directory.CreateDirectory(Path.Combine(steamGame, "Melvor2.app"));

            JsonElement p = Evaluate(gameDir: null, home: home, "-p:GameArch=arm64");

            Assert.Equal(Path.Combine(steamGame, "Melvor2.app", "Contents", "Resources", "data_GamesByMalcs.Melvor2_macos_arm64"),
                p.GetProperty("GameData").GetString());
        }

        [Fact]
        public void A_mac_install_builds_for_this_machines_cpu_unless_told_otherwise()
        {
            Directory.CreateDirectory(Path.Combine(_game, "Melvor2.app"));
            bool arm = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64;

            JsonElement p = Evaluate();

            Assert.Equal(arm ? "osx-arm64" : "osx-x64", p.GetProperty("RuntimeIdentifier").GetString());
        }

        [Fact]
        public void Without_mi2_game_dir_or_a_mac_steam_install_the_windows_default_is_used()
        {
            JsonElement p = Evaluate(gameDir: null, EmptyHome());

            Assert.Equal(@"F:\SteamLibrary\steamapps\common\Melvor Idle 2", p.GetProperty("GameDir").GetString());
        }

        [Fact]
        public void Mi2_game_dir_wins_over_the_mac_steam_install()
        {
            string home = EmptyHome();
            Directory.CreateDirectory(Path.Combine(home, "Library", "Application Support", "Steam", "steamapps", "common", "Melvor Idle 2", "Melvor2.app"));

            JsonElement p = Evaluate(_game, home);

            Assert.Equal(_game, p.GetProperty("GameDir").GetString());
        }

        [Fact]
        public void An_unknown_game_arch_stops_the_build_with_the_values_it_takes()
        {
            Directory.CreateDirectory(Path.Combine(_game, "Melvor2.app"));

            (int exitCode, string output) = Run(_game, EmptyHome(), "msbuild", Path.Combine("Loader", "Loader.csproj"), "-p:GameArch=x64");

            Assert.NotEqual(0, exitCode);
            Assert.Contains("GameArch must be arm64 or x86_64, not x64", output);
        }

        [Fact]
        public void Mi2_game_dir_set_to_melvor2_app_itself_stops_the_build_naming_mi2_game_dir()
        {
            string app = Path.Combine(_game, "Melvor2.app");
            Directory.CreateDirectory(Path.Combine(app, "Contents", "Resources", "data_GamesByMalcs.Melvor2_macos_arm64"));

            (int exitCode, string output) = Run(app, EmptyHome(), "msbuild", Path.Combine("Loader", "Loader.csproj"));

            Assert.NotEqual(0, exitCode);
            Assert.Contains("Set MI2_GAME_DIR to the game folder", output);
            Assert.Contains("not Melvor2.app itself", output);
        }

        [Fact]
        public void A_game_folder_without_the_game_stops_the_build_naming_mi2_game_dir()
        {
            (int exitCode, string output) = Run(_game, EmptyHome(), "msbuild", Path.Combine("Loader", "Loader.csproj"));

            Assert.NotEqual(0, exitCode);
            Assert.Contains("The game's DLLs are not in", output);
            Assert.Contains("Set MI2_GAME_DIR to the game folder", output);
        }

        [Fact]
        public void A_game_folder_with_the_game_passes_the_check()
        {
            string data = Path.Combine(_game, "Melvor2.app", "Contents", "Resources", "data_GamesByMalcs.Melvor2_macos_arm64");
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "GamesByMalcs.Melvor2.dll"), "");

            (int exitCode, string output) = Run(_game, EmptyHome(), "msbuild", Path.Combine("Loader", "Loader.csproj"), "-t:CheckGameData", "-p:GameArch=arm64");

            Assert.True(exitCode == 0, "the check failed:\n" + output);
        }

        // A HOME with no Steam install, so the real one on this machine can't change the result.
        string EmptyHome()
        {
            string home = Path.Combine(Path.GetDirectoryName(_game)!, "home");
            Directory.CreateDirectory(home);
            return home;
        }

        JsonElement Evaluate(params string[] extraArgs) => Evaluate(_game, EmptyHome(), extraArgs);

        // Evaluates Loader.csproj with the given MI2_GAME_DIR (unset when null) and HOME; nothing is built.
        static JsonElement Evaluate(string? gameDir, string home, params string[] extraArgs)
        {
            string[] args = new[] { "msbuild", Path.Combine("Loader", "Loader.csproj"),
                "-getProperty:GameDir", "-getProperty:GameData", "-getProperty:LoaderOut", "-getProperty:RuntimeIdentifier" };
            (int exitCode, string output) = Run(gameDir, home, [.. args, .. extraArgs]);
            Assert.True(exitCode == 0, "dotnet msbuild failed:\n" + output);
            return JsonDocument.Parse(output).RootElement.GetProperty("Properties");
        }

        static (int ExitCode, string Output) Run(string? gameDir, string home, params string[] args)
        {
            var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Repo.Root() };
            foreach (string arg in args) psi.ArgumentList.Add(arg);
            if (gameDir == null) psi.Environment.Remove("MI2_GAME_DIR");
            else psi.Environment["MI2_GAME_DIR"] = gameDir;
            psi.Environment["HOME"] = home;
            using Process run = Process.Start(psi)!;
            string output = run.StandardOutput.ReadToEnd();
            string errors = run.StandardError.ReadToEnd();
            run.WaitForExit();
            return (run.ExitCode, output + errors);
        }
    }
}
