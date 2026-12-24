# Version 0.2.3

A small update for 0.2.2.

## Changed

- The launcher starts at 1080p on a 1080p monitor. It used to start everyone at 1440p, which is slower and more than such a monitor can show
- If you draw at more than your monitor can show, the launcher tells you what runs faster. Your own settings stay as they are
- 1080p is no longer marked as experimental. It held up in tests on several PCs
- The launcher has a new icon

# Version 0.2.2

## New

- **Much easier setup**: you no longer need Visual Studio, Git, LLVM or administrator rights. One button downloads the build tools into the launcher's own folder and builds the game
- **Ready-made engine**: it now comes with the download, so the first setup only has to build the game
- **Real 1080p**: 1080p is now drawn at 1080p and not at 1440p, so it needs less of the graphics card. It is experimental. If something looks wrong, go back to 1440p
- **VSync can be turned off**, in F1 and in the launcher. The game is then not held to the speed of your monitor, but the picture can tear
- **What's new** in the launcher shows all older updates too. The up and down keys scroll it
- **Achievement sound**: a short sound plays when you unlock one. You can turn it off in F1
- The game has its own icon now
- **Discord server**: help, news and other players. The launcher has a button for it

## Changed

- **Presets**: Medium is now 1080p at 60 FPS and Low is 720p at 60 FPS. Your own settings stay as they are. If Low is too slow, pick 30 FPS yourself
- **Achievements**: the 20 that need online modes or a Kinect are gone from the list, so you can get all of the other 21
- Download the file that ends in Windows-x64.zip from now on, and not the source code. The launcher's own updates work as before
- **Report a problem** keeps more of long logs

## Fixed

- **Crash after the start**: the game could close when no controller was connected and "Play with keyboard" was off
- **Report a problem** could show old settings when the game was still running
- Building works again after you move the folder
- Old logs no longer fill up the drive. The big files of older runs are removed after 10 newer ones
- RecompLauncher shows a crash as a crash

# Version 0.2.1

## New

- **Frame rate**: choose 30, 60, 90 or 120 in the launcher or in the F1 menu. 90 and 120 are experimental, so expect bugs
- **Presets**: Low, Medium and High set the resolution and frame rate for you
- **Report a problem**: a button under Game files that puts your logs and settings into one zip for GitHub. Nothing is sent by itself
- **Beta updates**: a choice in the settings to get test versions early. It is off unless you turn it on
- The launcher shows what is new after an update
- 4K is now marked as experimental. 1440p is the normal choice
- Cutscenes follow the frame rate you choose

## Fixed

- The crowd no longer flickers, turns grey or disappears in later games above 720p. Tested on one graphics card so far, an RTX 5070 Ti
- White dots on the Steelers' helmets

# Version 0.2.0

## New

- New launcher with a stadium look. It works with a mouse, a keyboard or a controller
- **Install tools** gets Git, the Visual Studio Build Tools and LLVM for you
- The keyboard is on by default, with keys close to the official PC versions of Madden
- The game shows your keyboard keys instead of the Xbox buttons, and switches when you use a controller
- If the game freezes, it writes a report that helps us find the cause

## Fixed

- A likely fix for the black field and black players on the first start

# Version 0.1.1

- **Check for updates** in the launcher
- The settings (F4) and achievements (F7) windows have a close button
- The launcher links straight to the right LLVM installer, and tells you if you have the one for ARM PCs

# Version 0.1.0

- The first version: a launcher that builds the game from your own ISO, 720p to 4K, the F1 menu, Discord status, achievements and saving
