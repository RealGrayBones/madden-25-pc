# Madden 25 PC port (static recompilation)

A project that recompiles the Xbox 360 version of Madden NFL 25 into a native Windows program,
using the [ReXGlue SDK](https://github.com/rexglue/rexglue-sdk) v0.15.0.

**Status: early.** The menus work and games are playable, tested at 720p and 1440p. Expect bugs.

## You need your own copy of the game

This repository contains no game files and no code generated from the game. You must supply an ISO
made from a copy that you own. Do not open issues that ask for or link to game files.

This project is not affiliated with or endorsed by Electronic Arts, the NFL, the NFLPA or Microsoft.

## Play

1. Download this project to a folder with a short path, such as `D:\Madden25`.
2. Double-click `Setup.cmd` once. It makes `Madden 25.exe`, the launcher, with the C# compiler that
   is part of Windows. Use the `.exe` after that.
3. The launcher asks for your ISO and lists what is missing, with links.
4. Press **Build and play**. The first build downloads the engine and compiles the game. That takes
   about 10 minutes on a 24 thread PC and longer on others. Later starts are immediate.

The launcher sets the resolution (720p, 1080p, 1440p or 4K) and the display mode, and can add a desktop
shortcut. The engine draws at whole multiples of 720p, so 1080p is drawn at 1440p and shrunk. With
**Background** you can use your own picture. It stays on your PC. When the project files change, it builds again.

Building needs Windows 10 or 11 (64-bit), Git, Visual Studio or its Build Tools with "Desktop
development with C++", and LLVM 22 or newer. Tested on one PC so far.

The code patches are made for the USA, Europe version, whose `default.xex` has 38,100,992 bytes. The
launcher warns about other versions.

## Scripts

The launcher runs these from `tools\`. Each one also works in PowerShell with
`powershell -ExecutionPolicy Bypass -File`.

| Script | What it does |
|---|---|
| `0-get-python.ps1` | Puts a portable Python in `toolchain\`, which the engine build needs |
| `1-check.ps1` | Lists your hardware, tools and ISO. Changes nothing |
| `2-build-sdk.ps1` | Downloads, patches and builds the ReXGlue SDK in `sdk\`, and registers it with CMake for your user |
| `3-build-game.ps1` | Recompiles the game from your ISO and builds it |
| `4-boot.ps1` | Starts the game and saves a log and frame times in `reports\` |

## License

The launcher's big letters are outlines of the Anton font, under the SIL Open Font License
(`launcher/Anton-OFL.txt`).

GPL-2.0-or-later, see [LICENSE](LICENSE). The changes in `patches/` apply to the ReXGlue SDK and are
offered under the SDK's own BSD 3-Clause license.
