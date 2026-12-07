// ABOUTME: Finds the game's data folder: the data_* folder in the game folder that holds the game's DLL.
// ABOUTME: Touches neither Godot nor the game, so Tests/Loader.Tests compiles this file directly.
using System.IO;

namespace MelvorModLoader
{
    internal static class GameDataFolder
    {
        internal const string GameAssembly = "GamesByMalcs.Melvor2";

        internal static string Locate(string gameFolder)
        {
            foreach (string dir in Directory.GetDirectories(gameFolder, "data_*"))
                if (File.Exists(Path.Combine(dir, GameAssembly + ".dll")))
                    return dir;
            throw new DirectoryNotFoundException($"No {GameAssembly}.dll next to the loader. Install the loader into the game folder.");
        }
    }
}
