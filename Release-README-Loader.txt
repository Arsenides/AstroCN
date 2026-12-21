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
   curl -fsSL https://raw.githubusercontent.com/Arsenides/AstroCN/main/Install-Release.sh | bash
   It installs the loader and every mod from the latest release. Paste it again to update, and after every
   game update (see IF MACOS SAYS THE GAME IS DAMAGED).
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
Either way, then paste the line in IF MACOS SAYS THE GAME IS DAMAGED: without it macOS won't open the game.

MODS
Each mod zip extracts into the game folder the same way and lands in "mods/<ModName>/".
On Mac, give a downloaded mod zip's path to the install line: end it with "bash -s -- " and the path, for example
   curl -fsSL https://raw.githubusercontent.com/Arsenides/AstroCN/main/Install-Release.sh | bash -s -- ~/Downloads/SomeMod.zip
or unpack it with the ditto line or by hand, as in INSTALL ON MAC WITHOUT THE INSTALL LINE (step 3 only).
Astrolabe mods also run on Melvor Mod Loader, and Melvor Mod Loader mods run here. Install one loader, not both:
both use the same "data_MelvorModLoader_..." folder so mods made for either load on either.

UNINSTALL
Delete "override.cfg" and the folder "data_MelvorModLoader_windows_x86_64"
(on Linux, "data_MelvorModLoader_linuxbsd_x86_64"). The game then runs untouched. Your "mods" folder can stay.
On Mac both are inside the game: right-click Melvor2.app > Show Package Contents, then delete
"Contents/MacOS/override.cfg" and "Contents/Resources/data_MelvorModLoader_macos_arm64", and paste the line in
IF MACOS SAYS THE GAME IS DAMAGED. Steam's Verify integrity (right-click Melvor Idle 2 > Properties > Installed Files)
then gives the game back its own signature.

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
On Mac, close the game and paste the install line again after every game update, before you play. Without it
macOS says the game is damaged (see below), or the green tag is gone.

IF MACOS SAYS THE GAME IS DAMAGED
"Melvor2.app is damaged and can't be opened": click Cancel, never Move to Trash, which deletes the game.
The game is fine. macOS checks that the game's files are the ones its developer signed, and the loader adds files,
so the install line signs the game again on your Mac. A game update or Steam's Verify integrity brings back the
developer's signature without the loader's files in it, and macOS refuses the game until it is signed again.
Close the game and paste the install line again. After unpacking a zip by hand, paste this line instead:
   cd "$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2" && codesign --force --deep --sign - --preserve-metadata=entitlements,flags,runtime Melvor2.app && cp -c -R Melvor2.app Melvor2.app.copy && mv Melvor2.app Melvor2.app.old && mv Melvor2.app.copy Melvor2.app && rm -rf Melvor2.app.old
(For another Steam library, put the folder holding Melvor2.app in the quotes.) It signs the game again and puts a
copy of it in place of the old one, since macOS keeps refusing a game once someone has clicked Cancel.

Not affiliated with Games by Malcs or Jagex. Source: https://github.com/Arsenides/AstroCN (fork of Astrolabe-Melvor/loader)
Nexus Mods: https://www.nexusmods.com/melvoridle2/mods/55
