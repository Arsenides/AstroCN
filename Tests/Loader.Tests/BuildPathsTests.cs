// ABOUTME: Tests the build's game paths (GameData, LoaderOut, RuntimeIdentifier) for Windows and Mac game installs.
// ABOUTME: Runs dotnet msbuild -getProperty on Loader.csproj against temp folders laid out like each install.
using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;

namespace MelvorModLoader.Tests
{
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

        JsonElement Evaluate(params string[] extraArgs) => Evaluate(_game, home: null, extraArgs);

        // Evaluates Loader.csproj with the given MI2_GAME_DIR (unset when null) and HOME; nothing is built.
        static JsonElement Evaluate(string? gameDir, string? home, params string[] extraArgs)
        {
            var psi = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = RepoRoot() };
            foreach (string arg in new[] { "msbuild", Path.Combine("Loader", "Loader.csproj"), "-getProperty:GameData", "-getProperty:LoaderOut", "-getProperty:RuntimeIdentifier" })
                psi.ArgumentList.Add(arg);
            foreach (string arg in extraArgs) psi.ArgumentList.Add(arg);
            if (gameDir == null) psi.Environment.Remove("MI2_GAME_DIR");
            else psi.Environment["MI2_GAME_DIR"] = gameDir;
            if (home != null) psi.Environment["HOME"] = home;
            using Process run = Process.Start(psi)!;
            string output = run.StandardOutput.ReadToEnd();
            string errors = run.StandardError.ReadToEnd();
            run.WaitForExit();
            Assert.True(run.ExitCode == 0, $"dotnet msbuild failed:\n{output}\n{errors}");
            return JsonDocument.Parse(output).RootElement.GetProperty("Properties");
        }

        static string RepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(dir, "global.json")))
                dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("No global.json above " + AppContext.BaseDirectory);
            return dir;
        }
    }
}
