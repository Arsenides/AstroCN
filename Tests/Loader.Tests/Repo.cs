// ABOUTME: Finds the repo's root folder from the test binaries, for tests that run the build or the repo's scripts.
// ABOUTME: The root is the first folder above the test output that holds global.json.
using System;
using System.IO;

namespace MelvorModLoader.Tests
{
    internal static class Repo
    {
        internal static string Root()
        {
            string dir = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(dir, "global.json")))
                dir = Path.GetDirectoryName(dir) ?? throw new DirectoryNotFoundException("No global.json above " + AppContext.BaseDirectory);
            return dir;
        }
    }
}
