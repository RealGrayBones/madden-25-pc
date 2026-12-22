// The game's own clocks, which hold it at 60 frames per second.
#pragma once

#include <rex/setting.h>

namespace madden25 {

rex::Result<void> RegisterFpsSettings(rex::SettingsRegistry& settings);

}  // namespace madden25
