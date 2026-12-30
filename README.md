<div align="center">
 
# Madden 25 PC Port

**Madden NFL 25 (Xbox 360) as a native Windows program. No emulator.**

<a href="https://github.com/RealGrayBones/madden-25-pc/releases"><img alt="Newest version" src="https://img.shields.io/github/v/release/RealGrayBones/madden-25-pc?include_prereleases&label=version&color=FFC42E"></a>
<img alt="Windows 10 / 11, x64" src="https://img.shields.io/badge/Windows-10%20%2F%2011%20%C2%B7%20x64-0078D4">
<img alt="Direct3D 12" src="https://img.shields.io/badge/graphics-Direct3D%2012-107C10">
<a href="https://github.com/rexglue/rexglue-sdk"><img alt="Built on ReXGlue SDK" src="https://img.shields.io/badge/built%20on-ReXGlue%20SDK%20v0.15.0-8B5CF6"></a>
<a href="https://discord.gg/C85HmfAYMU"><img alt="Discord" src="https://img.shields.io/badge/Discord-join-5865F2?logo=discord&logoColor=white"></a>
<a href="LICENSE"><img alt="License: GPL-2.0-or-later" src="https://img.shields.io/badge/license-GPL--2.0--or--later-2EA44F"></a>

<a href="https://recomplauncher.com/game/madden-25-pc"><picture><source media="(prefers-color-scheme: dark)" srcset="https://recomplauncher.com/assets/press/launcher/badge-light.svg"><img alt="Get it on RecompLauncher" src="https://recomplauncher.com/assets/press/launcher/badge-dark.svg" height="48"></picture></a>

