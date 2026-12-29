// What happens when the game crashes: a snapshot of its memory for the report, and a message for the player.
#pragma once

#include <rex/setting.h>

namespace madden25 {

rex::Result<void> RegisterCrashSettings(rex::SettingsRegistry& settings);

// Call when the engine's own crash report is installed, which runs first and writes to the log.
void InstallCrashHelp(bool show_message);

// The threads stand still while the message is open, which is not a freeze.
bool HasCrashed();

// Crashes on purpose when the crash.test setting asks for it. Call from a thread of the game.
void CrashIfTesting();

}  // namespace madden25
