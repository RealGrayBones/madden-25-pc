#include "madden25_menu.h"

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <memory>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include <imgui.h>
#include <rex/app/app.h>
#include <rex/gpu/graphics_system.h>
#include <rex/hid/input_system.h>
#include <rex/input_keys.h>
#include <rex/logging/log_category.h>
#include <rex/platform/perf.h>
#include <rex/settings_registry.h>

#include "controls_core.h"
#include "hint_view.h"
#include "launcher_file.h"
#include "madden25_discord.h"
#include "madden25_keys.h"
#include "menu_view.h"
#include "performance_view.h"

namespace madden25 {
namespace {

class MenuSettings final : public rex::SettingOwner {
 public:
  MenuSettings() : SettingOwner("madden25") {}
  REX_SETTING(bool, show_fps, false, "Show the frame rate in the corner");
  REX_SETTING(bool, show_details, false, "With show_fps, also show a graph and what holds the frame rate back");
  REX_SETTING(bool, logo_tag, true, "Adds \"PC PORT\" to the logo of the title screen");
  REX_SETTING(std::string, button_pictures, "auto", "The buttons that the game shows: auto, xbox, playstation or nintendo");
  REX_SETTING(bool, achievement_sound, false, "Play a sound when an achievement unlocks");
  REX_SETTING(std::filesystem::path, launcher_file, "",
              "The launcher's settings file, where the menu saves the resolution and display mode",
              rex::kInitOnly);
};

MenuSettings& Own() {
  static MenuSettings settings;
  return settings;
}

rex::SettingsRegistry* g_settings = nullptr;
ImFont* g_font = nullptr;
ImFont* g_bold = nullptr;
ImFont* g_letters = nullptr;

// The letters of launcher\Lettering.cs as a font. Saira is under the SIL Open Font License: launcher\Saira-OFL.txt.
#pragma clang diagnostic push
#pragma clang diagnostic ignored "-Wpragmas"
#pragma clang diagnostic ignored "-Wunknown-warning-option"
#pragma clang diagnostic ignored "-Wc23-extensions"
constexpr unsigned char kLetters[] = {
#embed "saira.ttf"
};
#pragma clang diagnostic pop

// The engine's own font is made of pixels and only looks right when it is small.
ImFont* LoadWindowsFont(ImFontAtlas& fonts, const char* file) {
  const char* windows = std::getenv("SystemRoot");
  const std::string path = std::string(windows ? windows : "C:\\Windows") + "/Fonts/" + file;
  std::error_code error;
  if (!std::filesystem::exists(path, error)) return nullptr;
  return fonts.AddFontFromFileTTF(path.c_str(), 20.0f);
}

constexpr std::array kResolutions = {"720p", "1080p", "1440p", "4K"};
constexpr std::array kDisplays = {"borderless", "exclusive", "window"};
constexpr std::array kEdges = {"none", "fxaa", "fxaa_extreme"};
constexpr std::array kTextures = {"-1", "3", "5"};

constexpr std::array kDeadzones = {"0", "0.08", "0.15", "0.25"};

std::string Get(std::string_view name) {
  const auto found = g_settings->Find(name);
  return found ? (*found)->GetText() : std::string();
}

bool GetBool(std::string_view name) { return Get(name) == "true"; }

template <size_t kCount>
int IndexOf(const std::array<const char*, kCount>& values, const std::string& value, int other) {
  for (size_t i = 0; i < kCount; ++i)
    if (value == values[i]) return static_cast<int>(i);
  return other;
}

// The choice closest to a number, so a value from the full settings list shows something sensible.
int DeadzoneIndex() {
  const double value = std::strtod(Get("hid.left_stick_deadzone").c_str(), nullptr);
  int best = 0;
  for (int i = 1; i < static_cast<int>(kDeadzones.size()); ++i)
    if (std::abs(std::strtod(kDeadzones[i], nullptr) - value) <
        std::abs(std::strtod(kDeadzones[best], nullptr) - value))
      best = i;
  return best;
}

// 0 is the game's own choice, 60.
int GetFrameRate() {
  const int rate = static_cast<int>(std::lround(std::strtod(Get("fps.rate").c_str(), nullptr)));
  return rate <= 0 ? 60 : rate;
}

int64_t GetFrameCounter(const char* name) {
  const auto id = rex::platform::FindCounter(name);
  return id ? rex::platform::GetSnapshotCounter(*id) : 0;
}

// Closes itself when the setting goes off.
class FpsCounter final : public rex::ui::DialogBase {
 public:
  static inline bool open = false;
  ~FpsCounter() override { open = false; }
  bool Draw(ImGuiIO& io) override {
    if (!Own().show_fps.Get()) return false;
    rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS();
    const rex::gpu::FrameStats stats = graphics ? graphics->GetFrameStats() : rex::gpu::FrameStats{};
    if (Own().show_details.Get()) {
      if (stats.frame_count != last_) {
        last_ = stats.frame_count;
        history_.Add({static_cast<int>(GetFrameCounter("frame_time_us")), static_cast<int>(GetFrameCounter("gpu_wait_us"))});
      }
      const double rate = std::strtod(Get("fps.rate").c_str(), nullptr);
      view_.Draw(history_, rate > 0 ? rate : 60, g_font, g_bold);
      return true;
    }
    char text[32];
    std::snprintf(text, sizeof(text), "%.0f FPS", stats.fps);
    const float size = std::max(16.0f, io.DisplaySize.y / 45);
    ImDrawList* list = ImGui::GetForegroundDrawList();
    list->AddText(g_bold, size, {size * 0.6f + 1, size * 0.4f + 2}, IM_COL32(0, 0, 0, 200), text);
    list->AddText(g_bold, size, {size * 0.6f, size * 0.4f}, IM_COL32(255, 196, 46, 255), text);
    return true;
  }

