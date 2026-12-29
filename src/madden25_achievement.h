// The list of achievements, and a short sound when one unlocks.
#pragma once

#include <rex/setting.h>

namespace rex::kernel {
class TitleRuntime;
}  // namespace rex::kernel

namespace madden25 {

// The engine lists every achievement on the disc. This leaves out those that cannot be earned here. Call when the
// title starts, before anything reads the list.
void RemoveUnavailableAchievements(rex::kernel::TitleRuntime& title);

// Call when the title starts, and stop before it is gone.
void StartAchievementSound(rex::kernel::TitleRuntime& title, rex::SettingsRegistry& settings);
void StopAchievementSound();

}  // namespace madden25
