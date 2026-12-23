# Contributing

Thanks for helping. Astrolabe is a set of mods for Melvor Idle 2 with its own loader; most changes land in `Mods/Course`, `Mods/Chart` and `Kit`.

## Before you start

- **Open an issue (or ask on Discord) before a change to how something looks or is used**: new controls, changed clicks, a new tab or option, renamed text. Fixes and changes nobody would notice can go straight to a pull request.
- One topic per pull request. Several small commits are fine.
- Don't copy code from other mods, even with a licence that allows it. Astrolabe is written from the decompiled game and its own code.
- Never commit decompiled game code.

## Building and testing

- Windows: `Install.cmd` builds the loader and every mod and copies them into the game folder. Linux and Mac: `Install.sh`.
- `Check.sh` builds everything and runs the tests the way a release does.
- Tests: see [Tests/README.md](Tests/README.md). `dotnet test Tests/Loader.Tests` needs no game; `dotnet test Tests/Course.Tests` needs the game and the loader installed. Add tests for logic that can run without a live game (count keys, goal text, share codes, planning maths).
- Say in the pull request what you tested in the game, on which OS and game version.

## Code

- Game objects only on the main thread. Anything that runs every frame or on a timer should be cheap: no searching every item or recipe per call, cache it.
- Use the `Kit` helpers for windows, buttons, rows, tables, hints and scaling (`Kit.Btn`, `Kit.Row`, `Kit.Rows`, `Kit.Hint`, `Kit.SpinText`), so every mod looks and behaves the same.
- Reflection into the game: look the member up once, cache it, and fail quietly (log once and turn the feature off) if the game changes.
- Saved files: write a temporary file and replace, so a crash can't leave half a file.
- Keep the user-facing text plain and short, the way the mods already read: say what happens, not how.
- Help (`Help.cs`), README and tooltips change with the feature.

## Versions and notes

Leave version numbers, `RELEASE-NOTES.md` and `CHANGELOG.md` to the maintainer; describe the change in the pull request and it goes in with the next release, with your name in the notes.
