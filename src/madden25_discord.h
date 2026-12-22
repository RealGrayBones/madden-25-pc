// Shows the game as the player's status in the Discord app on the same PC.
#pragma once

#include <rex/setting.h>

namespace madden25 {

rex::Result<void> RegisterDiscordSettings(rex::SettingsRegistry& settings);

// False while the project has no Discord application, see README.md.
bool HasDiscordApp();

void StartDiscord();
void StopDiscord();

}  // namespace madden25
