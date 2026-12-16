#!/bin/bash
# Starts the Mac game and checks AstrolabeLoader.log for a good loader start; exits non-zero with the bad line.
# The end-to-end check for the Mac loader; set MI2_GAME_DIR when the game is not in the default Steam folder.
#
# Assumptions:
# - The game is started through Steam, since one started any other way fails Steam's licence check and quits; so
#   MI2_GAME_DIR is the folder Steam starts it from. MI2_LAUNCH, when set, is opened in Steam's place (the tests open
#   a stand-in Melvor2.app).
# - Steam starts the universal Melvor2.app as this Mac's own CPU (arm64 on Apple Silicon), not under Rosetta, so the
#   game's data folder is the one for that CPU.
# - "Game version" is the last line the loader writes before it shows the green tag; "Loader failed" can come after.
# - A game that fails a check of its own (Steam's licence, for one) quits within 2 seconds of the loader's last line.
# - The green tag shows for 12 seconds (20 with notices under it), so a picture taken 2 seconds in has it.
# - macOS shows its "Melvor2.app is damaged" dialog while it holds the game before its first instruction, where sample
#   shows it at _dyld_start; once the dialog is cancelled, syspolicyd logs "Gatekeeper rejection" for that start and
#   every later one. log and sample are found on PATH (not by full path) so the tests can stand in for them.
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
if game_running; then
  echo "Close Melvor Idle 2 first."
  exit 1
fi
# The process id of this game folder's Melvor2, matched as game_running matches it; nothing when it is not running.
game_pid() {
  local macos pid exe
  macos="$(cd "$APP/Contents/MacOS" 2>/dev/null && pwd -P)" || return
  for pid in $(pgrep -x Melvor2); do
    exe="$(ps -o comm= -p "$pid")"
    if [ "$(cd "$(dirname "$exe")" 2>/dev/null && pwd -P)" = "$macos" ]; then echo "$pid"; return; fi
  done
}
# A game whose signature no longer matches its files is refused by macOS before the loader runs, so it is checked here
# rather than waited out.
if ! seal="$(/usr/bin/codesign --verify --deep --strict "$APP" 2>&1)"; then
  echo "$seal"
  echo "Melvor2.app's signature does not match its files, so macOS will call the game damaged; run the install again."
  exit 1
fi
LOG="$GAME/AstrolabeLoader.log"
# Seconds to wait for each line below; the game starts in about 5 once Steam is open.
TIMEOUT="${MI2_LAUNCH_TIMEOUT:-60}"

# Says whether macOS is what kept the game from starting: a game held before its first instruction, or a Gatekeeper
# rejection logged since this start.
name_macos_refusal() {
  local pid rejection
  pid="$(game_pid)"
  if [ -n "$pid" ] && sample "$pid" 1 2>/dev/null | grep -q "_dyld_start"; then
    echo "Melvor2 is running but has not started (_dyld_start): macOS is holding it, most likely behind a dialog about"
    echo "Melvor2.app. If it says the game is damaged, click Cancel (not Move to Trash) and run the install again."
    return
  fi
  rejection="$(log show --start "$STARTED" --style compact \
    --predicate 'process == "syspolicyd" AND eventMessage CONTAINS "Gatekeeper rejection"' 2>/dev/null | grep "Gatekeeper rejection")"
  if [ -n "$rejection" ]; then
    echo "$rejection"
    echo "macOS refused to open Melvor2.app, and refuses that folder from now on; run the install again, which puts a"
    echo "fresh copy in its place."
  fi
}

# Waits for a log line matching the pattern (grep -E), up to TIMEOUT seconds. Without one, shows the log, names a
# refusal by macOS if there was one, and stops; the description names the line in that message.
wait_for() {
  local pattern="$1" description="$2" waited=0
  until grep -E "$pattern" "$LOG" >/dev/null 2>&1; do
    if [ "$waited" -ge "$TIMEOUT" ]; then
      echo "No \"$description\" in the log after ${TIMEOUT}s. The log:"
      cat "$LOG" 2>/dev/null || echo "(no log at $LOG)"
      name_macos_refusal
      exit 1
    fi
    sleep 1
    waited=$((waited + 1))
  done
}

# The loader empties its log at each start, so an old log is only last run's: removing it means any log found below
# was written by this start.
rm -f "$LOG"
LAUNCH="${MI2_LAUNCH:-steam://rungameid/3218350}"
# When this start began, as log show takes it, so only this start's refusals are named.
STARTED="$(date '+%Y-%m-%d %H:%M:%S')"
echo "Starting $LAUNCH..."
if ! open "$LAUNCH"; then
  echo "Could not open $LAUNCH."
  exit 1
fi

wait_for "Game started from |Could not start" "Game started from"
if grep "Could not start" "$LOG"; then
  echo "The loader could not start."
  exit 1
fi
if [ "$(sysctl -in hw.optional.arm64)" = 1 ]; then ARCH=arm64; else ARCH=x86_64; fi
grep "Game started from " "$LOG"
if ! grep -E "Game started from .*_macos_${ARCH}\$" "$LOG" >/dev/null; then
  echo "That is not this Mac's data folder (..._macos_$ARCH)."
  exit 1
fi

wait_for "Game version |Loader failed: " "Game version"
# Long enough for the loader's last lines, and for a game that is going to quit to have quit.
sleep 2
if grep -E "Loader failed: |FAILED " "$LOG"; then
  echo "The loader or a mod failed."
  exit 1
fi
pid="$(game_pid)"
if [ -z "$pid" ]; then
  echo "The game quit after it started."
  exit 1
fi

# A picture of the game window, so the green tag can be checked without the human. screencapture needs Screen
# Recording permission for the terminal (System Settings, Privacy & Security). Without a picture the start still passes:
# the log checks above are the test, the picture is for looking at.
# Only this folder's game: a Melvor2 started from another folder may be open too.
window="$(osascript -l JavaScript - "$pid" <<'JS'
ObjC.import("CoreGraphics");
function run(argv) {
  var windows = ObjC.deepUnwrap(ObjC.castRefToObject($.CGWindowListCopyWindowInfo($.kCGWindowListOptionOnScreenOnly, 0)));
  var game = windows.find(w => w.kCGWindowLayer === 0 && String(w.kCGWindowOwnerPID) === argv[0]);
  return game ? String(game.kCGWindowNumber) : "";
}
JS
)"
if [ -z "$window" ]; then
  echo "No screenshot: no Melvor2 window on screen."
  exit 0
fi
SHOT="$(mktemp -d)/Melvor2.png"
if screencapture -x -o -l "$window" "$SHOT"; then
  echo "Screenshot: $SHOT"
else
  echo "No screenshot: screencapture failed. Does the terminal have Screen Recording permission?"
fi
