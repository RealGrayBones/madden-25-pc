# Version 0.3.0-beta.1

This version gives the launcher a new look based on the Madden 25 menus. You can now manage your saves in it, and it picks the graphics settings for you.

## New

- **New launcher design**: it looks like the menus of Madden 25 now.
- **Saves**: back up, restore, share, import and delete your saves in the launcher.
- **Automatic backups**: your saves are backed up after every game. The last 10 are kept.
- **Automatic graphics**: the launcher picks the settings that fit your graphics card and monitor.
- **Any frame rate**: choose **Other** and type a number from 30 to 240, or use the arrows. Anything above 60 is still experimental.
- **Repair**: a button under Game files that gets the files again and rebuilds the game.
- **Free up space**: a button under Game files that removes old logs and build files.
- **Automatic updates**: a check box in the settings that installs new versions when you open the launcher. It is off unless you turn it on.

## Changed

- The launcher shows you the settings before your first game.
- The launcher shows keyboard keys or controller buttons, depending on what you use.
- **Beta releases** is now a check box in the settings. You only get official releases unless you turn it on.
- You can no longer choose your own background picture.

## Known problems

- The first letter of the name under the player you control can look broken.
- The brick wall at the end zone of the Lions' stadium flickers on one PC.
- A player's uniform can flicker black very briefly.
- Nobody has reported a test on an AMD or Intel graphics card yet.

# Version 0.2.3

A small hotfix for 0.2.2. This fixes the default resolution settings on first time runs.

## Changed

- The launcher starts at 1080p on a 1080p monitor.
- 1080p is no longer marked as experimental.
- The launcher has a new icon.

# Version 0.2.2

This version improves the first time setup process. You no longer need Visual Studio, Git or LLVM: one button gets the build tools and builds the game.

## New

- **Much easier setup**: the launcher downloads the build tools into its own folder.
- **Ready-made engine**: it comes with the download, so the first setup only has to build the game. That took about 5 minutes on a fast PC, after the downloads.
- **Real 1080p**: 1080p is now drawn at 1080p and not at 1440p, so it needs less of the graphics card. It is experimental currently.
- **VSync can be turned off**, in F1 and in the launcher.
- **What's new** in the launcher shows all older updates too.
- **Achievement sound**: a short sound plays when you unlock one. You can turn it off in F1.
- The game executable has its own icon now.
- **Discord server**: help, news and other players. Join at https://discord.gg/C85HmfAYMU or with the button in the launcher.

## Changed

- **Presets**: Medium is now 1080p at 60 FPS and Low is 720p at 60 FPS.
- **Achievements**: the 20 that need online modes or a Kinect are gone from the list, so you can get all of the other 21.
- **Report a problem** keeps more of long logs.

## Fixed

- The game could close shortly after the start when no controller was connected and "Play with keyboard" was off.
- **Report a problem** could show old settings when the game was still running.
- Building works again after you move the folder.
- Old logs no longer fill up the drive.

## Known problems

- The first letter of the name under the player you control can look broken.
- The brick wall at the end zone of the Lions' stadium flickers on one PC.
- A player's uniform can flicker black very briefly.
- Nobody has reported a test on an AMD or Intel graphics card yet.

# Version 0.2.1

A small update to v0.2.0 that adds some options to the launcher.

## New

- **Frame rate**: choose 30, 60, 90 or 120 in the launcher or in the F1 menu. 90 and 120 are experimental, so expect bugs.
- **Presets**: Low, Medium and High set the resolution and frame rate for you.
- **Report a problem**: a button under Game files that puts your logs and settings into one zip for GitHub. Nothing is sent by itself.
- **Beta updates**: a choice in the settings to get test versions early. It is off unless you turn it on.
- The launcher shows what is new after an update.
- 4K is now marked as experimental.
- The launcher says that 1080p runs at the same speed as 1440p, because it is drawn at 1440p. For more speed, pick 720p.
- Cutscenes follow the frame rate you choose.

## Fixed

- The crowd no longer flickers, turns grey or disappears in later games above 720p.
- White dots on the Steelers' helmets.

# Version 0.2.0

## New

- New launcher with a stadium look. It works with a mouse, a keyboard or a controller.
- **Install tools** gets Git, the Visual Studio Build Tools and LLVM for you.
- The keyboard is on by default, with keys close to the official PC versions of Madden.
- The game shows your keyboard keys instead of the Xbox buttons, and switches when you use a controller.
- If the game freezes, it writes a report that helps us find the cause.

## Fixed

- A likely fix for the black field and black players on the first start.

# Version 0.1.1

- **Check for updates** in the launcher.
- The settings (F4) and achievements (F7) windows have a close button.
- The launcher links straight to the right LLVM installer, and tells you if you have the one for ARM PCs.

# Version 0.1.0

- The first version: a launcher that builds the game from your own ISO, 720p to 4K, the F1 menu, Discord status, achievements and saving.
