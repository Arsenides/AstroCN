#!/bin/bash
# Removes the loader from the Mac game: override.cfg and the loader folders in Melvor2.app.
# The game runs without mods again, signed again on this Mac (see sign_game_again). Your mods folder is kept.
GAME="${MI2_GAME_DIR:-$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2}"
APP="$GAME/Melvor2.app"
# Only this game folder's Melvor2 counts: a game started from another folder does not use these files. Folders are
# compared resolved, so a trailing "/" or a symlink in MI2_GAME_DIR or in the path the game was started by still match.
game_running() {
  local macos pid exe
  macos="$(cd "$APP/Contents/MacOS" 2>/dev/null && pwd -P)" || return 1
  for pid in $(pgrep -x Melvor2); do
    exe="$(ps -o comm= -p "$pid")"
    if [ "$(cd "$(dirname "$exe")" 2>/dev/null && pwd -P)" = "$macos" ]; then return 0; fi
  done
  return 1
}

# Melvor2.app's signature seals every file in it, so once the loader's files go in (or come out) macOS calls the game
# damaged and won't open it. Signing it again on this Mac, keeping the game's entitlements, makes it whole again; a
# game update or Steam's Verify integrity brings back the game's own signature. Once someone cancels the "damaged"
# dialog, macOS refuses that Melvor2.app folder from then on, even signed again, so a copy of it takes its place (on
# APFS, as Macs format their disks, a clone that takes no time or space).
sign_game_again() {
  local out
  if ! out="$(/usr/bin/codesign --force --deep --sign - --preserve-metadata=entitlements,flags,runtime "$APP" 2>&1)"; then
    echo "$out"
    echo "Could not sign Melvor2.app again, so macOS won't open the game. Use Steam's Verify integrity, then run this again."
    exit 1
  fi
  rm -rf "$APP.copy" "$APP.old"
  if ! cp -c -R "$APP" "$APP.copy" 2>/dev/null; then
    rm -rf "$APP.copy"
    if ! cp -R "$APP" "$APP.copy"; then
      rm -rf "$APP.copy"
      echo "Could not copy Melvor2.app next to itself. Check there is room on the disk, then run this again."
      exit 1
    fi
  fi
  if ! mv "$APP" "$APP.old" || ! mv "$APP.copy" "$APP"; then
    if [ ! -d "$APP" ]; then mv "$APP.old" "$APP"; fi
    rm -rf "$APP.copy"
    echo "Could not put the copy of Melvor2.app in place. Run this again."
    exit 1
  fi
  rm -rf "$APP.old"
  echo "Signed Melvor2.app again on this Mac, since macOS won't open it once its files change."
}
if [ ! -d "$APP" ]; then
  echo "Melvor2.app was not found in \"$GAME\"."
  echo "Set MI2_GAME_DIR to your game folder and run this again."
  exit 1
fi
if game_running; then
  echo "Close Melvor Idle 2 first."
  exit 1
fi
rm -f "$APP/Contents/MacOS/override.cfg"
rm -rf "$APP/Contents/Resources/data_MelvorModLoader_macos_"*
sign_game_again
echo "Loader removed. The mods folder was left in place. Steam's Verify integrity gives the game back its own signature."
