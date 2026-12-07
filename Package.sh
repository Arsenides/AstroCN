#!/bin/bash
# ABOUTME: Builds the Mac release zips into dist/ (or the folder given): the loader alone, and the loader with every mod.
# ABOUTME: Each zip mirrors the game folder (Melvor2.app/Contents/..., mods/), so ditto -x -k unpacks it into place.
GAME="${MI2_GAME_DIR:-$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2}"
# The zips hold only the arm64 loader folder, for Apple Silicon Macs.
ARCH=arm64
if [ ! -f "$GAME/Melvor2.app/Contents/Resources/data_GamesByMalcs.Melvor2_macos_$ARCH/GamesByMalcs.Melvor2.dll" ]; then
  echo "The Mac game was not found in \"$GAME\". The build needs its DLLs; set MI2_GAME_DIR to your game folder."
  exit 1
fi
if ! command -v dotnet >/dev/null; then
  echo "The .NET 10 SDK is needed: https://dotnet.microsoft.com/download"
  exit 1
fi
REPO="$(cd "$(dirname "$0")" && pwd)"
DIST="${1:-$REPO/dist}"
mkdir -p "$DIST"
DIST="$(cd "$DIST" && pwd)"
# Only this script's own old zips go: dist/ may also hold the Windows and Linux ones from Package.cmd.
rm -f "$DIST"/AstrolabeLoader-Mac-*.zip "$DIST"/AstrolabeAll-Mac-*.zip
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT

# Zips a folder's contents, so the zip unpacks straight into the game folder.
zip_folder() {
  (cd "$1" && zip -qrX "$2" . -x '*.DS_Store') || { echo "Could not zip $2."; exit 1; }
}

VERSION="$(dotnet msbuild "$REPO/Loader/Loader.csproj" -getProperty:Version)" || { echo "$VERSION"; exit 1; }

# ---- the loader ----
L="$STAGE/loader"
LOADER="$L/Melvor2.app/Contents/Resources/data_MelvorModLoader_macos_$ARCH"
echo "Building Astrolabe Loader $VERSION for Mac..."
if ! dotnet publish "$REPO/Loader/Loader.csproj" -c Release -o "$LOADER" "-p:GameDir=$GAME" "-p:GameArch=$ARCH" -nologo -v:quiet; then
  echo "Loader build failed."
  exit 1
fi
# createdump (the runtime's crash-dump helper) is never used.
rm -f "$LOADER/createdump"
mkdir -p "$L/Melvor2.app/Contents/MacOS" "$L/mods"
printf '[dotnet]\n\nproject/assembly_name="MelvorModLoader"\n' > "$L/Melvor2.app/Contents/MacOS/override.cfg"
cp "$REPO/Release-README-Loader.txt" "$L/Astrolabe Loader README.txt"
zip_folder "$L" "$DIST/AstrolabeLoader-Mac-$VERSION.zip"

# ---- everything: the loader plus every mod, built against the loader just staged ----
ALL="$STAGE/all"
cp -R "$L" "$ALL"
# No mods means no builds, not one for the unmatched pattern.
shopt -s nullglob
for project in "$REPO"/Mods/*/*.csproj; do
  dir="$(dirname "$project")"
  mod="$(basename "$dir")"
  echo "Building $mod..."
  if ! dotnet build "$project" -c Release "-p:GameDir=$GAME" "-p:GameArch=$ARCH" "-p:LoaderOut=$LOADER" \
      "-p:OutputPath=$ALL/mods/$mod/" -nologo -v:quiet; then
    echo "$mod failed to build."
    exit 1
  fi
  if [ -f "$dir/README.md" ]; then cp "$dir/README.md" "$ALL/mods/$mod/README.md"; fi
done
zip_folder "$ALL" "$DIST/AstrolabeAll-Mac-$VERSION.zip"

echo
echo "Zips in $DIST:"
ls "$DIST"/*-Mac-"$VERSION".zip
