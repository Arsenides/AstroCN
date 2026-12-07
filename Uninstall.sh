#!/bin/bash
# ABOUTME: Removes the loader from the Mac game: override.cfg and the loader folders in Melvor2.app.
# ABOUTME: The game runs untouched again. Your mods folder is kept.
GAME="${MI2_GAME_DIR:-$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2}"
APP="$GAME/Melvor2.app"
if [ ! -d "$APP" ]; then
  echo "Melvor2.app was not found in \"$GAME\"."
  echo "Set MI2_GAME_DIR to your game folder and run this again."
  exit 1
fi
rm -f "$APP/Contents/MacOS/override.cfg"
rm -rf "$APP/Contents/Resources/data_MelvorModLoader_macos_"*
echo "Loader removed. The mods folder was left in place."
