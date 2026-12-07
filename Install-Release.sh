#!/bin/bash
# ABOUTME: Installs or updates Astrolabe Loader and every mod on the Mac game from the latest GitHub release, in one line:
# ABOUTME: curl -fsSL <this script's URL> | bash. Arguments after "bash -s --": --loader-only, or a zip URL to install.
# The GitHub repo whose releases hold the Mac zips.
RELEASES="Astrolabe-Melvor/loader"
GAME="${MI2_GAME_DIR:-$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2}"
APP="$GAME/Melvor2.app"

KIND=All
URL=""
for arg in "$@"; do
  case "$arg" in
    --loader-only) KIND=Loader ;;
    *) URL="$arg" ;;
  esac
done

if [ ! -d "$APP" ]; then
  echo "Melvor2.app was not found in \"$GAME\"."
  echo "Set MI2_GAME_DIR to your game folder (the one holding Melvor2.app) and run this again."
  exit 1
fi
# Only this game folder's Melvor2 counts; comm is the executable's path, so grep doesn't find itself.
if ps -axo comm= | grep -xF "$APP/Contents/MacOS/Melvor2" >/dev/null; then
  echo "Close Melvor Idle 2 first."
  exit 1
fi

if [ -z "$URL" ]; then
  echo "Looking up the latest release of $RELEASES..."
  if ! release="$(curl -fsSL "https://api.github.com/repos/$RELEASES/releases/latest")"; then
    echo "Could not reach GitHub to find the latest release."
    exit 1
  fi
  URL="$(printf '%s' "$release" | grep -oE "\"browser_download_url\": *\"[^\"]*/Astrolabe$KIND-Mac-[0-9.]+\.zip\"" \
    | head -1 | sed -E 's/.*"(https:[^"]+)"$/\1/')"
  if [ -z "$URL" ]; then
    echo "The latest release has no Astrolabe$KIND-Mac zip yet."
    exit 1
  fi
fi

TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
echo "Downloading $URL..."
# curl, unlike a browser, doesn't mark the file as downloaded (com.apple.quarantine), so neither are the files unpacked
# from it, and Gatekeeper leaves the loader alone.
if ! curl -fsSL -o "$TMP/astrolabe.zip" "$URL"; then
  echo "Could not download $URL."
  exit 1
fi
# ditto adds the zip's files into Melvor2.app and next to it; Finder would replace the app instead.
if ! ditto -x -k "$TMP/astrolabe.zip" "$GAME"; then
  echo "Could not unpack the zip into \"$GAME\"."
  exit 1
fi

echo
echo "Installed. Start the game from Steam; a green \"Astrolabe Loader\" tag shows top-left. F1 opens the Mods menu (hold fn too if your keyboard settings need it)."
