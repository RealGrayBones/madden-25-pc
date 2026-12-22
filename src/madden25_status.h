// What the game knows about the match: mode, teams, quarter and score.
#pragma once

#include <optional>

#include <rex/kernel/title_runtime.h>
#include <rex/setting.h>

#include "discord_core.h"

namespace madden25 {

rex::Result<void> RegisterStatusSettings(rex::SettingsRegistry& settings);

// Saves the game's status texts to the folder in status.dump, next to the log of the run.
void DumpStatusTexts(rex::kernel::TitleRuntime& title);

// The latest values, or nothing when the game has not given any for a while. Any thread.
std::optional<discord::Game> GetGameStatus();

// Call when the game reads the controller. Asks for the values if the game does not do it itself.
void PollGameStatus();

}  // namespace madden25