 private:
  performance::History history_;
  performance::View view_;
  uint64_t last_ = 0;
};

void UpdateFpsCounter(rex::ui::IUISystem& ui) {
  if (!Own().show_fps.Get() || FpsCounter::open) return;
  FpsCounter::open = true;
  ui.AddDialog(std::make_unique<FpsCounter>());
}

// Says once after the start which key opens the menu, and goes when the player opens it.
class Hint final : public rex::ui::DialogBase {
 public:
  static inline bool done = false;
  bool Draw(ImGuiIO&) override {
    // The player can have given the menu another key, or none.
    const std::string key = Get("ui.bind.menu");
    return !done && !key.empty() && view_.Draw(key, g_letters, g_font);
  }

 private:
  hint::View view_;
};

class Menu final : public rex::ui::DialogBase, private rex::ui::IUIEventListener {
 public:
  explicit Menu(rex::ui::IUISystem& ui) : ui_(ui), listening_(ui.AddEventListener(*this)) { view_.SetFonts(g_font, g_bold); }

  bool WantsExclusiveInput() const override { return true; }

  void OnShow() override {
    Hint::done = true;
    view_.Reset();
    problem_.clear();
    waiting_ = waiting_button_ = -1;
    let_go_ = close_ = false;
  }

  bool Draw(ImGuiIO& io) override {
    if (close_) return false;
    if (view_.ShowsControls()) {
      DrawControls();
      // The key that a control waits for must not also move through the menu.
      if (waiting_ >= 0 || waiting_button_ >= 0)
        io.ConfigFlags &= ~ImGuiConfigFlags_NavEnableKeyboard;
      else
        io.ConfigFlags |= ImGuiConfigFlags_NavEnableKeyboard;
      return true;
    }
    io.ConfigFlags |= ImGuiConfigFlags_NavEnableKeyboard;
    const menu::State before = Read();
    if (!started_) {
      started_ = true;
      at_start_ = before;
    }
    menu::State state = before;
    const bool restart = state.resolution != at_start_.resolution || state.edges != at_start_.edges;
    const menu::Action action = view_.Draw(state, restart, HasLauncher(), problem_);
    if (!(state == before)) Apply(before, state);
    switch (action) {
      case menu::Action::kClose:
        return false;
      case menu::Action::kRestart:
        rex::app::RequestShutdown(kRestartExitCode);
        return false;
      case menu::Action::kQuit:
        rex::app::RequestShutdown(0);
        return false;
      case menu::Action::kAchievements:
        ui_.ShowOverlay("achievements", true);
        return false;
      case menu::Action::kAllSettings:
        ui_.ShowOverlay("settings", true);
        return false;
      case menu::Action::kNone:
        break;
    }
    return true;
  }

