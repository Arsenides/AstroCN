#!/bin/bash
# Checks the repo on a Mac, warnings as errors: the loader's tests, the loader build, Course's tests and every mod build.
# Needs the game installed (builds compile against its DLLs) but only reads it; stops at and names the first failure.
REPO="$(cd "$(dirname "$0")" && pwd)"
cd "$REPO" || exit 1
OUT="$(mktemp -d)"
trap 'rm -rf "$OUT"' EXIT

# Runs one step; on failure names it and stops.
step() {
  local name="$1"
  shift
  echo "Checking $name..."
  if ! "$@"; then
    echo "Check.sh: $name failed." >&2
    exit 1
  fi
}

step "Tests/Loader.Tests" dotnet test Tests/Loader.Tests -warnaserror -nologo -v:quiet
step "the loader build" dotnet build Loader/Loader.csproj -c Release -warnaserror -o "$OUT/loader" -nologo -v:quiet
# Course's tests compile Course against the loader just built (and the installed game's DLLs).
step "Tests/Course.Tests" dotnet test Tests/Course.Tests -warnaserror -nologo -v:quiet "-p:LoaderOut=$OUT/loader"
# Mods compile against the loader just built, not the one installed in the game.
# No mods means no builds, not one for the unmatched pattern.
shopt -s nullglob
for project in Mods/*/*.csproj; do
  mod="$(basename "$(dirname "$project")")"
  step "the $mod build" dotnet build "$project" -c Release -warnaserror "-p:OutputPath=$OUT/$mod/" "-p:LoaderOut=$OUT/loader" -nologo -v:quiet
done
echo "Check.sh: all passed."
