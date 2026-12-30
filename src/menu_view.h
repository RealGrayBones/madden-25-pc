// Draws the F1 menu. Knows only ImGui and the values below, so it can be tested without the game.
#pragma once

#include <imgui.h>

#include <algorithm>
#include <initializer_list>
#include <iterator>
#include <string>
#include <vector>

namespace madden25::menu {

// The first five are also in the launcher (launcher\Launcher.cs), with the same names, order and choices.
struct State {
  int automatic = -1;  // Follows what the launcher picked for this PC. -1 when the launcher did not say.
  int resolution = 2;  // 720p, 1080p, 1440p, 4K. -1 hides it.
  int display = 0;     // Borderless, fullscreen, window
  int edges = 0;       // Off, on, strong
  int textures = 1;    // Original, medium, high
  int frame_rate = 60;
  int vsync = 1;
  int show_fps = 0;  // Off, the number, details
  int vibration = 1;
  int deadzone = 0;  // Off, small, medium, large
  int keyboard = 0;
  int sound = 1;
  int background_sound = 1;
  int achievement_sound = 0;
  int discord = -1;  // Off, on. -1 hides it.
  bool operator==(const State&) const = default;
};

// As in launcher\Core.cs
constexpr int kSlowest = 30, kFastest = 240;
constexpr int kRates[] = {30, 60, 90, 120};
struct Preset {
  int resolution, frame_rate;
};
constexpr Preset kPresets[] = {{0, 60}, {1, 60}, {2, 60}};  // Low, medium, high

enum class Action { kNone, kClose, kRestart, kAchievements, kAllSettings, kQuit };

// The page with the keys and buttons
struct Controls {
  struct Row {
    std::string name, use, key, button;  // No button for the sticks, which stay
  };
  std::vector<Row> rows;             // The buttons first, then the directions
  int waiting = -1;                  // The row that gets the next key
  int waiting_button = -1;           // The row that gets the next button of the controller
  bool keyboard = true, controller = true;
  int pictures = 0;                  // Auto, Xbox, PlayStation, Switch
};

struct ControlsAction {
  enum Kind { kNone, kBack, kWait, kWaitButton, kPictures, kResetKeys, kResetButtons } kind = kNone;
  int row = -1;
};

class View {
 public:
  // The text font and the bold one for headings. Null uses the engine's font.
  void SetFonts(ImFont* text, ImFont* bold) {
    text_ = text;
    bold_ = bold;
  }

  // Shows the menu and changes the state. needs_restart shows that a choice waits for one.
  Action Draw(State& state, bool needs_restart, bool can_restart, const std::string& problem) {
    Action action = Action::kNone;
    Window([&] { action = DrawMain(state, needs_restart, can_restart, problem); });
    if (ImGui::IsKeyPressed(ImGuiKey_Escape, false)) action = Action::kClose;
    return action;
  }

  bool ShowsControls() const { return controls_; }

  ControlsAction DrawControls(const Controls& controls, const std::string& problem) {
    ControlsAction action;
    Window([&] { action = DrawControlsPage(controls, problem); });
    // While a row waits, Esc is for the row.
    if (controls.waiting < 0 && controls.waiting_button < 0 && ImGui::IsKeyPressed(ImGuiKey_Escape, false)) action = {ControlsAction::kBack};
    if (action.kind == ControlsAction::kBack) controls_ = false;
    return action;
  }

  void Reset() { sure_ = controls_ = other_ = false; }

