// Plays a short sound when an achievement unlocks.
#pragma once

#include <rex/setting.h>

namespace rex::kernel {
class TitleRuntime;
}  // namespace rex::kernel

namespace madden25 {

// Call when the title starts, and stop before it is gone.
void StartAchievementSound(rex::kernel::TitleRuntime& title, rex::SettingsRegistry& settings);
void StopAchievementSound();

}  // namespace madden25
