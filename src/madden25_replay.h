// Records controller input to a file and plays it back. See replay_core.h for the file format.
#pragma once

#include <vector>

#include <rex/module.h>
#include <rex/setting.h>

namespace madden25 {

rex::Result<void> RegisterReplaySettings(rex::SettingsRegistry& settings);

// The input driver "replay" as a module compiled into the program.
rex::IModule* GetReplayModule();

}  // namespace madden25
