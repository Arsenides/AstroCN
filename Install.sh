#!/bin/bash
# Builds the loader into the Mac game's Melvor2.app, writes override.cfg, then builds every mod under Mods/.
# Mac counterpart of Install.cmd; set MI2_GAME_DIR when the game is not in the default Steam folder.
GAME="${MI2_GAME_DIR:-$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2}"
APP="$GAME/Melvor2.app"
if [ ! -d "$APP" ]; then
  echo "Melvor2.app was not found in \"$GAME\"."
  echo "Set MI2_GAME_DIR to your game folder and run this again."
  exit 1
fi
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
if game_running; then
  echo "Close Melvor Idle 2 first."
  exit 1
fi
if ! command -v dotnet >/dev/null; then
  echo "The .NET 10 SDK is needed: https://dotnet.microsoft.com/download"
  exit 1
fi
REPO="$(cd "$(dirname "$0")" && pwd)"

echo "Building the loader..."
# The build picks the loader folder for this Mac's CPU (or GameArch); ask it rather than work the path out twice.
LOADER="$(dotnet msbuild "$REPO/Loader/Loader.csproj" -getProperty:LoaderOut "-p:GameDir=$GAME")" || { echo "$LOADER"; echo "Loader build failed."; exit 1; }
# Publishing and deleting below only ever happen in a loader folder inside this game's bundle.
case "$LOADER" in
  "$APP/Contents/Resources/data_MelvorModLoader_macos_"*) ;;
  *) echo "The build gave an unexpected loader folder: \"$LOADER\"."; echo "Loader build failed."; exit 1 ;;
esac
if ! dotnet publish "$REPO/Loader/Loader.csproj" -c Release -o "$LOADER" "-p:GameDir=$GAME" -nologo -v:minimal; then
  echo "Loader build failed."
  exit 1
fi
# createdump (the runtime's crash-dump helper) is never used.
rm -f "$LOADER/createdump"

printf '[dotnet]\n\nproject/assembly_name="MelvorModLoader"\n' > "$APP/Contents/MacOS/override.cfg"
sign_game_again
mkdir -p "$GAME/mods"

# Action Queue was renamed to Course in 0.6; a newer source zip unpacked over an older one still has its source, which
# would be built and loaded next to Course. Its old DLL never needs dropping: the loader doesn't load it.
if [ -f "$REPO/Mods/ActionQueue/ActionQueue.csproj" ]; then rm -rf "$REPO/Mods/ActionQueue"; fi

# No mods means no builds, not one for the unmatched pattern.
shopt -s nullglob
for project in "$REPO"/Mods/*/*.csproj; do
  mod="$(basename "$(dirname "$project")")"
  echo "Building $mod..."
  if ! dotnet build "$project" -c Release "-p:GameDir=$GAME" -nologo -v:minimal; then
    echo "$mod failed to build."
    exit 1
  fi
done

echo
echo "Installed. Start the game from Steam; a green \"Astrolabe Loader\" tag shows top-left. F1 opens the Mods menu (hold fn too if your keyboard settings need it)."
echo "After a game update, run this again: until then macOS calls the game damaged and won't open it."
