// Writes a report when the game stops drawing.
#pragma once

#include <rex/setting.h>

namespace madden25 {

rex::Result<void> RegisterFreezeSettings(rex::SettingsRegistry& settings);

// Call when the game starts and before the program ends.
void StartFreezeReport();
void StopFreezeReport();

}  // namespace madden25
