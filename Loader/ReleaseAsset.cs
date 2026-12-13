using System.Text.RegularExpressions;

namespace MelvorModLoader
{
    /// <summary>
    /// Reads a GitHub release zip's name as the loader or mod it updates and that version, for the update check.
    /// Touches neither Godot nor the game, so Tests/Loader.Tests compiles this file directly.
    /// </summary>
    internal static class ReleaseAsset
    {
        // "Astrolabe<Name>-<version>.zip". The -Linux- and -Mac- zips have the platform where the version goes, so they
        // don't match: they carry the same versions as the Windows zips. The All zip bundles the others, so it is skipped.
        internal static (string Name, string Version)? Parse(string fileName)
        {
            Match m = Regex.Match(fileName, @"^Astrolabe([A-Za-z]+)-(\d+(?:\.\d+){1,3})\.zip$");
            if (!m.Success || m.Groups[1].Value == "All") return null;
            return (m.Groups[1].Value, m.Groups[2].Value);
        }
    }
}
