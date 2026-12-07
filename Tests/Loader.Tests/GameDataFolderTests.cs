// ABOUTME: Tests how the loader finds the game's data folder (the data_* folder holding GamesByMalcs.Melvor2.dll).
// ABOUTME: Each test builds a real game folder layout in a temp directory.
using System;
using System.IO;
using MelvorModLoader;
using Xunit;

namespace MelvorModLoader.Tests
{
    public sealed class GameDataFolderTests : IDisposable
    {
        readonly string _game = Path.Combine(Path.GetTempPath(), "LoaderTests-" + Guid.NewGuid().ToString("N"));

        public GameDataFolderTests() => Directory.CreateDirectory(_game);

        public void Dispose() => Directory.Delete(_game, recursive: true);

        string DataFolder(string name, bool withGameDll)
        {
            string dir = Path.Combine(_game, name);
            Directory.CreateDirectory(dir);
            if (withGameDll) File.WriteAllText(Path.Combine(dir, "GamesByMalcs.Melvor2.dll"), "");
            return dir;
        }

        [Fact]
        public void Finds_the_data_folder_that_holds_the_game_dll()
        {
            string expected = DataFolder("data_GamesByMalcs.Melvor2_windows_x86_64", withGameDll: true);

            Assert.Equal(expected, GameDataFolder.Locate(_game));
        }

        [Fact]
        public void Skips_data_folders_without_the_game_dll()
        {
            DataFolder("data_MelvorModLoader_windows_x86_64", withGameDll: false);
            string expected = DataFolder("data_GamesByMalcs.Melvor2_windows_x86_64", withGameDll: true);

            Assert.Equal(expected, GameDataFolder.Locate(_game));
        }

        [Fact]
        public void Ignores_folders_without_the_data_prefix()
        {
            DataFolder("mods", withGameDll: true);

            Assert.Throws<DirectoryNotFoundException>(() => GameDataFolder.Locate(_game));
        }

        [Fact]
        public void Says_to_install_into_the_game_folder_when_no_data_folder_holds_the_game_dll()
        {
            DataFolder("data_MelvorModLoader_windows_x86_64", withGameDll: false);

            var e = Assert.Throws<DirectoryNotFoundException>(() => GameDataFolder.Locate(_game));
            Assert.Equal("No GamesByMalcs.Melvor2.dll next to the loader. Install the loader into the game folder.", e.Message);
        }
    }
}
