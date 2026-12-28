// The controls of the game, and what happens when the player gives one another key or button. No engine or
// Windows code, so that it can be tested alone.
#pragma once

#include <algorithm>
#include <array>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace madden25::controls {

struct Control {
  const char* bind;  // The setting is hid.keybind_<bind>.
  const char* pad;   // Its name in hid.pad_buttons. Empty for the sticks, which stay.
  // The keys of the official PC versions (Madden NFL 19 and later), as far as this game has the same controls.
  const char* keys;
  const char* use;
};

constexpr std::array<Control, 24> kControls = {{
    {"a", "PadA", "Space,Return", "Snap, choose in menus"},
    {"b", "PadB", "E,Backspace", "Go back in menus"},
    {"x", "PadX", "Q", ""},
    {"y", "PadY", "R", ""},
    {"left_shoulder", "PadLB", "C", ""},
    {"right_shoulder", "PadRB", "F", ""},
    {"left_trigger", "PadLT", "Control", "Strafe"},
    {"right_trigger", "PadRT", "Shift", "Sprint"},
    {"start", "PadStart", "Escape", "Pause"},
    {"back", "PadBack", "T,Tab", "Time-out"},
    {"lstick_press", "PadLS", "Z", ""},
    {"rstick_press", "PadRS", "X", "Throw the ball away"},
    {"lstick_up", "", "Up", "Move"},
    {"lstick_down", "", "Down", ""},
    {"lstick_left", "", "Left", ""},
    {"lstick_right", "", "Right", ""},
    {"rstick_up", "", "W", "Moves such as truck and juke"},
    {"rstick_down", "", "S", ""},
    {"rstick_left", "", "A", ""},
    {"rstick_right", "", "D", ""},
    {"dpad_up", "PadDUp", "I", ""},
    {"dpad_down", "PadDDown", "K", ""},
    {"dpad_left", "PadDLeft", "J", ""},
    {"dpad_right", "PadDRight", "L", ""},
}};
constexpr size_t kCount = kControls.size();
constexpr size_t kStart = 8;

using Keys = std::array<std::string, kCount>;    // The keys of each control, as in its setting
using Buttons = std::array<size_t, kCount>;      // The control whose button on the controller presses each one

inline bool HasButton(size_t control) { return kControls[control].pad[0] != '\0'; }

inline std::vector<std::string> Split(const std::string& text) {
  std::vector<std::string> parts;
  for (size_t at = 0; at <= text.size();) {
    const size_t end = std::min(text.find(',', at), text.size());
    std::string part = text.substr(at, end - at);
    std::erase(part, ' ');
    if (!part.empty()) parts.push_back(std::move(part));
    at = end + 1;
  }
  return parts;
}

inline std::string Join(const std::vector<std::string>& parts) {
  std::string text;
  for (const std::string& part : parts) text += (text.empty() ? "" : ",") + part;
  return text;
}

// The key replaces the ones the control had. A control that loses its only key gets those, so that every
// control keeps one.
inline void SetKey(Keys& keys, size_t control, const std::string& key) {
  const std::string before = keys[control];
  keys[control] = key;
  for (size_t i = 0; i < kCount; ++i) {
    if (i == control) continue;
    std::vector<std::string> parts = Split(keys[i]);
    if (std::erase(parts, key) == 0) continue;
    if (parts.empty())
      for (const std::string& old : Split(before))
        if (old != key) parts.push_back(old);
    keys[i] = Join(parts);
  }
}

inline Buttons GetOwnButtons() {
  Buttons buttons;
  for (size_t i = 0; i < kCount; ++i) buttons[i] = i;
  return buttons;
}

// Swaps two buttons, so that no control is ever without one.
inline void SetButton(Buttons& buttons, size_t control, size_t button) {
  const auto other = std::ranges::find(buttons, button);
  if (other == buttons.end() || !HasButton(control) || !HasButton(button)) return;
  std::swap(*other, buttons[control]);
}

inline size_t FindPad(std::string_view name) {
  for (size_t i = 0; i < kCount; ++i)
    if (HasButton(i) && name == kControls[i].pad) return i;
  return kCount;
}

// As in the setting: "PadA=PadB,PadB=PadA". The first is what the game sees, the second what is pressed.
inline std::string Format(const Buttons& buttons) {
  std::vector<std::string> parts;
  for (size_t i = 0; i < kCount; ++i)
    if (buttons[i] != i) parts.push_back(std::string(kControls[i].pad) + "=" + kControls[buttons[i]].pad);
  return Join(parts);
}

