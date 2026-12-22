# Madden 25 PC port (static recompilation)

A project that recompiles the Xbox 360 version of Madden NFL 25 into a native Windows program,
using the [ReXGlue SDK](https://github.com/rexglue/rexglue-sdk) v0.15.0. Before reporting any bugs please make sure you read the FAQ down below.

## You need your own copy of the game

This repository contains no game files and no code generated from the game. You must supply an ISO
made from a copy that you own. Do not open issues that ask for or link to game files.

This project is not affiliated with or endorsed by Electronic Arts, the NFL, the NFLPA or Microsoft.

## Play

1. Download this project to a folder with a short path, such as `D:\Madden25`.
2. Double-click `Setup.cmd` once. It makes `Madden 25.exe`, the launcher, with the C# compiler that
   is part of Windows. Use the `.exe` after that.
3. Choose your ISO in the launcher. **Install tools** then gets the build tools that are missing.
4. Press **Build and play**. The first build downloads the engine and compiles the game. That takes
   about 10 minutes on a 24 thread PC and longer on others. Later starts are immediate.

**Settings** in the launcher sets the resolution (720p, 1080p, 1440p or 4K), the frame rate and the display mode, and can add
a desktop shortcut. The presets choose the first two: Low is 720p at 30, Medium 720p at 60 and High 1440p at 60. The launcher works with a mouse, a keyboard or a controller. The engine draws at whole
multiples of 720p, so 1080p is drawn at 1440p and shrunk, and
runs at the same speed as 1440p. For more speed, pick 720p. You can use your own background picture. It stays on
your PC. When the project files change, it builds again.

**Check for updates** gets the newest finished release from GitHub. Your ISO, saves, settings and the engine
stay, and the replaced files are kept in `backup\`. The launcher also looks for a new release when it opens.
With **Updates** set to **Beta** in the settings, it offers test versions too. They can have more bugs.

Building needs Windows 10 or 11 (64-bit), Git, Visual Studio or its Build Tools with "Desktop
development with C++", and LLVM 22 or newer. For LLVM, use
[this installer](https://github.com/llvm/llvm-project/releases/download/llvmorg-22.1.8/LLVM-22.1.8-win64.exe).
Files that end in `woa64.exe` are for ARM PCs and do not work.

Tested only on Windows PCs with NVIDIA graphics cards so far (RTX 2060, 5060 Ti and 5070 Ti). AMD and Intel
graphics may work, but nobody has tried them. There is no Linux version. The engine supports Linux, but
the launcher, the scripts and some of the graphics fixes of this project are made for Windows.

The code patches are made for the USA, Europe version, whose `default.xex` has 38,100,992 bytes. The
launcher warns about other versions.

## Options in the game

**F1** opens the options in the game: resolution, display mode, smooth edges, texture detail, frame
rate, an FPS counter, controller, keyboard and sound. Use the mouse, or Tab, the arrow keys and Space. Resolution and
smooth edges need a restart, and the menu has a button for it. The menu does not pause the game.

The frame rate can be 30, 60, 90 or 120, here and in the launcher. 60 is the normal choice. 90, 120
and the 4K resolution are experimental, so expect bugs. If something looks wrong, go back to 60 and 1440p first.

## Playing with a keyboard

The keyboard works right away, and so does a controller. The game shows your keys on the screen after you press
a key, and the Xbox buttons after you use the controller. **Play with keyboard** in the F1 menu turns the keyboard
off. The keys follow the official PC versions of Madden where this game has the same controls. A button that is
set to two keys keeps its Xbox picture. So do the D-pad arrows, and maybe some buttons in parts of the game that
nobody has checked yet.

| Key | Xbox button | | Key | Xbox button |
|---|---|---|---|---|
| Arrow keys | Left stick | | W A S D | Right stick |
| Space or Enter | A | | Left or right Shift | RT |
| E or Backspace | B | | Left or right Ctrl | LT |
| Q | X | | F | RB |
| R | Y | | C | LB |
| Esc | Start | | T or Tab | Back |
| I J K L | D-pad | | Z, X | Press the left stick, right stick |

Pressing Shift five times quickly can open the Sticky Keys question in
Windows, which you can turn off there. To change a key, press **F4** and look for the settings that start with
`hid.keybind`.

## Discord

While the Discord app runs on the same PC, the game shows as your status: the teams, the score, the
quarter and the time you have played, or the menu you are in. You can turn it off in the F1 menu. If you
publish your own version, make an application at
[discord.com/developers](https://discord.com/developers/applications) and put its ID in
`src/madden25_discord.cpp`.

## Achievements

The game's own achievements unlock, show a popup and are saved in `user\achievements\`. **F7** shows the list in
the game. Their names and icons are read from your ISO into `metadata\` and stay on your PC.

`recomplauncher.json` describes the project for [RecompLauncher](https://recomplauncher.com), which reads
the same saved achievements.

## FAQ

**The field is missing, or players are black.** Close the game completely and start it again from the
launcher. If it comes back, report it as below.

**The game froze.** Wait 30 seconds before you close it. After 10 seconds without a new picture, the game writes
`freeze.txt` in the newest folder in `reports\`, with what each part of the program was doing. Then report
it as below.

**How do I report a problem?** Open **Game files** in the launcher and press **Report a problem**. It puts the logs of
your last two starts, your settings and your hardware into one zip in `reports\`, without folder names, saves or
game files. Nothing is sent by itself. Attach the zip to an issue on GitHub and say what happened.

**Windows says that `clang.exe` is for another machine type.** That is the LLVM version for ARM PCs.
Uninstall it and use
[this installer](https://github.com/llvm/llvm-project/releases/download/llvmorg-22.1.8/LLVM-22.1.8-win64.exe).

**How do I close the green settings window?** Press **F4**. It lists every setting of the engine, and a
wrong one can break the picture. Use **F1** for the normal options.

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
