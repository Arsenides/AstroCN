using System;
using System.IO;
using System.Runtime.InteropServices;

namespace MelvorModLoader
{
    /// <summary>
    /// Finds the game's data folder: the data_* folder in the game folder that holds the game's DLL. Touches neither
    /// Godot nor the game, so Tests/Loader.Tests compiles this file directly.
    /// </summary>
    internal static class GameDataFolder
    {
        internal const string GameAssembly = "GamesByMalcs.Melvor2";

        // The Mac game is universal: one data folder per CPU, and .NET refuses the other CPU's game DLL.
        // Prefer the folder for this process's CPU, else take any folder with the game (one per platform elsewhere).
        // The game ships only arm64 and x86_64 builds, so any CPU other than Arm64 looks for _x86_64.
        internal static string Locate(string gameFolder, Architecture arch)
        {
            string[] dirs = Directory.GetDirectories(gameFolder, "data_*");
            string suffix = arch == Architecture.Arm64 ? "_arm64" : "_x86_64";
            foreach (string dir in dirs)
                if (dir.EndsWith(suffix, StringComparison.Ordinal) && HasGame(dir))
                    return dir;
            foreach (string dir in dirs)
                if (HasGame(dir))
                    return dir;
            throw new DirectoryNotFoundException($"No {GameAssembly}.dll next to the loader. Install the loader into the game folder.");
        }

        static bool HasGame(string dir) => File.Exists(Path.Combine(dir, GameAssembly + ".dll"));
    }
}
