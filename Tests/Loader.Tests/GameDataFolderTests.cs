using System;
using System.IO;
using System.Runtime.InteropServices;
using MelvorModLoader;
using Xunit;

namespace MelvorModLoader.Tests
{
    /// <summary>
    /// Tests how the loader finds the game's data folder (the data_* folder holding GamesByMalcs.Melvor2.dll). Each
    /// test builds a real game folder layout in a temp directory.
    /// </summary>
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

            Assert.Equal(expected, GameDataFolder.Locate(_game, Architecture.X64));
        }

        [Theory]
        [InlineData(Architecture.Arm64, "data_GamesByMalcs.Melvor2_macos_arm64")]
        [InlineData(Architecture.X64, "data_GamesByMalcs.Melvor2_macos_x86_64")]
        public void Picks_the_data_folder_for_the_process_architecture_when_the_game_ships_several(Architecture arch, string expectedName)
        {
            DataFolder("data_GamesByMalcs.Melvor2_macos_arm64", withGameDll: true);
            DataFolder("data_GamesByMalcs.Melvor2_macos_x86_64", withGameDll: true);

            Assert.Equal(Path.Combine(_game, expectedName), GameDataFolder.Locate(_game, arch));
        }

        [Fact]
        public void Skips_the_process_architecture_folder_when_it_lacks_the_game_dll()
        {
            DataFolder("data_MelvorModLoader_macos_arm64", withGameDll: false);
            string expected = DataFolder("data_GamesByMalcs.Melvor2_macos_x86_64", withGameDll: true);

            Assert.Equal(expected, GameDataFolder.Locate(_game, Architecture.Arm64));
        }

        [Fact]
        public void Takes_the_only_game_data_folder_when_none_matches_the_process_architecture()
        {
            string expected = DataFolder("data_GamesByMalcs.Melvor2_linuxbsd_x86_64", withGameDll: true);

            Assert.Equal(expected, GameDataFolder.Locate(_game, Architecture.Arm64));
        }

        [Fact]
        public void Skips_data_folders_without_the_game_dll()
        {
            DataFolder("data_MelvorModLoader_windows_x86_64", withGameDll: false);
            string expected = DataFolder("data_GamesByMalcs.Melvor2_windows_x86_64", withGameDll: true);

            Assert.Equal(expected, GameDataFolder.Locate(_game, Architecture.X64));
        }

        [Fact]
        public void Ignores_folders_without_the_data_prefix()
        {
            DataFolder("mods", withGameDll: true);

            Assert.Throws<DirectoryNotFoundException>(() => GameDataFolder.Locate(_game, Architecture.X64));
        }

        [Fact]
        public void Says_to_install_into_the_game_folder_when_no_data_folder_holds_the_game_dll()
        {
            DataFolder("data_MelvorModLoader_windows_x86_64", withGameDll: false);

            var e = Assert.Throws<DirectoryNotFoundException>(() => GameDataFolder.Locate(_game, Architecture.X64));
            Assert.Equal("No GamesByMalcs.Melvor2.dll next to the loader. Install the loader into the game folder.", e.Message);
        }
    }
}