 private:
  void OnUIEvent(const rex::ui::UIEvent&) override {}

  // The engine opens the menu with F1, but does not see the key while the menu has the keyboard. It always passes on
  // that a key is let go: the first time is still the press that opened the menu, the second time closes it.
  void OnInputEvent(rex::InputEvent& event) override {
    using Type = rex::InputEvent::Type;
    const bool up = event.type == Type::kKeyUp;
    if (!up && !(event.type == Type::kKeyDown && event.repeat)) return;
    rex::hid::IInputSystem* input = REX_INPUT();
    if (!input) return;
    const auto chord = input->ParseKeyChord(Get("ui.bind.menu"));
    if (!chord || chord->key != event.key) return;
    if (!up)
      event.handled = true;  // Held down, it must not open and close the menu over and over.
    else if (std::exchange(let_go_, true))
      close_ = true;
  }

  static bool HasLauncher() { return !Own().launcher_file.Get().empty(); }

  static std::string GetBindName(size_t control) { return std::string("hid.keybind_") + controls::kControls[control].bind; }

  void DrawControls() {
    controls::Keys keys;
    for (size_t i = 0; i < controls::kCount; ++i) keys[i] = Get(GetBindName(i));
    controls::Buttons buttons = controls::Parse(Get("hid.pad_buttons"));
    const controls::Brand brand = GetPadBrand();
    menu::Controls shown;
    shown.waiting = waiting_;
    shown.waiting_button = waiting_button_;
    shown.controller = HasPad();
    shown.pictures = IndexOf(controls::kPictureChoices, Own().button_pictures.Get(), 0);
    shown.keyboard = GetBool("hid.mnk_mode");
    for (size_t i = 0; i < controls::kCount; ++i) {
      shown.rows.push_back({controls::GetName(i), controls::kControls[i].use, controls::GetKeyText(keys[i]),
                            controls::HasButton(i) ? controls::GetButtonName(buttons[i], brand) : ""});
    }
    const menu::ControlsAction action = view_.DrawControls(shown, problem_);
    using Kind = menu::ControlsAction;
    switch (action.kind) {
      case Kind::kNone:
        // A click beside the keys gives up.
        if (ImGui::IsMouseClicked(ImGuiMouseButton_Left)) waiting_ = waiting_button_ = -1;
        break;
      case Kind::kBack:
        waiting_ = waiting_button_ = -1;
        break;
      case Kind::kWait:
        waiting_ = action.row;
        waiting_button_ = -1;
        held_ = GetKeysDown();
        picked_.clear();
        return;
      case Kind::kWaitButton:
        waiting_button_ = action.row;
        waiting_ = -1;
        held_buttons_ = GetButtonsDown();
        return;
      case Kind::kResetKeys:
        waiting_ = waiting_button_ = -1;
        for (size_t i = 0; i < controls::kCount; ++i) keys[i] = controls::kControls[i].keys;
        Save(keys, buttons);
        break;
      case Kind::kPictures:
        problem_.clear();
        Set("madden25.button_pictures", controls::kPictureChoices[static_cast<size_t>(action.row)]);
        UpdatePadBrand();
        SaveAll();
        return;
      case Kind::kResetButtons:
        waiting_ = waiting_button_ = -1;
        Save(keys, controls::GetOwnButtons());
        break;
    }
    if (waiting_button_ >= 0) {
      if (ImGui::IsKeyPressed(ImGuiKey_Escape, false)) {
        waiting_button_ = -1;
        return;
      }
      const std::array<bool, controls::kCount> down = GetButtonsDown();
      for (size_t i = 0; i < controls::kCount; ++i) {
        if (down[i] && !held_buttons_[i]) {
          controls::SetButton(buttons, static_cast<size_t>(std::exchange(waiting_button_, -1)), i);
          Save(keys, buttons);
          return;
        }
        held_buttons_[i] = down[i];
      }
      return;
    }
    if (waiting_ < 0) return;
    const std::vector<std::string> down = GetKeysDown();
    const auto has = [](const std::vector<std::string>& list, const std::string& key) { return std::ranges::find(list, key) != list.end(); };
    std::erase_if(held_, [&](const std::string& key) { return !has(down, key); });
    if (picked_.empty()) {
      for (const std::string& key : down)
        if (!has(held_, key)) picked_ = key;
    } else if (!has(down, picked_)) {
      // Only once it is let go, so that it does nothing in the menu.
      const auto control = static_cast<size_t>(std::exchange(waiting_, -1));
      // Esc gives up, except where it is the usual key.
      if (picked_ == "Escape" && control != controls::kStart) return;
      controls::SetKey(keys, control, picked_);
      Save(keys, buttons);
    }
  }

