# Madden 25 PC port (static recompilation)

A project that recompiles the Xbox 360 version of Madden NFL 25 into a native Windows program,
using the [ReXGlue SDK](https://github.com/rexglue/rexglue-sdk) v0.15.0.

**Status: early.** The game boots, the menus work and games are playable. Expect crashes.

## You need your own copy of the game

This repository contains no game files and no code generated from the game. You must supply an ISO
made from a copy that you own. Do not open issues that ask for or link to game files.

This project is not affiliated with or endorsed by Electronic Arts, the NFL, the NFLPA or Microsoft.

## Requirements

- Windows 10 or 11, 64-bit
- Visual Studio with the "Desktop development with C++" workload
- Clang 22 or newer, CMake 3.25 or newer, Ninja and Git

## Build

Put your ISO in this folder. If its name differs, change `game_root` in `madden25_manifest.toml`.
Then double-click `Madden 25.cmd`. The launcher builds everything the first time, starts the game and
can add a desktop shortcut. It rebuilds when the project files change.

Or run the steps yourself in PowerShell, in order:

    powershell -ExecutionPolicy Bypass -File tools\1-check.ps1
    powershell -ExecutionPolicy Bypass -File tools\0-get-python.ps1
    powershell -ExecutionPolicy Bypass -File tools\2-build-sdk.ps1
    powershell -ExecutionPolicy Bypass -File tools\3-build-game.ps1
    powershell -ExecutionPolicy Bypass -File tools\4-boot.ps1

Step 1 changes nothing on the PC. Step 0 puts a portable Python in `toolchain\`, which the SDK build
needs. The launcher skips step 1. Step 2 downloads and builds the SDK in `sdk\` and registers it
with CMake for the current user. Logs go to `reports\`.

## License

GPL-2.0-or-later, see [LICENSE](LICENSE). The changes in `patches/` apply to the ReXGlue SDK and are
offered under the SDK's own BSD 3-Clause license.
