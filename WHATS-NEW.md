# Version 0.2.2-beta.3

## New

- **Much easier setup**: you no longer need Visual Studio, Git, LLVM or administrator rights. One button downloads the build tools into the launcher's own folder and builds the game
- **Ready-made engine**: it now comes with the download, so the first setup only has to build the game
- **Restart now** in the F1 menu also works when another launcher starts the game

## Changed

- Download the file that ends in Windows-x64.zip from now on, and not the source code
- Updates bring the new engine with them

# Version 0.2.2-beta.2

## Changed

- **Presets**: Medium is now 1080p at 60 FPS and Low is 720p at 60 FPS. Your own settings stay as they are. If Low is too slow, pick 30 FPS yourself
- **Achievements**: the 20 that need online modes or a Kinect are gone from the list, so you can get all of the other 21
- VSync off is no longer marked as a work in progress. It worked on a 60 Hz monitor

## Fixed

- **Report a problem** could show old settings when the game was still running

# Version 0.2.2-beta.1

## New

- **Real 1080p**: 1080p is now drawn at 1080p and not at 1440p, so it needs less of the graphics card. It is new and experimental, so expect bugs. If something looks wrong, go back to 1440p
- **VSync can be turned off (work in progress)**, in F1 and in the launcher. The game is then not held to the speed of your monitor, but the picture can tear
- **What's new** in the launcher shows all older updates too. The up and down keys scroll it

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
