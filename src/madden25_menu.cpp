#include "madden25_menu.h"

#include <array>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <memory>
#include <string>
#include <string_view>
#include <utility>

#include <imgui.h>
#include <rex/app/app.h>
#include <rex/gpu/graphics_system.h>
#include <rex/input_keys.h>
#include <rex/logging/log_category.h>
#include <rex/settings_registry.h>

#include "launcher_file.h"
#include "madden25_discord.h"
#include "menu_view.h"

namespace madden25 {
namespace {

class MenuSettings final : public rex::SettingOwner {
 public:
  MenuSettings() : SettingOwner("madden25") {}
  REX_SETTING(bool, show_fps, false, "Show the frame rate in the corner");
  REX_SETTING(bool, achievement_sound, true, "Play a sound when an achievement unlocks");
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

// A frame rate needs three settings: how often the game draws, how often it plays a step, and the vertical
// blanks per second that it waits for. 0 is the game's own choice.
struct FrameRate {
  const char* rate;
  const char* steps;
  const char* vblanks;
};
constexpr std::array<FrameRate, 4> kFrameRates = {{
    {"30", "0", "0"},
    {"0", "0", "0"},
    {"90", "90", "180"},
    {"120", "120", "240"},
}};

// As the launcher saves them. Its values for the game are in launcher\Core.cs and must match the ones above.
constexpr std::array kFrameRateNames = {"30", "60", "90", "120"};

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

// 60 for a rate that the menu does not have
int FrameRateIndex() {
  const double rate = std::strtod(Get("fps.rate").c_str(), nullptr);
  for (int i = 0; i < static_cast<int>(kFrameRates.size()); ++i)
    if (std::strtod(kFrameRates[i].rate, nullptr) == rate) return i;
  // The launcher can set any other number.
  return -1;
}

// Closes itself when the setting goes off.
class FpsCounter final : public rex::ui::DialogBase {
 public:
  static inline bool open = false;
  ~FpsCounter() override { open = false; }
  bool Draw(ImGuiIO& io) override {
    if (!Own().show_fps.Get()) return false;
    rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS();
    char text[32];
    const double fps = graphics ? graphics->GetFrameStats().fps : 0.0;
    std::snprintf(text, sizeof(text), "%.0f FPS", fps);
    const float size = std::max(16.0f, io.DisplaySize.y / 45);
    ImDrawList* list = ImGui::GetForegroundDrawList();
    list->AddText(g_bold, size, {size * 0.6f + 1, size * 0.4f + 2}, IM_COL32(0, 0, 0, 200), text);
    list->AddText(g_bold, size, {size * 0.6f, size * 0.4f}, IM_COL32(255, 196, 46, 255), text);
    return true;
  }
};

void UpdateFpsCounter(rex::ui::IUISystem& ui) {
  if (!Own().show_fps.Get() || FpsCounter::open) return;
  FpsCounter::open = true;
  ui.AddDialog(std::make_unique<FpsCounter>());
}

class Menu final : public rex::ui::DialogBase {
 public:
  explicit Menu(rex::ui::IUISystem& ui) : ui_(ui) { view_.SetFonts(g_font, g_bold); }

  bool WantsExclusiveInput() const override { return true; }

  void OnShow() override {
    view_.Reset();
    problem_.clear();
  }

  bool Draw(ImGuiIO& io) override {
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
  static bool HasLauncher() { return !Own().launcher_file.Get().empty(); }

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
    state.frame_rate = FrameRateIndex();
    state.vsync = GetBool("gpu.host_vsync");
    state.show_fps = Own().show_fps.Get();
    state.vibration = GetBool("hid.vibration");
    state.deadzone = DeadzoneIndex();
    state.keyboard = GetBool("hid.mnk_mode");
    state.sound = !GetBool("apu.mute");
    state.background_sound = !GetBool("apu.mute_unfocused");
    state.achievement_sound = Own().achievement_sound.Get();
    state.discord = HasDiscordApp() ? GetBool("discord.status") : -1;
    return state;
  }

  void Set(std::string_view name, std::string_view text) {
    if (auto result = g_settings->SetText(name, text); !result) {
      problem_ = "That did not work: " + result.error().message;
      REXLOG_WARN("Menu: {} = {}: {}", name, text, result.error().message);
    }
  }

  void SetBool(std::string_view name, bool value) { Set(name, value ? "true" : "false"); }

