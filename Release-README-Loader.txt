Astrolabe Loader - mod loader for Melvor Idle 2
==============================================

Needs game 0.11.9 or later. Update the game in Steam first.

WHICH ZIP
- Windows: AstrolabeLoader-<version>.zip (or AstrolabeAll-<version>.zip for everything).
- Linux and Steam Deck, native game: the -Linux- zips.
- Linux or Steam Deck with the game running through Proton (Properties > Compatibility): the Windows zips.
- Mac with Apple Silicon (M1 or later): the -Mac- zips.
The mod zips are the same on every system.

INSTALL
1. Close the game. Open its folder: Steam > right-click Melvor Idle 2 > Manage > Browse local files.
   Steam Deck: do this in Desktop Mode.
2. Extract this zip there, so "override.cfg" sits next to the game's program (Melvor2.exe on Windows) and
   its "data_GamesByMalcs.Melvor2_..." folder.
3. Start the game. A green "Astrolabe Loader" tag shows in the top-left corner; F1 opens the Mods menu.
   On the Deck the mods work in Game Mode too; F1 and the other keys need a keyboard or Steam Input bindings.

INSTALL ON MAC
1. Close the game.
2. Open Terminal, paste this line and press Return:
   curl -fsSL https://raw.githubusercontent.com/Astrolabe-Melvor/loader/main/Install-Release.sh | bash
   It installs the loader and every mod from the latest release. Paste it again to update.
   For the loader alone, end the line with "bash -s -- --loader-only" instead of "bash".
   If the game is in another Steam library, put MI2_GAME_DIR="<the folder holding Melvor2.app>" before "bash".
3. Start the game. A green "Astrolabe Loader" tag shows in the top-left corner; F1 opens the Mods menu
   (hold fn too if your keyboard settings need it).
   macOS takes some F-keys for itself (Mission Control, for example). If a mod's key does nothing, turn that
   shortcut off in System Settings > Keyboard > Keyboard Shortcuts, or change the mod's key in the Mods menu.

INSTALL ON MAC WITHOUT THE INSTALL LINE
Close the game, then either:
- Unpack the zip with one command in Terminal. It adds the zip's files to the game and replaces the old ones:
     ditto -x -k ~/Downloads/<the zip's name> "$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2"
  (For another Steam library, put the folder holding Melvor2.app in the quotes.)
- Or copy it in by hand in Finder:
  1. Double-click the zip to unpack it, and open the game folder (Steam > right-click Melvor Idle 2 > Manage >
     Browse local files).
  2. Right-click the unpacked "Melvor2.app" > Show Package Contents, select "Contents" and press Command-C.
     Right-click the game's "Melvor2.app" > Show Package Contents, press Command-V and choose Merge.
  3. Select the unpacked "mods" folder, press Command-C, then Command-V in the game folder, and choose Merge if asked.
  Copy and paste; do not drag. A drag offers only Replace, and so does pasting "Melvor2.app" itself. Replace deletes
  the game's own files, or your mod settings. Merge keeps the newer copy of each file, so going back to an older
  version needs the ditto line or the install line.

MODS
Each mod zip extracts into the game folder the same way and lands in "mods/<ModName>/".
On Mac, give a downloaded mod zip's path to the install line: end it with "bash -s -- " and the path, for example
   curl -fsSL https://raw.githubusercontent.com/Astrolabe-Melvor/loader/main/Install-Release.sh | bash -s -- ~/Downloads/SomeMod.zip
or unpack it with the ditto line or by hand, as in INSTALL ON MAC WITHOUT THE INSTALL LINE (step 3 only).
Astrolabe mods also run on Melvor Mod Loader, and Melvor Mod Loader mods run here. Install one loader, not both:
both use the same "data_MelvorModLoader_..." folder so mods made for either load on either.

UNINSTALL
Delete "override.cfg" and the folder "data_MelvorModLoader_windows_x86_64"
(on Linux, "data_MelvorModLoader_linuxbsd_x86_64"). The game then runs untouched. Your "mods" folder can stay.
On Mac both are inside the game: right-click Melvor2.app > Show Package Contents, then delete
"Contents/MacOS/override.cfg" and "Contents/Resources/data_MelvorModLoader_macos_arm64".

THE MODS MENU (F1)
- Each mod's version and whether it is working. Hover a status for details.
- Every mod window and its key; click a key to change it.
- Updates: once a day it checks GitHub for newer versions and lists them. Nothing is downloaded by itself.
- Report a bug: copies a report with your versions and the log (AstrolabeLoader.log in the game folder), ready to paste into GitHub or Discord.
Each mod window has Help and a Tour in its title bar.

UPDATING
Close the game, extract the new zips over the old ones. Your settings in "mods" are kept.
On Mac, close the game and paste the install line again, or repeat the steps without it.

AFTER A GAME UPDATE
The loader's tag in the top-left says when the game updated and which mods may be affected.
If the game does not start, delete "override.cfg" and wait for an updated loader.
On Mac, "override.cfg" is inside the game: right-click Melvor2.app > Show Package Contents > Contents > MacOS.
If the green tag is gone after a game update, close the game and paste the install line again.

Not affiliated with Games by Malcs or Jagex. Source: https://github.com/Astrolabe-Melvor/loader
Nexus Mods: https://www.nexusmods.com/melvoridle2/mods/55
