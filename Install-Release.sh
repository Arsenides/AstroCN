#!/bin/bash
# Installs or updates Astrolabe Loader and every mod on the Mac game from the latest GitHub release, in one line:
# curl -fsSL <this script's URL> | bash. Arguments after "bash -s --": --loader-only, or a zip's path or URL.
#
# Assumptions:
# - Release versions are plain numbers (1.2.3); the latest-release lookup skips pre-releases, as GitHub's does.
# - An update unpacks over the old install: files a newer release no longer has are left in place.
# - ASTROLABE_RELEASE_API, when set, is read instead of the GitHub latest-release URL below (a fork's, or a saved
#   reply in GitHub's format), so a release can be checked before it is the latest.

# Everything runs from main, called on the last line, so a download cut short runs nothing.
main() {
  local releases="Astrolabe-Melvor/loader"
  local api="${ASTROLABE_RELEASE_API:-https://api.github.com/repos/$releases/releases/latest}"
  GAME="${MI2_GAME_DIR:-$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2}"
  APP="$GAME/Melvor2.app"

  local kind=All url="" arg
  for arg in "$@"; do
    case "$arg" in
      --loader-only) kind=Loader ;;
      -*) echo "Unknown option $arg. The one option is --loader-only."; exit 1 ;;
      *://*) url="$arg" ;;
      *)
        if [ ! -f "$arg" ]; then echo "No zip at \"$arg\"."; exit 1; fi
        url="file://$(cd "$(dirname "$arg")" && pwd)/$(basename "$arg")"
        ;;
    esac
  done

  if [ ! -d "$APP" ]; then
    echo "Melvor2.app was not found in \"$GAME\"."
    echo "Set MI2_GAME_DIR to your game folder (the one holding Melvor2.app) and run this again."
    exit 1
  fi
  if game_running; then
    echo "Close Melvor Idle 2 first."
    exit 1
  fi

  if [ -z "$url" ]; then
    echo "Looking up the latest release..."
    local release
    if ! release="$(curl -fsSL "$api")"; then
      echo "Could not read the latest release from $api."
      echo "Check the connection; GitHub also refuses a network that asked too often in the last hour."
      exit 1
    fi
    url="$(printf '%s' "$release" | grep -oE "\"browser_download_url\": *\"[^\"]*/Astrolabe$kind-Mac-[0-9.]+\.zip\"" \
      | head -1 | sed -E 's/.*"([^"]+)"$/\1/')"
    if [ -z "$url" ]; then
      echo "The latest release has no Astrolabe$kind-Mac zip yet."
      exit 1
    fi
  fi

  TMP="$(mktemp -d)"
  trap 'rm -rf "$TMP"' EXIT
  echo "Downloading $url..."
  # curl, unlike a browser, doesn't mark the file as downloaded (com.apple.quarantine), so neither are the files
  # unpacked from it. That holds for a zip a browser already marked, too. Marked files would still load: the loader's
  # native libraries are notarized, the game allows libraries signed by others, and it reads the DLLs as data.
  if ! curl -fsSL -o "$TMP/astrolabe.zip" "$url"; then
    echo "Could not download $url."
    exit 1
  fi
  # ditto adds the zip's files into Melvor2.app and next to it; Finder would replace the app instead.
  if ! ditto -x -k "$TMP/astrolabe.zip" "$GAME"; then
    echo "Could not unpack the zip into \"$GAME\"."
    exit 1
  fi
  sign_game_again

  echo
  echo "Installed. Start the game from Steam; a green \"Astrolabe Loader\" tag shows top-left. F1 opens the Mods menu (hold fn too if your keyboard settings need it)."
  echo "After a game update, run this install line again: until then macOS calls the game damaged and won't open it."
}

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

main "$@"