  void Apply(const menu::State& before, const menu::State& now) {
    problem_.clear();
    if (now.display != before.display || now.resolution != before.resolution) {
      if (HasLauncher()) {
        const std::filesystem::path path = Own().launcher_file.Get();
        // Read again: the launcher can have saved it since.
        file_ = launcher_file::Set(launcher_file::Read(path), "resolution", kResolutions[now.resolution]);
        file_ = launcher_file::Set(file_, "display", kDisplays[now.display]);
        if (!launcher_file::Write(path, file_)) problem_ = "The choice could not be saved.";
      }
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
    if (now.frame_rate != before.frame_rate) {
      const FrameRate& choice = kFrameRates[now.frame_rate];
      Set("fps.rate", choice.rate);
      Set("fps.steps", choice.steps);
      Set("gpu.vblank_rate", choice.vblanks);
      // The launcher shows it too, and passes it on at the next start.
      if (HasLauncher()) {
        const std::filesystem::path path = Own().launcher_file.Get();
        file_ = launcher_file::Set(launcher_file::Read(path), "frame_rate", kFrameRateNames[now.frame_rate]);
        if (!launcher_file::Write(path, file_)) problem_ = "The choice could not be saved.";
      }
    }
    if (now.vsync != before.vsync) {
      SetBool("gpu.host_vsync", now.vsync != 0);
      if (HasLauncher()) {
        const std::filesystem::path path = Own().launcher_file.Get();
        file_ = launcher_file::Set(launcher_file::Read(path), "vsync", now.vsync != 0 ? "on" : "off");
        if (!launcher_file::Write(path, file_)) problem_ = "The choice could not be saved.";
      }
    }
    if (now.show_fps != before.show_fps) {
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
    if (auto saved = rex::app::SaveSettings(); !saved) {
      problem_ = "The settings could not be saved: " + saved.error().message;
    }
  }

  rex::ui::IUISystem& ui_;
  menu::View view_;
  // What the game started with. Kept when the menu closes.
  static inline bool started_ = false;
  static inline menu::State at_start_;
  static inline bool file_read_ = false;
  static inline std::string file_;
  static inline std::string edges_;
  std::string problem_;
};

std::unique_ptr<rex::ui::IDialog> CreateMenu(rex::ui::IUISystem& ui) {
  return std::make_unique<Menu>(ui);
}

constexpr rex::ui::OverlayConfig kOverlays[] = {
    {"menu", {rex::VirtualKey::kF1}, &CreateMenu},
};

}  // namespace

// The keys of the official PC versions (Madden NFL 19 and later), as far as this game has the same
// controls. The player's own choice in settings.toml wins.
constexpr std::pair<const char*, const char*> kKeys[] = {
    {"a", "Space,Return"},             // Snap, and the main choice in a menu
    {"b", "E,Backspace"},              // The first receiver keys: E, Q, R and F
    {"x", "Q"},
    {"y", "R"},
    {"right_shoulder", "F"},
    {"left_shoulder", "C"},
    {"right_trigger", "Shift"},        // Sprint
    {"left_trigger", "Control"},       // Strafe
    {"start", "Escape"},
    {"back", "T,Tab"},                 // Time-out
    {"lstick_press", "Z"},
    {"rstick_press", "X"},             // Throw the ball away
    {"lstick_up", "Up"},               // Move
    {"lstick_down", "Down"},
    {"lstick_left", "Left"},
    {"lstick_right", "Right"},
    {"rstick_up", "W"},                // Moves such as truck and juke
    {"rstick_down", "S"},
    {"rstick_left", "A"},
    {"rstick_right", "D"},
    {"dpad_up", "I"},
    {"dpad_down", "K"},
    {"dpad_left", "J"},
    {"dpad_right", "L"},
};

rex::Result<void> RegisterMenuSettings(rex::SettingsRegistry& settings) {
  g_settings = &settings;
  for (const auto& [button, keys] : kKeys) {
    const std::string name = std::string("hid.keybind_") + button;
    if (auto result = settings.SetText(rex::SettingLayer::kTitle, name, keys); !result) return result;
  }
  // On, because the controller keeps working and the game shows the buttons of what the player uses.
  if (auto result = settings.SetText(rex::SettingLayer::kTitle, "hid.mnk_mode", "true"); !result) return result;
  return settings.Register(Own());
}

rex::Result<void> AddMenu(rex::ui::IUISystem& ui) {
  g_font = LoadWindowsFont(ui.GetFonts(), "segoeui.ttf");
  g_bold = LoadWindowsFont(ui.GetFonts(), "segoeuib.ttf");
  UpdateFpsCounter(ui);
  return ui.AddOverlays(kOverlays);
}

}  // namespace madden25
