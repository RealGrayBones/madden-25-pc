// Draws the F1 menu. Knows only ImGui and the values below, so it can be tested without the game.
#pragma once

#include <imgui.h>

#include <algorithm>
#include <initializer_list>
#include <iterator>
#include <string>

namespace madden25::menu {

struct State {
  int resolution = 2;  // 720p, 1080p, 1440p, 4K. -1 hides it.
  int display = 0;     // Borderless, fullscreen, window
  int edges = 0;       // Off, on, strong
  int textures = 1;    // Original, medium, high
  int frame_rate = 1;  // 30, 60, 90, 120, or -1 for another number
  int vsync = 1;
  int show_fps = 0;
  int vibration = 1;
  int deadzone = 0;  // Off, small, medium, large
  int keyboard = 0;
  int sound = 1;
  int background_sound = 1;
  int achievement_sound = 1;
  int discord = -1;  // Off, on. -1 hides it.
  bool operator==(const State&) const = default;
};

enum class Action { kNone, kClose, kRestart, kAchievements, kAllSettings, kQuit };

class View {
 public:
  // The text font and the bold one for headings. Null uses the engine's font.
  void SetFonts(ImFont* text, ImFont* bold) {
    text_ = text;
    bold_ = bold;
  }

  // Shows the menu and changes the state. needs_restart shows that a choice waits for one.
  Action Draw(State& state, bool needs_restart, bool can_restart, const std::string& problem) {
    const ImVec2 screen = ImGui::GetIO().DisplaySize;
    s_ = std::max(0.6f, std::min(screen.x / 1920.0f, screen.y / 1080.0f));
    Action action = Action::kNone;
    ImGui::GetBackgroundDrawList()->AddRectFilled({0, 0}, screen, IM_COL32(3, 5, 9, 150));
    ImGui::SetNextWindowPos({screen.x / 2, screen.y / 2}, ImGuiCond_Always, {0.5f, 0.5f});
    ImGui::SetNextWindowSize({1000 * s_, 0}, ImGuiCond_Always);

    const ImVec4 clear(0, 0, 0, 0);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, {44 * s_, 34 * s_});
    ImGui::PushStyleVar(ImGuiStyleVar_WindowRounding, 14 * s_);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowBorderSize, 0);
    ImGui::PushStyleVar(ImGuiStyleVar_FrameRounding, 6 * s_);
    ImGui::PushStyleVar(ImGuiStyleVar_FrameBorderSize, 0);
    ImGui::PushStyleVar(ImGuiStyleVar_FramePadding, {16 * s_, 8 * s_});
    ImGui::PushStyleVar(ImGuiStyleVar_ItemSpacing, {8 * s_, 6 * s_});
    ImGui::PushStyleColor(ImGuiCol_WindowBg, ImVec4(0.035f, 0.045f, 0.07f, 0.96f));
    ImGui::PushStyleColor(ImGuiCol_Text, kText);
    ImGui::PushStyleColor(ImGuiCol_NavCursor, kText);
    ImGui::PushStyleColor(ImGuiCol_ChildBg, clear);
    ImGui::PushFont(text_, 21 * s_);
    const ImGuiWindowFlags flags = ImGuiWindowFlags_NoDecoration | ImGuiWindowFlags_NoMove |
                                   ImGuiWindowFlags_NoSavedSettings;
    if (ImGui::Begin("Options##madden25", nullptr, flags)) {
      ImGui::PushFont(bold_, 44 * s_);
      ImGui::TextUnformatted("Options");
      ImGui::PopFont();

      Heading("Picture");
      if (state.resolution >= 0) {
        Row("Resolution", state.resolution, {"720p", "1080p", "1440p", "4K"});
        ImGui::SetCursorPosX(330 * s_);
        Note("4K is experimental. Expect bugs.", state.resolution == 3 ? kAccent : kDim);
      }
      Row("Display", state.display, {"Borderless", "Fullscreen", "Window"});
      Row("Smooth edges", state.edges, {"Off", "On", "Strong"});
      Row("Texture detail", state.textures, {"Original", "Medium", "High"});
      Row("Frame rate", state.frame_rate, {"30", "60", "90", "120"});
      ImGui::SetCursorPosX(330 * s_);
      if (state.frame_rate < 0)
        Note("You set another number in the launcher. Picking one here replaces it.", kAccent);
      else
        Note("90 and 120 are experimental. Expect bugs.", state.frame_rate > 1 ? kAccent : kDim);
      Row("VSync", state.vsync, {"Off", "On"});
      ImGui::SameLine();
      Note("Off: faster, but can tear", state.vsync == 0 ? kAccent : kDim);
      Row("Show FPS", state.show_fps, {"Off", "On"});
      Heading("Controls");
      Row("Vibration", state.vibration, {"Off", "On"});
      Row("Stick deadzone", state.deadzone, {"Off", "Small", "Medium", "Large"});
      Row("Play with keyboard", state.keyboard, {"Off", "On"});
      Heading("Sound");
      Row("Game sound", state.sound, {"Off", "On"});
      Row("Sound in background", state.background_sound, {"Off", "On"});
      Row("Achievement sound", state.achievement_sound, {"Off", "On"});
      if (state.discord >= 0) {
        Heading("Discord");
        Row("Show as status", state.discord, {"Off", "On"});
      }

      ImGui::Dummy({0, 8 * s_});
      if (!problem.empty()) {
        Note(problem.c_str(), kAccent);
      } else if (needs_restart) {
        Note(can_restart ? "Resolution and Smooth edges change after a restart. Save your game first."
                         : "Resolution and Smooth edges change the next time you start the game.",
             kAccent);
      } else {
        Note("The game keeps running while this is open, so pause it first.", kDim);
      }
      ImGui::Dummy({0, 2 * s_});
      if (needs_restart && can_restart) {
        if (Button("Restart now", true)) action = Action::kRestart;
        ImGui::SameLine();
      }
      if (Button("Achievements", false)) action = Action::kAchievements;
      ImGui::SameLine();
      if (Button("All settings", false)) action = Action::kAllSettings;
      ImGui::SameLine();
      // The second press quits.
      if (Button(sure_ ? "Quit without saving?###quit" : "Quit game###quit", sure_)) {
        if (sure_) action = Action::kQuit;
        sure_ = true;
      } else if (sure_ && ImGui::IsMouseClicked(ImGuiMouseButton_Left) && !ImGui::IsItemHovered()) {
        sure_ = false;
      }
      const float close = ImGui::CalcTextSize("Close").x + 32 * s_;
      ImGui::SameLine(ImGui::GetWindowWidth() - 44 * s_ - close);
      if (Button("Close", false)) action = Action::kClose;
    }
    ImGui::End();
    ImGui::PopFont();
    ImGui::PopStyleColor(4);
    ImGui::PopStyleVar(7);
    if (ImGui::IsKeyPressed(ImGuiKey_Escape, false)) action = Action::kClose;
    return action;
  }

  void Reset() { sure_ = false; }

 private:
  static constexpr ImVec4 kText{0.96f, 0.97f, 0.98f, 1};
  static constexpr ImVec4 kDim{0.66f, 0.7f, 0.76f, 1};
  static constexpr ImVec4 kAccent{1, 0.77f, 0.18f, 1};
  static constexpr ImVec4 kAccentHover{1, 0.84f, 0.41f, 1};
  static constexpr ImVec4 kInk{0.08f, 0.09f, 0.1f, 1};
  static constexpr ImVec4 kField{0.13f, 0.16f, 0.22f, 1};
  static constexpr ImVec4 kFieldHover{0.2f, 0.24f, 0.32f, 1};

  void Note(const char* text, const ImVec4& color) {
    ImGui::PushStyleColor(ImGuiCol_Text, color);
    ImGui::TextWrapped("%s", text);
    ImGui::PopStyleColor();
  }

  void Heading(const char* text) {
    ImGui::Dummy({0, 6 * s_});
    ImGui::PushFont(bold_, 18 * s_);
    ImGui::TextColored(kAccent, "%s", text);
    ImGui::PopFont();
  }

  bool Button(const char* label, bool strong) {
    ImGui::PushStyleColor(ImGuiCol_Button, strong ? kAccent : kField);
    ImGui::PushStyleColor(ImGuiCol_ButtonHovered, strong ? kAccentHover : kFieldHover);
    ImGui::PushStyleColor(ImGuiCol_ButtonActive, strong ? kAccentHover : kFieldHover);
    ImGui::PushStyleColor(ImGuiCol_Text, strong ? kInk : kText);
    const bool pressed = ImGui::Button(label);
    ImGui::PopStyleColor(4);
    return pressed;
  }

  // A name on the left and its choices side by side on the right.
  void Row(const char* name, int& value, std::initializer_list<const char*> choices) {
    ImGui::PushID(name);
    ImGui::AlignTextToFramePadding();
    ImGui::TextUnformatted(name);
    const float gap = 8 * s_;
    const float left = 330 * s_;
    const float width = (1000 * s_ - left - 44 * s_ - gap * 3) / 4;
    int index = 0;
    for (const char* choice : choices) {
      ImGui::SameLine(left + index * (width + gap));
      const bool selected = index == value;
      ImGui::PushStyleColor(ImGuiCol_Button, selected ? kAccent : kField);
      ImGui::PushStyleColor(ImGuiCol_ButtonHovered, selected ? kAccent : kFieldHover);
      ImGui::PushStyleColor(ImGuiCol_ButtonActive, kAccentHover);
      ImGui::PushStyleColor(ImGuiCol_Text, selected ? kInk : kText);
      if (ImGui::Button(choice, {width, 0})) value = index;
      ImGui::PopStyleColor(4);
      ++index;
    }
    ImGui::PopID();
  }

  ImFont* text_ = nullptr;
  ImFont* bold_ = nullptr;
  float s_ = 1;
  bool sure_ = false;
};

}  // namespace madden25::menu
