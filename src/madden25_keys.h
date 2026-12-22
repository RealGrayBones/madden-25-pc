// Shows keyboard keys in place of the Xbox buttons while "Play with keyboard" is on.
#pragma once

#include <rex/setting.h>

namespace madden25 {

// Call once, before the game starts.
void StartKeyIcons(rex::SettingsRegistry& settings);
void StopKeyIcons();

}  // namespace madden25
