using System;
using System.IO;

namespace MelvorModLoader.Tests
{
    /// <summary>
    /// Finds the repo's root folder from the test binaries, for tests that run the build or the repo's scripts. The
    /// root is the first folder above the test output that holds Loader/Loader.csproj.
    /// </summary>
    internal static class Repo
    {
        internal static string Root()
        {
            string dir = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(dir, "Loader", "Loader.csproj")))
                dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("No Loader/Loader.csproj above " + AppContext.BaseDirectory);
            return dir;
        }
    }
}