  // The controls whose own button is down on the controller. Reading the controller itself could wait for the game,
  // and the game for the menu, so this asks for what the game read last.
  static std::array<bool, controls::kCount> GetButtonsDown() {
    std::array<bool, controls::kCount> down{};
    rex::hid::IInputSystem* input = REX_INPUT();
    if (!input) return down;
    const uint32_t held = input->GetHeldPadInputs(0);
    for (size_t i = 0; i < controls::kCount; ++i) {
      if (!controls::HasButton(i)) continue;
      const auto source = input->ParseInputSource(controls::kControls[i].pad);
      down[i] = source && (held >> source->code & 1) != 0;
    }
    return down;
  }

  // The keys and mouse buttons that can be used. The function keys belong to the port, and the left mouse button to
  // the menu.
  static std::vector<std::string> GetKeysDown() {
    std::vector<std::string> down;
    rex::hid::IInputSystem* input = REX_INPUT();
    if (!input) return down;
    using rex::VirtualKey;
    for (uint16_t code = 8; code < 0xFF; ++code) {
      const auto key = static_cast<VirtualKey>(code);
      if ((key >= VirtualKey::kF1 && key <= VirtualKey::kF24) || !input->IsKeyDown(key)) continue;
      std::string name = input->VirtualKeyToString(key);
      if (!name.empty() && input->ParseVirtualKey(name) == key) down.push_back(std::move(name));
    }
    static constexpr std::pair<ImGuiMouseButton, VirtualKey> kMouse[] = {{ImGuiMouseButton_Right, VirtualKey::kRButton},
                                                                         {ImGuiMouseButton_Middle, VirtualKey::kMButton},
                                                                         {3, VirtualKey::kXButton1},
                                                                         {4, VirtualKey::kXButton2}};
    for (const auto& [button, key] : kMouse)
      if (ImGui::IsMouseDown(button)) down.push_back(input->VirtualKeyToString(key));
    return down;
  }

  void Save(const controls::Keys& keys, const controls::Buttons& buttons) {
    problem_.clear();
    for (size_t i = 0; i < controls::kCount; ++i)
      if (Get(GetBindName(i)) != keys[i]) Set(GetBindName(i), keys[i]);
    if (const std::string text = controls::Format(buttons); text != Get("hid.pad_buttons")) Set("hid.pad_buttons", text);
    SaveAll();
  }

  void SaveAll() {
    if (auto saved = rex::app::SaveSettings(); !saved) problem_ = "The settings could not be saved: " + saved.error().message;
  }