 private:
  template <typename Content>
  void Window(const Content& content) {
    const ImVec2 screen = ImGui::GetIO().DisplaySize;
    s_ = std::max(0.6f, std::min(screen.x / 1920.0f, screen.y / 1080.0f));
    ImGui::GetBackgroundDrawList()->AddRectFilled({0, 0}, screen, IM_COL32(3, 5, 9, 150));
    ImGui::SetNextWindowPos({screen.x / 2, screen.y / 2}, ImGuiCond_Always, {0.5f, 0.5f});
    ImGui::SetNextWindowSize({1000 * s_, 0}, ImGuiCond_Always);

    const ImVec4 clear(0, 0, 0, 0);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, {44 * s_, 26 * s_});
    ImGui::PushStyleVar(ImGuiStyleVar_WindowRounding, 14 * s_);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowBorderSize, 0);
    ImGui::PushStyleVar(ImGuiStyleVar_FrameRounding, 6 * s_);
    ImGui::PushStyleVar(ImGuiStyleVar_FrameBorderSize, 0);
    ImGui::PushStyleVar(ImGuiStyleVar_FramePadding, {16 * s_, 8 * s_});
    ImGui::PushStyleVar(ImGuiStyleVar_ItemSpacing, {8 * s_, 5 * s_});
    ImGui::PushStyleColor(ImGuiCol_WindowBg, ImVec4(0.035f, 0.045f, 0.07f, 0.96f));
    ImGui::PushStyleColor(ImGuiCol_Text, kText);
    ImGui::PushStyleColor(ImGuiCol_NavCursor, kText);
    ImGui::PushStyleColor(ImGuiCol_ChildBg, clear);
    ImGui::PushFont(text_, 21 * s_);
    const ImGuiWindowFlags flags = ImGuiWindowFlags_NoDecoration | ImGuiWindowFlags_NoMove |
                                   ImGuiWindowFlags_NoSavedSettings;
    if (ImGui::Begin("Options##madden25", nullptr, flags)) content();
    ImGui::End();
    ImGui::PopFont();
    ImGui::PopStyleColor(4);
    ImGui::PopStyleVar(7);
  }

  Action DrawMain(State& state, bool needs_restart, bool can_restart, const std::string& problem) {
    Action action = Action::kNone;
    ImGui::PushFont(bold_, 44 * s_);
    ImGui::TextUnformatted("Options");
    ImGui::PopFont();

    Heading("Picture");
    if (state.resolution >= 0) {
      DrawPresets(state);
      const int resolution = state.resolution;
      Row("Resolution", state.resolution, {"720p", "1080p", "1440p", "4K"});
      if (state.resolution != resolution && state.automatic == 1) state.automatic = 0;
      Below("4K is experimental. Expect bugs.", state.resolution == 3);
    }
    DrawFrameRate(state);
    Row("Display", state.display, {"Borderless", "Fullscreen", "Window"});
    Row("VSync", state.vsync, {"Off", "On"});
    ImGui::SameLine();
    ImGui::SetCursorPosY(ImGui::GetCursorPosY() + 3 * s_);
    Small("Off ignores your monitor's limit, but the picture can tear.", state.vsync == 0);
    Row("Smooth edges", state.edges, {"Off", "On", "Strong"});
    Row("Texture detail", state.textures, {"Original", "Medium", "High"});
    Row("Show FPS", state.show_fps, {"Off", "On", "Details"});
    Heading("Controls");
    Row("Vibration", state.vibration, {"Off", "On"});
    Row("Stick deadzone", state.deadzone, {"Off", "Small", "Medium", "Large"});
    Row("Play with keyboard", state.keyboard, {"Off", "On"});
    ImGui::AlignTextToFramePadding();
    ImGui::TextUnformatted("Keys and buttons");
    ImGui::SameLine(kLeft * s_);
    const float place = (1000 - kLeft - 44 - 8 * 4) / 5;
    if (Button("Change", false, place * s_)) controls_ = true;
    ImGui::SameLine();
    Note("Choose your own, for the keyboard and the controller", kDim);
    Heading("Sound");
    Row("Game sound", state.sound, {"Off", "On"});
    Row("Sound in background", state.background_sound, {"Off", "On"});
#ifdef _WIN32  // Only made for Windows so far.
    Row("Achievement sound", state.achievement_sound, {"Off", "On"});
#endif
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
    return action;
  }

  void DrawPresets(State& state) {
    int shown = 3;
    for (int i = 0; i < 3; ++i)
      if (state.resolution == kPresets[i].resolution && state.frame_rate == kPresets[i].frame_rate) shown = i;
    int choice = state.automatic == 1 ? 0 : shown + 1;
    if (state.automatic < 0) {
      choice = shown;
      Row("Graphics", choice, {"Low", "Medium", "High", "Custom"});
      if (choice == shown) return;
      ++choice;
    } else {
      const int before = choice;
      Row("Graphics", choice, {"Automatic", "Low", "Medium", "High", "Custom"});
      Below(choice == 0 ? "Fits your graphics card and monitor." : "Automatic picks what fits your graphics card and monitor.", false);
      if (choice == before) return;
      state.automatic = choice == 0;
    }
    other_ = false;
    // Automatic gets its values from the launcher's file, and Custom changes nothing.
    if (choice < 1 || choice > 3) return;
    state.resolution = kPresets[choice - 1].resolution;
    state.frame_rate = kPresets[choice - 1].frame_rate;
  }

  void DrawFrameRate(State& state) {
    const auto found = std::find(std::begin(kRates), std::end(kRates), state.frame_rate);
    const bool other = other_ || found == std::end(kRates);
    const int before = other ? 4 : static_cast<int>(found - std::begin(kRates));
    int choice = before;
    Row("Frame rate", choice, {"30", "60", "90", "120", "Other"});
    const int old = state.frame_rate;
    if (choice != before) {
      other_ = choice == 4;
      if (other_) typed_ = old;
      else state.frame_rate = kRates[choice];
    }
    if (choice == 4) {
      if (!editing_) typed_ = old;
      ImGui::SetCursorPosX(kLeft * s_);
      ImGui::PushItemFlag(ImGuiItemFlags_ButtonRepeat, true);
      if (Button("-", false, 48 * s_)) --typed_;
      const bool less = ImGui::IsItemActive();
      ImGui::SameLine();
      ImGui::PopItemFlag();
      ImGui::SetNextItemWidth(90 * s_);
      ImGui::PushStyleColor(ImGuiCol_FrameBg, kField);
      ImGui::InputInt("##number", &typed_, 0, 0, ImGuiInputTextFlags_AutoSelectAll);
      ImGui::PopStyleColor();
      const bool typing = ImGui::IsItemActive();
      ImGui::SameLine();
      ImGui::PushItemFlag(ImGuiItemFlags_ButtonRepeat, true);
      if (Button("+", false, 48 * s_)) ++typed_;
      const bool more = ImGui::IsItemActive();
      ImGui::PopItemFlag();
      ImGui::SameLine();
      ImGui::SetCursorPosY(ImGui::GetCursorPosY() + 3 * s_);
      Small("Any number from 30 to 240. Above 60 is experimental.", state.frame_rate > 60);
      // Used once the button or the field is let go, so that the game does not get every number on the way.
      editing_ = less || typing || more;
      if (!typing) typed_ = std::clamp(typed_, kSlowest, kFastest);
      if (!editing_) state.frame_rate = typed_;
    } else {
      editing_ = false;
      Below("Above 60 is experimental. Expect bugs.", state.frame_rate > 60);
    }
    if (state.frame_rate != old && state.automatic == 1) state.automatic = 0;
  }

  // What a row means, under its choices
  void Below(const char* text, bool strong) {
    ImGui::SetCursorPos({kLeft * s_, ImGui::GetCursorPosY() - 2 * s_});
    Small(text, strong);
  }

  void Small(const char* text, bool strong) {
    ImGui::PushFont(text_, 16 * s_);
    Note(text, strong ? kAccent : kDim);
    ImGui::PopFont();
  }

  ControlsAction DrawControlsPage(const Controls& controls, const std::string& problem) {
    ControlsAction action;
    ImGui::PushFont(bold_, 44 * s_);
    ImGui::TextUnformatted("Keys and buttons");
    ImGui::PopFont();
    if (controls.waiting >= 0)
      Note(("Press the new key for " + controls.rows[controls.waiting].name + ". Esc or a left click cancels.").c_str(), kAccent);
    else if (controls.waiting_button >= 0 && !controls.controller)
      Note("No controller is connected. Connect one and press its button. Esc cancels.", kAccent);
    else if (controls.waiting_button >= 0)
      Note(("Press the button on your controller for " + controls.rows[controls.waiting_button].name + ". Esc or a left click cancels.").c_str(), kAccent);
    else
      Note("Click a key or a button, and then press the new one.", kDim);
    ImGui::Dummy({0, 6 * s_});
    const float half = 444 * s_;
    const size_t left = 12;
    const float top = ImGui::GetCursorPosY(), x = ImGui::GetCursorPosX();
    float bottom = top;
    for (size_t side = 0; side < 2; ++side) {
      const float at = x + side * (half + 24 * s_);
      Column("In the game", {at, top});
      Column("Keyboard", {at + 194 * s_, top});
      Column("Controller", {at + 324 * s_, top});
      ImGui::SetCursorPos({at, top + 30 * s_});
      for (size_t i = side * left; i < std::min(controls.rows.size(), (side + 1) * left); ++i)
        DrawControl(controls, static_cast<int>(i), at, action);
      bottom = std::max(bottom, ImGui::GetCursorPosY());
    }
    ImGui::SetCursorPos({x, bottom + 10 * s_});
    int pictures = controls.pictures;
    Row("Button pictures", pictures, {"Auto", "Xbox", "PlayStation", "Switch"});
    if (pictures != controls.pictures) action = {ControlsAction::kPictures, pictures};
    ImGui::Dummy({0, 4 * s_});
    Note(!problem.empty() ? problem.c_str()
         : !controls.keyboard ? "Play with keyboard is off, so the keys do nothing until you turn it on."
                              : "If another control had it, that one gets the old key or button.",
         !problem.empty() || !controls.keyboard ? kAccent : kDim);
    ImGui::Dummy({0, 2 * s_});
    if (Button("Reset keys", false)) action = {ControlsAction::kResetKeys};
    ImGui::SameLine();
    if (Button("Reset controller", false)) action = {ControlsAction::kResetButtons};
    const float back = ImGui::CalcTextSize("Back").x + 32 * s_;
    ImGui::SameLine(ImGui::GetWindowWidth() - 44 * s_ - back);
    if (Button("Back", true)) action = {ControlsAction::kBack};
    return action;
  }

  void Column(const char* name, const ImVec2& at) {
    ImGui::SetCursorPos(at);
    ImGui::PushFont(bold_, 16 * s_);
    ImGui::TextColored(kAccent, "%s", name);
    ImGui::PopFont();
  }

  void DrawControl(const Controls& controls, int index, float at, ControlsAction& action) {
    const Controls::Row& row = controls.rows[index];
    ImGui::PushID(index);
    const float top = ImGui::GetCursorPosY(), height = 44 * s_;
    ImGui::SetCursorPos({at, top + (row.use.empty() ? 9 : 0) * s_});
    ImGui::TextUnformatted(row.name.c_str());
    if (!row.use.empty()) {
      ImGui::SetCursorPos({at, top + 22 * s_});
      ImGui::PushFont(text_, 15 * s_);
      ImGui::TextColored(kDim, "%s", row.use.c_str());
      ImGui::PopFont();
    }
    const bool waiting = controls.waiting == index;
    ImGui::PushStyleVar(ImGuiStyleVar_FramePadding, {4 * s_, 8 * s_});
    ImGui::PushFont(text_, 18 * s_);
    ImGui::SetCursorPos({at + 194 * s_, top});
    if (Field((waiting ? "Press a key" : row.key) + "###key", 122 * s_, waiting)) action = {ControlsAction::kWait, waiting ? -1 : index};
    if (!row.button.empty()) {
      ImGui::SetCursorPos({at + 324 * s_, top});
      const bool asks = controls.waiting_button == index;
      if (Field((asks ? "Press button" : row.button) + "###button", 120 * s_, asks)) action = {ControlsAction::kWaitButton, asks ? -1 : index};
    }
    ImGui::PopFont();
    ImGui::PopStyleVar();
    ImGui::SetCursorPos({at, top + height});
    ImGui::Dummy({0, 0});
    ImGui::SetCursorPos({at, top + height});
    ImGui::PopID();
  }

  bool Field(const std::string& label, float width, bool strong) {
    ImGui::PushStyleColor(ImGuiCol_Button, strong ? kAccent : kField);
    ImGui::PushStyleColor(ImGuiCol_ButtonHovered, strong ? kAccentHover : kFieldHover);
    ImGui::PushStyleColor(ImGuiCol_ButtonActive, strong ? kAccentHover : kFieldHover);
    ImGui::PushStyleColor(ImGuiCol_Text, strong ? kInk : kText);
    const bool pressed = ImGui::Button(label.c_str(), {width, 38 * s_});
    ImGui::PopStyleColor(4);
    return pressed;
  }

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

  bool Button(const char* label, bool strong, float width = 0) {
    ImGui::PushStyleColor(ImGuiCol_Button, strong ? kAccent : kField);
    ImGui::PushStyleColor(ImGuiCol_ButtonHovered, strong ? kAccentHover : kFieldHover);
    ImGui::PushStyleColor(ImGuiCol_ButtonActive, strong ? kAccentHover : kFieldHover);
    ImGui::PushStyleColor(ImGuiCol_Text, strong ? kInk : kText);
    const bool pressed = ImGui::Button(label, {width, 0});
    ImGui::PopStyleColor(4);
    return pressed;
  }

  // A name on the left and its choices side by side on the right.
  void Row(const char* name, int& value, std::initializer_list<const char*> choices) {
    ImGui::PushID(name);
    ImGui::AlignTextToFramePadding();
    ImGui::TextUnformatted(name);
    const float gap = 8 * s_;
    const float left = kLeft * s_;
    // Five in a row, as in the launcher
    const float width = (1000 * s_ - left - 44 * s_ - gap * 4) / 5;
    ImGui::PushStyleVar(ImGuiStyleVar_FramePadding, {4 * s_, 8 * s_});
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
    ImGui::PopStyleVar();
    ImGui::PopID();
  }

  static constexpr float kLeft = 300;

  ImFont* text_ = nullptr;
  ImFont* bold_ = nullptr;
  float s_ = 1;
  bool sure_ = false;
  bool controls_ = false;  // The page with the keys and buttons
  bool other_ = false;     // The player chose "Other" for the frame rate
  bool editing_ = false;
  int typed_ = 60;
};

}  // namespace madden25::menu
