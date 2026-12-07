// ABOUTME: Where the game's mods folder is, worked out from the game executable's path.
// ABOUTME: Touches neither Godot nor the game, so Tests/Loader.Tests compiles this file directly.
using System.IO;

namespace Astrolabe.UI;

/// <summary>The one mods folder the loader and every copy of the kit agree on.</summary>
static class ModsPath
{
    // Next to the executable, except on Mac, where the executable sits in X.app/Contents/MacOS: then next to X.app,
    // so the mods stay outside the app bundle, in the game's Steam folder.
    public static string ForExecutable(string executablePath)
    {
        string folder = Path.GetDirectoryName(executablePath) ?? ".";
        DirectoryInfo macOS = new(folder);
        if (macOS.Name == "MacOS" && macOS.Parent is { Name: "Contents" } contents
            && contents.Parent is { } app && app.Name.EndsWith(".app", System.StringComparison.Ordinal))
            folder = app.Parent?.FullName ?? folder;
        return Path.Combine(folder, "mods");
    }
}