  menu::State Read() {
    menu::State state;
    const bool exclusive = GetBool("ui.fullscreen_exclusive");
    state.display = !GetBool("ui.fullscreen") ? 2 : exclusive ? 1 : 0;
    // Other programs that start the game decide the resolution themselves.
    state.resolution = -1;
    if (HasLauncher()) {
      if (!file_read_) {
        file_read_ = true;
        file_ = launcher_file::Read(Own().launcher_file.Get());
      }
      state.resolution = IndexOf(kResolutions, launcher_file::Get(file_, "resolution"), 2);
    }
    const auto edges = g_settings->Find("gpu.xenos.swap_post_effect");
    state.edges = edges ? IndexOf(kEdges, edges_.empty() ? (*edges)->GetText() : edges_, 0) : 0;
    state.textures = IndexOf(kTextures, Get("gpu.anisotropic_override"), 1);
    state.frame_rate = GetFrameRate();
    if (state.resolution >= 0) {
      const std::string pick = launcher_file::Get(file_, "recommended");
      if (!pick.empty()) state.automatic = launcher_file::Get(file_, "automatic") == pick && pick == GetPick(state);
    }
    state.vsync = GetBool("gpu.host_vsync");
    state.show_fps = !Own().show_fps.Get() ? 0 : Own().show_details.Get() ? 2 : 1;
    state.vibration = GetBool("hid.vibration");
    state.deadzone = DeadzoneIndex();
    state.keyboard = GetBool("hid.mnk_mode");
    state.sound = !GetBool("apu.mute");
    state.background_sound = !GetBool("apu.mute_unfocused");
    state.achievement_sound = Own().achievement_sound.Get();
    state.discord = HasDiscordApp() ? GetBool("discord.status") : -1;
    return state;
  }

  // As the launcher saves it: "1440p 60"
  static std::string GetPick(const menu::State& state) {
    return std::string(kResolutions[state.resolution]) + " " + std::to_string(state.frame_rate);
  }

  // Changes the launcher's file. Reads it again first, because the launcher can have saved it since.
  void SaveForLauncher(std::string_view name, const std::string& value) {
    if (!HasLauncher()) return;
    const std::filesystem::path path = Own().launcher_file.Get();
    file_ = launcher_file::Set(launcher_file::Read(path), std::string(name), value);
    if (!launcher_file::Write(path, file_)) problem_ = "The choice could not be saved.";
  }

  // How often the game draws, how often it plays a step, and the vertical blanks per second that it waits for. As in
  // ToGameSettings of launcher\Core.cs. Up to 60 the game still plays its own 60 steps, which is what 0 stands for.
  // A picture that is late waits for the next blank, so there are as many as the engine allows: 960 at 120. With 240, a
  // picture that was 0.1 ms late came 4.2 ms late. With the game's own 60 it would come 16.7 ms late, and the game
  // kept almost one more processor core busy.
  void SetFrameRate(int rate) {
    Set("fps.rate", std::to_string(rate));
    Set("fps.steps", std::to_string(rate > 60 ? rate : 0));
    Set("gpu.vblank_rate", std::to_string(1000 / rate * rate));
    SaveForLauncher("frame_rate", std::to_string(rate));
  }

  void Set(std::string_view name, std::string_view text) {
    if (auto result = g_settings->SetText(name, text); !result) {
      problem_ = "That did not work: " + result.error().message;
      REXLOG_WARN("Menu: {} = {}: {}", name, text, result.error().message);
    }
  }

  void SetBool(std::string_view name, bool value) { Set(name, value ? "true" : "false"); }

