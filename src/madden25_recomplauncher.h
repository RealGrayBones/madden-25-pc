// Tells RecompLauncher about achievements, when it started the game. Does nothing otherwise.
#pragma once

namespace rex::kernel {
class TitleRuntime;
}  // namespace rex::kernel

namespace madden25 {

// Call when the title starts, and stop before it is gone.
void StartRecompLauncher(rex::kernel::TitleRuntime& title);
void StopRecompLauncher();

// True when RecompLauncher shows a message with a sound for each achievement.
bool HasRecompLauncherMessage();

}  // namespace madden25
