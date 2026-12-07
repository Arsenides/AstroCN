# Tests

## Loader.Tests: logic that does not need the game

```
dotnet test Tests/Loader.Tests
```

Runs on Windows, Linux and macOS with only the .NET 10 SDK. The game does not
need to be installed.

`Loader.csproj` compiles against the game's `GodotSharp.dll` and
`GamesByMalcs.Melvor2.dll`, so the test project does not reference it. Instead,
logic that touches neither Godot nor the game lives in its own file under
`Loader/`, and `Loader.Tests.csproj` compiles that file directly with
`<Compile Include>`. To test more loader logic, move it into such a file and
add the file to the test project.

The tests use real files in a temp folder, not mocks. For example,
`GameDataFolderTests` lays out a game folder with `data_*` folders and checks
which one the loader picks.

## Launching the game: manual checklist

The rest of the loader (starting Godot, loading mods, the Mods menu) only runs
inside the game, so a real launch is how it gets checked. Before a release,
on each platform you changed:

1. Install the loader into the game folder: `Install.cmd` on Windows, the
   Linux zip from `Package.cmd` on Linux. On Mac, publish into the bundle and
   write `override.cfg` in `Melvor2.app/Contents/MacOS/` (the same three lines
   `Install.cmd` writes). The build finds the game in Steam's default folder;
   set `MI2_GAME_DIR` to the folder holding `Melvor2.app` if it is elsewhere:
   ```
   GAME="$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2"
   dotnet publish Loader/Loader.csproj -c Release \
     -o "$GAME/Melvor2.app/Contents/Resources/data_MelvorModLoader_macos_arm64"
   ```
2. Start the game from Steam.
3. Open `AstrolabeLoader.log`, which is written next to the `mods` folder:
   the game folder on Windows and Linux, the folder holding `Melvor2.app`
   on Mac. Check that:
   - it has `Game started from` followed by the game's data folder for this
     platform and CPU (for example `..._windows_x86_64`, or `..._macos_arm64`
     on Apple Silicon);
   - it has no `Could not start`.
4. In the game, check the green "Astrolabe Loader" tag top-left, then press F1
   (on a Mac, with fn held if the keyboard settings need it) and check that the
   Mods menu opens and lists the installed mods.
5. In the Mods menu, check that "Open mods folder" opens the `mods` folder
   from step 3, and "Open log" opens the log from step 3.