  void Apply(const menu::State& before, menu::State now) {
    problem_.clear();
    if (now.automatic != before.automatic) {
      const std::string pick = launcher_file::Get(file_, "recommended");
      if (now.automatic == 1) {
        const size_t space = pick.find(' ');
        now.resolution = IndexOf(kResolutions, pick.substr(0, space), now.resolution);
        if (space != std::string::npos) now.frame_rate = std::clamp(std::atoi(pick.c_str() + space), menu::kSlowest, menu::kFastest);
      }
      SaveForLauncher("automatic", now.automatic == 1 ? pick : "off");
    }
    if (now.display != before.display || now.resolution != before.resolution) {
      if (now.resolution >= 0) SaveForLauncher("resolution", kResolutions[now.resolution]);
      SaveForLauncher("display", kDisplays[now.display]);
    }
    if (now.display != before.display) {
      SetBool("ui.fullscreen_exclusive", now.display == 1);
      SetBool("ui.fullscreen", now.display != 2);
      if (now.display == 2) {
        const bool small = now.resolution == 0;
        Set("ui.window_width", small ? "1280" : "1920");
        Set("ui.window_height", small ? "720" : "1080");
      }
    }
    if (now.edges != before.edges) {
      edges_ = kEdges[now.edges];
      Set("gpu.xenos.swap_post_effect", edges_);
    }
    if (now.textures != before.textures) Set("gpu.anisotropic_override", kTextures[now.textures]);
    if (now.frame_rate != before.frame_rate) SetFrameRate(now.frame_rate);
    if (now.vsync != before.vsync) {
      SetBool("gpu.host_vsync", now.vsync != 0);
      SaveForLauncher("vsync", now.vsync != 0 ? "on" : "off");
    }
    if (now.show_fps != before.show_fps) {
      SetBool("madden25.show_details", now.show_fps == 2);
      SetBool("madden25.show_fps", now.show_fps != 0);
      UpdateFpsCounter(ui_);
    }
    if (now.vibration != before.vibration) SetBool("hid.vibration", now.vibration != 0);
    if (now.deadzone != before.deadzone) {
      Set("hid.left_stick_deadzone", kDeadzones[now.deadzone]);
      Set("hid.right_stick_deadzone", kDeadzones[now.deadzone]);
    }
    if (now.keyboard != before.keyboard) SetBool("hid.mnk_mode", now.keyboard != 0);
    if (now.sound != before.sound) SetBool("apu.mute", now.sound == 0);
    if (now.background_sound != before.background_sound)
      SetBool("apu.mute_unfocused", now.background_sound == 0);
    if (now.achievement_sound != before.achievement_sound)
      SetBool("madden25.achievement_sound", now.achievement_sound != 0);
    if (now.discord != before.discord) SetBool("discord.status", now.discord == 1);
    SaveAll();
  }

  rex::ui::IUISystem& ui_;
  bool let_go_ = false;  // The key that opened the menu is up again
  bool close_ = false;
  menu::View view_;
  // What the game started with. Kept when the menu closes.
  static inline bool started_ = false;
  static inline menu::State at_start_;
  static inline bool file_read_ = false;
  static inline std::string file_;
  static inline std::string edges_;
  std::string problem_;
  int waiting_ = -1;                // The control that gets the next key
  std::vector<std::string> held_;   // Keys that were down before, such as the one that chose the control
  std::string picked_;
  int waiting_button_ = -1;         // The control that gets the next button of the controller
  std::array<bool, controls::kCount> held_buttons_{};
  rex::ScopeGuard listening_;       // Last, so that no event comes before the rest is ready
};

std::unique_ptr<rex::ui::IDialog> CreateMenu(rex::ui::IUISystem& ui) {
  return std::make_unique<Menu>(ui);
}

constexpr rex::ui::OverlayConfig kOverlays[] = {
    {"menu", {rex::VirtualKey::kF1}, &CreateMenu},
};

}  // namespace

rex::Result<void> RegisterMenuSettings(rex::SettingsRegistry& settings) {
  g_settings = &settings;
  // The player's own choice in settings.toml wins.
  for (const controls::Control& control : controls::kControls) {
    const std::string name = std::string("hid.keybind_") + control.bind;
    if (auto result = settings.SetText(rex::SettingLayer::kTitle, name, control.keys); !result) return result;
  }
  // On, because the controller keeps working and the game shows the buttons of what the player uses.
  if (auto result = settings.SetText(rex::SettingLayer::kTitle, "hid.mnk_mode", "true"); !result) return result;
  return settings.Register(Own());
}

rex::Result<void> AddMenu(rex::ui::IUISystem& ui) {
  g_font = LoadWindowsFont(ui.GetFonts(), "segoeui.ttf");
  g_bold = LoadWindowsFont(ui.GetFonts(), "segoeuib.ttf");
  ImFontConfig letters;
  letters.FontDataOwnedByAtlas = false;
  g_letters = ui.GetFonts().AddFontFromMemoryTTF(const_cast<unsigned char*>(kLetters), sizeof(kLetters), 20.0f, &letters);
  UpdateFpsCounter(ui);
  if (auto result = ui.AddOverlays(kOverlays); !result) return result;
  ui.AddDialog(std::make_unique<Hint>());
  return rex::Ok();
}

}  // namespace madden25