// Text that would leave a control without a button counts as empty.
inline Buttons Parse(const std::string& text) {
  Buttons buttons = GetOwnButtons();
  for (const std::string& part : Split(text)) {
    const size_t equals = part.find('=');
    if (equals == std::string::npos) continue;
    const size_t control = FindPad(std::string_view(part).substr(0, equals)), button = FindPad(std::string_view(part).substr(equals + 1));
    if (control < kCount && button < kCount) buttons[control] = button;
  }
  Buttons sorted = buttons;
  std::ranges::sort(sorted);
  return sorted == GetOwnButtons() ? buttons : GetOwnButtons();
}

// On a Nintendo controller A and B, and X and Y, have each other's places, and the engine goes by the place. Programs
// that turn one into an Xbox controller, such as Steam, go by the letter instead.
enum class Brand { kXbox, kPlayStation, kNintendo, kNintendoLetters };

// What the player chose to see. The kind of controller is only known when no other program stands between.
constexpr std::array<const char*, 4> kPictureChoices = {"auto", "xbox", "playstation", "nintendo"};

inline Brand ChooseBrand(std::string_view choice, Brand connected) {
  if (choice == kPictureChoices[1]) return Brand::kXbox;
  if (choice == kPictureChoices[2]) return Brand::kPlayStation;
  if (choice == kPictureChoices[3]) return connected == Brand::kNintendo ? connected : Brand::kNintendoLetters;
  return connected;
}

// What is printed on the button that sends this control.
inline const char* GetButtonName(size_t control, Brand brand) {
  static constexpr std::array<std::array<const char*, 4>, 12> kNames = {{
      {"A", "Cross", "B", "A"},
      {"B", "Circle", "A", "B"},
      {"X", "Square", "Y", "X"},
      {"Y", "Triangle", "X", "Y"},
      {"LB", "L1", "L", "L"},
      {"RB", "R1", "R", "R"},
      {"LT", "L2", "ZL", "ZL"},
      {"RT", "R2", "ZR", "ZR"},
      {"Menu", "Options", "+", "+"},
      {"View", "Share", "-", "-"},
      {"LS", "L3", "Left stick", "Left stick"},
      {"RS", "R3", "Right stick", "Right stick"},
  }};
  static constexpr const char* kPad[] = {"D-pad up", "D-pad down", "D-pad left", "D-pad right"};
  if (control < kNames.size()) return kNames[control][static_cast<size_t>(brand)];
  return control >= 20 && control < kCount ? kPad[control - 20] : "";
}

// The same, short enough for a small picture of a button. \x02 to \x05 are arrows, and the others are
// the colors and signs of round buttons, see key_icons_core.h.
inline std::string GetButtonLabel(size_t control, Brand brand) {
  static constexpr const char* kArrows[] = {"\x02", "\x04", "\x05", "\x03"};
  if (control >= 20 && control < kCount) return kArrows[control - 20];
  static constexpr std::pair<std::string_view, const char*> kShort[] = {
      {"Cross", "\x0e\x12"}, {"Circle", "\x0f\x13"}, {"Square", "\x10\x14"}, {"Triangle", "\x11\x15"}, {"Options", "\x18OPT"},
      {"+", "\x0c\x16"}, {"-", "\x0c\x17"}, {"Left stick", "\x0cLS"}, {"Right stick", "\x0cRS"}};
  std::string name = GetButtonName(control, brand);
  if (control < 4 && brand != Brand::kPlayStation)
    return (brand == Brand::kXbox ? "\x06\x07\x08\x0b"[control] : '\x0c') + name;
  for (const auto& [from, to] : kShort)
    if (name == from) return to;
  for (char& c : name)
    if (c >= 'a' && c <= 'z') c = static_cast<char>(c - 'a' + 'A');
  // The game's own shoulder buttons are white, so those of an Xbox controller stay light.
  return brand == Brand::kXbox ? name : (brand == Brand::kPlayStation ? '\x18' : '\x0c') + name;
}

// How the game calls it, as it was made for the Xbox 360.
inline const char* GetName(size_t control) {
  static constexpr const char* kNames[kCount] = {
      "A",         "B",          "X",          "Y",           "LB",       "RB",         "LT",         "RT",
      "Start",     "Back",       "Press LS",   "Press RS",    "Left stick up", "Left stick down", "Left stick left",
      "Left stick right", "Right stick up", "Right stick down", "Right stick left", "Right stick right",
      "D-pad up",  "D-pad down", "D-pad left", "D-pad right"};
  return kNames[control];
}

// The keys as a person would say them.
inline std::string GetKeyText(const std::string& keys) {
  std::string text;
  for (std::string part : Split(keys)) {
    static constexpr std::pair<std::string_view, std::string_view> kNames[] = {
        {"Return", "Enter"}, {"Control", "Ctrl"}, {"Escape", "Esc"}, {"RMB", "Right mouse"}, {"MMB", "Middle mouse"}};
    for (const auto& [from, to] : kNames)
      if (part == from) part = to;
    text += (text.empty() ? "" : " or ") + part;
  }
  return text.empty() ? "None" : text;
}

}  // namespace madden25::controls
