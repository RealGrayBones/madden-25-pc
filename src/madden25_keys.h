// Shows keyboard keys in place of the Xbox buttons while "Play with keyboard" is on and the player uses
// the keyboard.
#pragma once

#include <rex/hid/input_system.h>
#include <rex/setting.h>

#include "controls_core.h"

namespace madden25 {

// Call once, before the game starts.
void StartKeyIcons(rex::SettingsRegistry& settings);
void StopKeyIcons();

// Call when the game reads the first controller, with what it gets. Tells the keyboard and the controller
// apart.
void NoteInput(rex::hid::IInputSystem& input, const rex::hid::PadState& pad);

// The kind of controller that is connected, or the one the player chose. Asking the engine for it on the UI thread can hang: the thread that
// reads the controller holds the same lock while it waits for the UI thread.
controls::Brand GetPadBrand();
bool HasPad();
// Call after a change of madden25.button_pictures.
void UpdatePadBrand();

}  // namespace madden25
