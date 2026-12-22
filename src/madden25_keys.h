// Shows keyboard keys in place of the Xbox buttons while "Play with keyboard" is on and the player uses
// the keyboard.
#pragma once

#include <rex/hid/input_system.h>
#include <rex/setting.h>

namespace madden25 {

// Call once, before the game starts.
void StartKeyIcons(rex::SettingsRegistry& settings);
void StopKeyIcons();

// Call when the game reads the first controller, with what it gets. Tells the keyboard and the controller
// apart.
void NoteInput(rex::hid::IInputSystem& input, const rex::hid::PadState& pad);

}  // namespace madden25