[Download](https://github.com/RealGrayBones/madden-25-pc/releases) •
[Quick start](#quick-start) •
[Features](#features) •
[Controls](#controls) •
[FAQ](#faq) •
[Discord](https://discord.gg/C85HmfAYMU) •
[Report a bug](https://github.com/RealGrayBones/madden-25-pc/issues)

</div>

This project turns the game's Xbox 360 code into a Windows program with static recompilation. It uses the
[ReXGlue SDK](https://github.com/rexglue/rexglue-sdk) and builds the game on your PC, from your own copy.

> [!IMPORTANT]
> **No game files are included**, and no code generated from the game. You need an ISO made from a copy of
> Madden NFL 25 for Xbox 360 (USA, Europe) that you own. Do not open issues that ask for or link to game files.
>
> This project is not affiliated with or endorsed by Electronic Arts, the NFL, the NFLPA or Microsoft.

**Work in progress.** The menus work and games are playable, but expect bugs. See [Status](#status).

<!-- SCREENSHOTS: drag your pictures into this spot in the GitHub editor -->
<img width="2080" height="1170" alt="02-snow-close-up" src="https://github.com/user-attachments/assets/efb97deb-40e6-4d76-a841-4168897f6220" />
<img width="2532" height="1424" alt="01-passing-play" src="https://github.com/user-attachments/assets/60cdf38c-ce38-40ab-b429-a18b3af840ca" />
<img width="2560" height="1440" alt="07-kick-return" src="https://github.com/user-attachments/assets/a8b4a516-1bc3-4fb1-a597-896f117a534f" />
<img width="2560" height="1440" alt="03-snow-stadium-night" src="https://github.com/user-attachments/assets/4b04e601-aeb8-464e-b9d9-e8fdbd48b53e" />
<img width="2560" height="1440" alt="06-newton" src="https://github.com/user-attachments/assets/8af492a8-1fc3-48cf-8927-16d78ea13912" />
<img width="2560" height="1440" alt="09-coin-toss-low" src="https://github.com/user-attachments/assets/d0875344-c414-4746-a2b3-31b4de06de22" />

## Contents

- [Features](#features)
- [Status](#status)
- [Tested PCs](#tested-pcs)
- [Requirements](#requirements)
- [Quick start](#quick-start)
- [Updating](#updating)
- [Settings](#settings)
- [Controls](#controls)
- [Mods](#mods)
- [Discord Rich Presence & Achievements](#discord-rich-presence--achievements)
- [Community](#community)
- [FAQ](#faq)
- [Building by hand](#building-by-hand)
- [Linux](#linux)
- [Credits](#credits)
- [License](#license)

## Features

### Graphics

- **720/1080p, 1440p and 4K**, drawn at that resolution. 4K is currently experimental
- **30/60, 90 or 120 FPS**, or any other number from 30 to 240. Anything above 60 is currently experimental
- Borderless, fullscreen or a window
- VSync
- Smooth edges and sharper textures
- An FPS counter, with a graph and what holds the frame rate back

### Keyboard and controller

- Play with a keyboard or a controller, and switch at any time
- The game shows your keyboard keys instead of the Xbox buttons when you use the keyboard, also in the manual
- The game can show Xbox, PlayStation or Switch buttons. **Auto** picks them by your controller
- Change any key or controller button in the F1 menu
- Keyboard controls close to the official PC versions of Madden
- Vibration and stick deadzone settings

### Launcher

- Takes your ISO, gets missing build tools, builds the game and starts it
- Updates itself and shows what is new
- Picks the settings for your graphics card and monitor, or lets you choose
- Backs up your saves after every game, and can restore, share and import them
- Repairs the installation and frees up space
- Packs that change uniforms, helmets, fields, logos and rosters
- Works with a mouse, a keyboard or a controller
- **Report a problem** puts your logs into one zip for GitHub
- A button for the project's Discord server

### Extras

- An options menu in the game on **F1**
- Discord status with the teams, score and quarter
- The game's own achievements, with popups and a list
- The 17 Connected Franchise legends that came with pre-orders are open to everyone, such as Joe Montana and John Madden

## Status

| Feature | Status | Note |
|---|---|---|
| Menus | Works | |
| Play Now | Works | |
| Franchise Mode | Works | |
| Saving | Works | The launcher backs up your saves after every game |
| 720p, 1080p & 1440p | Works | |
| 4K | Experimental | |
| 30/60 FPS | Works | 60 is the normal choice |
| Above 60 FPS | Experimental | 90 and 120 are the most tested |
| VSync | Works | |
| Keyboard | Works | |
| PlayStation & Switch buttons | New | Not tested with a real PlayStation controller yet |
| Mods | Work in progress | Texture packs, with pictures of the original size, and roster packs |
| Achievements | Works | Achievements requiring online play have been removed for 100% to be possible as of 0.2.2 |
| Discord Rich Presence | Works | |
| Custom key and button mapping | New | In the F1 menu |
| RecompLauncher support | Works | [Listed on RecompLauncher](https://recomplauncher.com/game/madden-25-pc). Setup and achievements work there since 0.3.0 |
| Ready-made engine download | Works | New in 0.2.2. The first setup no longer builds the engine |
| Online play | TBD | H2H is very unlikely |
| Linux | Experimental | Built from the source code, without the launcher. The first tester saw purple matches. A fix is in and waits for a test on Linux, see [Linux](#linux) |

## Tested PCs

| Graphics card | 1080p | 1440p |
|---|---|---|
| AMD RX 9070 XT | About 238 FPS (240 selected) | Not tested |
| NVIDIA RTX 5070 Ti | About 109 FPS | About 104 FPS |
| NVIDIA RTX 5060 Ti | About 98 FPS | About 57 FPS (limited by a 60 Hz monitor) |
| NVIDIA RTX 4070 Laptop | Not tested | About 54 FPS |
| NVIDIA RTX 2060 | About 62 FPS | About 38 FPS (on a 0.2.0 beta) |

Average FPS during matches. 120 was selected on the 50-series cards.

**Nobody has tried an Intel graphics card yet.** It may work. If you try one, please open an issue or join the discord and tell us
how it went.

## Requirements

- Windows 10 or 11, 64-bit
- A graphics card with Direct3D 12
- An ISO made from your own copy of Madden NFL 25 for Xbox 360 (USA, Europe).
- At least 6 GB of free space
- An internet connection for the first setup

You do not have to install Visual Studio, Git or LLVM. The launcher downloads the build tools it needs, about
450 MB, into its own folder. Most of them come from Microsoft, so you accept Microsoft's license terms for them.
If Visual Studio with C++ and LLVM 22 or newer are already installed, it uses those.

## Quick start

1. Download the file that ends in **`Windows-x64.zip`** from the
   [newest release](https://github.com/RealGrayBones/madden-25-pc/releases). "Source code" is not the one you want.
2. Unzip it into a new folder with a short path, such as `D:\Madden25`.
3. Open `Madden 25.exe` and choose your ISO.
4. Press **Get tools and build**. The game starts when it is done.

> [!NOTE]
> The first build compiles the game. After the downloads, it takes about 5 minutes on a 24-thread PC and longer on
> others. You only wait this long once.

## Updating

The launcher tells you when there is a new version. To ask by hand, open **What's new** on its first page. Your ISO, saves and settings stay, and the replaced files are kept
in `backup\`. Some updates build the game again, which takes a few minutes.

To get test versions early, tick **Beta releases** in the launcher's settings. They can have more bugs.
With **Automatic updates** ticked, new versions install when you open the launcher.

Version 0.1.0 has no update button. Download the newest zip, copy everything in it into your Madden
folder, replace the files and run `Setup.cmd` again.

## Settings

The launcher has the main settings. Press **F1** in the game for the same ones and more.

| Preset | Resolution | Frame rate |
|---|---|---|
| Low | 720p | 60 |
| Medium | 1080p | 60 |
| High | 1440p | 60 |

- **Automatic** picks one of these for your graphics card and monitor. A resolution above your monitor's is
  slower and only looks a bit sharper.
- Resolution and smooth edges need a restart. The F1 menu has a button for it.
- The F1 menu does not pause the game, so pause first. Use the mouse, or Tab, the arrow keys and Space.
- The mouse hides while you play with a controller. Move it, or open the F1 menu, and it comes back.
- Turn VSync off to go above the refresh rate of your monitor. The picture can tear then.
- If something looks wrong, go back to 720p, 1080p or 1440p at 60 FPS.

| Key | What it opens |
|---|---|
| F1 | Options. Press it again to close them |
| F4 | Every setting of the engine. A wrong one can break the picture |
| F7 | Achievements |

## Controls

A controller works right away. So does the keyboard:

| Key | Xbox button | | Key | Xbox button |
|---|---|---|---|---|
| Arrow keys | Left stick | | W A S D | Right stick |
| Space or Enter | A | | Left or right Shift | RT |
| E or Backspace | B | | Left or right Ctrl | LT |
| Q | X | | F | RB |
| R | Y | | C | LB |
| Esc | Start | | T or Tab | Back |
| I J K L | D-pad | | Z, X | Press the left stick, right stick |

- To change a key or a controller button, press **F1** and then **Change** next to **Keys and buttons**. Click a row, then press the new key or button.
- **Button pictures** on the same page picks Xbox, PlayStation or Switch buttons. Some adapters make every controller look like an Xbox one, so choose it by hand then.
- A button that needs two keys at once keeps its controller picture.
- To turn the keyboard off, use **Play with keyboard** in the F1 menu.
- Pressing Shift five times quickly can open the Sticky Keys question in Windows. You can turn that off there.

## Mods

The **Mods** page of the launcher installs packs and turns them on and off. A pack can change textures, rosters or both. For a roster
pack, press **Make roster** and load the new roster in the game. Your own roster stays as it is. The [modding guide](MODDING.md)
shows how to make your own. This is a work in progress, and other kinds of mods do not work yet.

Find and share packs in the mod sharing channel on the [Discord server](https://discord.gg/C85HmfAYMU).

## Discord Rich Presence & Achievements

**Discord:** while the Discord app runs on the same PC, your status shows the teams, the score, the quarter and
your play time, or the menu you are in. You can turn it off in the F1 menu.

**Achievements:** the game's own achievements unlock with a popup and are saved in `user\achievements\`. Their
names and icons are read from your ISO. If you start the game from RecompLauncher, it is told the list and what you unlock, so that
it can show them. RecompLauncher can keep them online with your account there. Otherwise they stay on your PC. F1 can also turn on a short sound for each unlock.

## Community

Join the project's **[Discord server](https://discord.gg/C85HmfAYMU)** to get help, hear about new versions, share screenshots and tell us how
the game runs on your PC. The launcher has a button for it too.

- For a bug, please also open an [issue](https://github.com/RealGrayBones/madden-25-pc/issues), so it does not get lost.
- Do not ask for or share the game, its files or the built program there.

## FAQ

**Is this an emulator?**
No. The game's code is translated to C++ and compiled into a Windows program before you play. The ReXGlue SDK
takes the place of the Xbox 360's system and graphics.

**Do you provide the game?**
No. You need your own copy.

**The field is missing, or players are black.**
Close the game completely and start it again from the launcher. If it comes back, report it.

**A letter in a player's name is wrong, or a player wears the other team's jersey.**
Close the game, open `user\settings.toml` with Notepad, and add these two lines at the end:

```
[gpu.d3d12]
bindless = false
```

If matches turn purple after that, your graphics card does not work with it. Take the lines out again.

**The game froze.**
Wait 30 seconds before you close it, so it can write a report that helps us find the cause. Then report it.

**The game stays at 60 FPS with 120 selected.**
Check the refresh rate of your monitor in Windows, under Settings > System > Display > Advanced display. With
VSync on, the game cannot go above it.

**Windows says that it protected my PC.**
This can appear because `Madden 25.exe` has no paid signature. Press **More info** and then
**Run anyway**. If you would rather not, double-click `Setup.cmd`: it makes the same launcher on your PC from the
source code in `launcher\`.

**The build keeps failing, or files are missing.**
Open **Game files** in the launcher and press **Repair**. It keeps your ISO, saves and settings.

**Where are my save backups?**
In `backup\saves\`. The **Saves** page of the launcher restores them.

**I see a bug in the game. What should I try first?**
Set the frame rate to 60, in the launcher or with F1 in the game. Anything above 60 is experimental. If the bug is still there at 60,
please report it, and say which frame rate you used.

**How do I report a problem?**
Open **Game files** in the launcher and press **Report a problem**. It makes a zip in `reports\` with the logs of
your last two starts, your settings and your hardware. It has no folder names, saves or game files, and nothing is
sent by itself. Attach it to an [issue](https://github.com/RealGrayBones/madden-25-pc/issues) or post it in our
[Discord](https://discord.gg/C85HmfAYMU), and say what happened.

**The game crashed. What do I do?**
A message tells you the steps: open `Madden 25.exe` in the game's folder, press **Report a problem** under
**Game files** and send us the zip. After a crash the zip also has `crash.dmp`, a small snapshot of the game's memory
from that moment. It shows us what went wrong when the log cannot. The report takes the names of your folders, your
Windows account and your PC out of it. Other names can still be in it, such as your player's or your franchise's, and
an issue or a Discord post can be read by everyone.

**I use RecompLauncher. How do I report a problem?**
Open the game's folder, start `Madden 25.exe` there and press **Report a problem** under **Game files**. You do not
have to choose your ISO again for that.

## Building by hand

The launcher runs these scripts from `tools\`. You can also run them in PowerShell with
`powershell -ExecutionPolicy Bypass -File`.

| Script | What it does |
|---|---|
| `0-get-python.ps1` | Puts a portable Python in `toolchain\`. The tool download and the engine build need it |
| `get-tools.py` | Downloads the build tools into `toolchain\build\`. Installs nothing in Windows |
| `1-check.ps1` | Lists your hardware, tools and ISO. Changes nothing |
| `2-build-sdk.ps1` | Downloads, patches and builds the ReXGlue SDK in `sdk\`, and registers it with CMake for your user. Needs Git. Does nothing when the release's ready-made engine fits |
| `3-build-game.ps1` | Recompiles the game from your ISO and builds it |
| `4-boot.ps1` | Starts the game and saves a log and frame times in `reports\` |
| `update.ps1` | Does everything that is needed for a build. The launcher runs this one |
| `make-release.ps1` | Makes the zip for a release, with the engine that step 2 built |

- The changes to the SDK are one file in [`patches/`](patches), with a description of each fix.
- The generated code and the finished program contain the game's code. Do not upload them or attach them to issues.
- If you publish your own version, make a Discord application at
  [discord.com/developers](https://discord.com/developers/applications) and put its ID in
  `src/madden25_discord.cpp`.
- `recomplauncher.json` describes the project for [RecompLauncher](https://recomplauncher.com).

## Linux

This is new, and only one person has tested it so far. If you try it, please open an issue or tell us on Discord how it went. There is no
launcher for Linux, only a script for the terminal.

You need a 64-bit PC, a graphics card with a Vulkan driver, about 20 GB of free space, your ISO, Python 3.11 or newer, and
Clang 20 or newer with a few libraries. The script says what is missing, with a command to install it on Ubuntu, Debian, Fedora and Arch.

```
git clone https://github.com/RealGrayBones/madden-25-pc
cd madden-25-pc
./madden25.sh setup "/path/to/your.iso"
./madden25.sh play
```

- The first setup builds the engine and the game, which can take an hour or more. It installs nothing.
- `./madden25.sh set resolution 1440p` changes a setting. The others are `display`, `frame_rate` and `vsync`. F1 in the game works too.
- 720p is the normal choice here. 1080p is drawn at 1440p, so it is as slow as that.
- The achievement sound, the freeze report and the crash message are only made for Windows.
- For a bug, attach the newest folder in `reports/` to your issue. It has names of your folders in it, and no game files.
- To update, run `git pull` and then `./madden25.sh setup` again. Your saves are in `user/`, and nothing backs them up on Linux.

## Credits

- [ReXGlue SDK](https://github.com/rexglue/rexglue-sdk), the recompiler and engine that this port is built on
- [Xenia](https://github.com/xenia-canary/xenia-canary), whose graphics shaders the engine uses
- [SDL](https://github.com/libsdl-org/SDL) and [Dear ImGui](https://github.com/ocornut/imgui)
- The Saira font, for the launcher, and the Anton font, for the key pictures in the game
- Everyone who tests the game and sends reports

## License

GPL-2.0-or-later, see [LICENSE](LICENSE). The changes in `patches/` apply to the ReXGlue SDK and are offered under
the SDK's own BSD 3-Clause license. The Saira and Anton fonts are under the SIL Open Font License (`launcher/Saira-OFL.txt`,
`launcher/Anton-OFL.txt`).
