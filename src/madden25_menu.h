// The F1 menu in the game, and the FPS counter.
#pragma once

#include <rex/setting.h>
#include <rex/ui/ui_system.h>

namespace madden25 {

// Tells tools\4-boot.ps1 and the launcher to start the game again.
inline constexpr int kRestartExitCode = 75;

rex::Result<void> RegisterMenuSettings(rex::SettingsRegistry& settings);

// Call from OnInit, when the window is open and the settings are read.
rex::Result<void> AddMenu(rex::ui::IUISystem& ui);

}  // namespace madden25
