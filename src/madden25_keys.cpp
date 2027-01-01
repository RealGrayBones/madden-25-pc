#include "madden25_keys.h"

#include <algorithm>
#include <array>
#include <atomic>
#include <bit>
#include <chrono>
#include <map>
#include <memory>
#include <mutex>
#include <span>
#include <string>
#include <vector>

#include <rex/gpu/graphics_system.h>
#include <rex/guest.h>
#include <rex/hid/input_system.h>
#include <rex/logging/log_category.h>
#include <rex/ui/ui_system.h>

#include "controls_core.h"
#include "key_icons_core.h"
#include "logo_tag.h"
#include "madden25_textures.h"
#include "manual_pages.h"

namespace madden25 {
namespace {

enum class Device { kNone, kKeyboard, kController };

rex::SettingsRegistry* g_settings = nullptr;

// What the player used last
std::atomic<Device> g_device{Device::kNone};
std::atomic<controls::Brand> g_connected{controls::Brand::kXbox};  // What the engine says
std::atomic<controls::Brand> g_brand{controls::Brand::kXbox};
std::atomic<bool> g_has_pad{false};

controls::Brand GetBrand(rex::hid::PadType type) {
  using Type = rex::hid::PadType;
  switch (type) {
    case Type::kPS3:
    case Type::kPS4:
    case Type::kPS5:
      return controls::Brand::kPlayStation;
    case Type::kSwitchPro:
    case Type::kSwitchJoyCon:
      return controls::Brand::kNintendo;
    default:
      return controls::Brand::kXbox;
  }
}

constexpr const char* kKeyBinds[] = {
    "a",           "b",         "x",           "y",           "left_shoulder", "right_shoulder", "left_trigger",
    "right_trigger", "back",    "start",       "lstick_press", "rstick_press", "lstick_up",      "lstick_down",
    "lstick_left", "lstick_right", "rstick_up", "rstick_down", "rstick_left",  "rstick_right",   "dpad_up",
    "dpad_down",   "dpad_left", "dpad_right"};

bool IsMoved(int value) { return value > 10000 || value < -10000; }

// The game gets the keyboard and the controller as one pad. A key that is down explains what the pad does,
// and without one it is the controller.
Device GetDevice(Device before, bool key_down, bool mouse, const rex::hid::PadState& pad) {
  if (key_down) return Device::kKeyboard;
  const bool right_stick = IsMoved(pad.thumb_rx) || IsMoved(pad.thumb_ry);
  // The mouse can move the right stick.
  if (pad.buttons || pad.left_trigger > 60 || pad.right_trigger > 60 || IsMoved(pad.thumb_lx) ||
      IsMoved(pad.thumb_ly) || (right_stick && !mouse))
    return Device::kController;
  return before;
}

// Hides the mouse over the game while the player uses a controller. It comes back when it moves, in the menus and
// when another window is in front.
void UpdateMouse(Device device) {
  static bool hidden = false;
  rex::ui::IUISystem* ui = REX_UI();
  if (!ui || !g_settings) return;
  const bool hide = device == Device::kController && ui->IsFocused() && !ui->IsAnyOverlayVisible() && !ui->IsExclusiveInputActive();
  if (hide == hidden) return;
  hidden = hide;
  // On the UI thread, because this one must not wait for it. The title layer is not saved, and a value in
  // settings.toml wins.
  ui->PostTask([hide] {
    if (auto set = g_settings->SetText(rex::SettingLayer::kTitle, "ui.cursor_timeout", hide ? "0.5" : "0"); !set)
      REXLOG_DEBUG("Mouse: {}", set.error().message);
  });
}

// The game keeps its buttons as small pictures and in one sheet. This finds them by their content when
// the game first draws them, and puts pictures of the player's keys in their place in the game's memory.
// Everything here runs on the graphics thread.
class KeyIcons final : public rex::gpu::ITextureLoadListener {
 public:
  explicit KeyIcons(rex::SettingsRegistry& settings) : settings_(settings) {}

  void OnTextureLoad(const rex::gpu::TextureLoad& load, rex::IPhysicalMemory& memory,
                     rex::gpu::LargerTexture* larger) override {
    SeeTexture(load, memory, larger);
    if (IsLetterSheet(load) || AddLogoTag(load, memory)) return;
    if (!load.tiled || load.layers != 1 || !(IsButtonSize(load) || IsManualPage(load, memory))) return;
    if (!ready_) ReadLabels();
    std::vector<Part> parts;
    for (const keys::Level& level : keys::GetLevels(load.width, load.height, load.format, load.pitch)) {
      if (level.smaller && (load.mip_max_level < 2 || !load.packed_mips)) break;
      Part part{level, level.smaller ? load.mip_address : load.address, level.smaller ? load.mip_size : load.size, {}, {}, {}, {}};
      part.shown = part.original = Read(memory, part);
      if (part.shown.empty()) break;
      parts.push_back(std::move(part));
    }
    if (parts.empty()) return;
    const auto known = placed_.find(load.address);
    if (known != placed_.end() && known->second.parts[0].shown == parts[0].shown) return;

    const uint64_t hash = keys::GetHash(parts[0].shown);
    for (const keys::Picture& page : keys::kPages) {
      if (page.hash != hash || page.width != load.width) continue;
      if (!page_found_) REXLOG_INFO("Key icons: found a page of the manual");
      page_found_ = true;
      Place(memory, load.address, {&page, std::move(parts)});
      return;
    }
    for (const keys::Picture& picture : keys::kPictures) {
      if (picture.hash != hash || picture.width != load.width || picture.format != load.format) continue;
      if (const uint32_t bit = 1u << (&picture - keys::kPictures); !(found_ & bit)) {
        found_ |= bit;
        REXLOG_INFO("Key icons: found {} of the {} button pictures", std::popcount(found_), std::size(keys::kPictures));
      }
      Place(memory, load.address, {&picture, std::move(parts)});
      return;
    }
    // The game can also copy a picture that already has a key in it.
    if (const auto made = made_.find(hash); made != made_.end() && made->second.originals.size() == parts.size()) {
      for (size_t i = 0; i < parts.size(); ++i) parts[i].original = made->second.originals[i];
      Place(memory, load.address, {made->second.picture, std::move(parts)});
      return;
    }
    if (known != placed_.end()) placed_.erase(known);
  }

  void OnTextureFrame(rex::IPhysicalMemory& memory) override {
    // Four times a second at 60 FPS is quick enough for a change in the menu. Another device shows at once.
    const bool changed = ++frame_ % 15 == 0 && ReadLabels();
    // With the keyboard off there are no keys to show, also when it was used last.
    const size_t shown = !keyboard_ || g_device.load(std::memory_order_relaxed) == Device::kController ? 1 : 0;
    if (!changed && shown == shown_) return;
    shown_ = shown;
    std::map<uint32_t, Placed> before;
    before.swap(placed_);
    for (auto& [address, placed] : before) {
      // Something else can be there by now.
      if (std::ranges::all_of(placed.parts, [&](const Part& part) { return Read(memory, part) == part.shown; }))
        Place(memory, address, std::move(placed));
    }
  }

 private:
  // The game writes the letters of names into sheets like this, many times a second. Nothing here changes them.
  static bool IsLetterSheet(const rex::gpu::TextureLoad& load) {
    return !load.tiled && load.width == 256 && load.height == 256 && load.format == keys::kFormat8888 && load.pitch == 256;
  }

  // Adds the tag of the port to the logo of the title screen.
  bool AddLogoTag(const rex::gpu::TextureLoad& load, rex::IPhysicalMemory& memory) {
    if (!load.tiled || load.layers != 1 || load.width != logo::kPictureWidth || load.height != logo::kPictureHeight) return false;
    const auto picture = std::ranges::find_if(logo::kPictures, [&](const logo::Picture& p) {
      return p.format == load.format && p.endianness == load.endianness;
    });
    if (picture == std::end(logo::kPictures)) return false;
    const auto span = memory.GetReadOnlyPhysicalSpan({load.address, load.size});
    if (!span) return false;
    const auto* bytes = reinterpret_cast<const uint8_t*>(span->data());
    const keys::Level level = keys::GetLevels(load.width, load.height, load.format, load.pitch)[0];
    const auto probe = logo::GetOffsets(level, logo::kProbeLeft, logo::kProbeTop, logo::kProbeWidth, logo::kProbeHeight, span->size());
    if (probe.empty() || keys::GetHash(logo::Read(bytes, probe, level.unit)) != picture->probe) return false;
    const auto setting = settings_.Find("madden25.logo_tag");
    if (setting && (*setting)->GetText() == "false") return true;
    const auto offsets = logo::GetOffsets(level, logo::kLeft, logo::kTop, logo::kWidth, logo::kHeight, span->size());
    const std::vector<uint8_t> before = logo::Read(bytes, offsets, level.unit);
    // The game can load a picture again that has the tag already.
    if (offsets.empty() || std::ranges::find(tagged_, keys::GetHash(before)) != tagged_.end()) return true;
    std::vector<uint8_t> after = before;
    logo::AddTag(after, level);
    for (size_t i = 0; i < offsets.size(); ++i) {
      const uint8_t* unit = after.data() + i * level.unit;
      if (std::equal(unit, unit + level.unit, before.data() + i * level.unit)) continue;
      if (!memory.CopyToPhysical(load.address + offsets[i], std::as_bytes(std::span(unit, level.unit)))) return true;
    }
    tagged_.push_back(keys::GetHash(after));
    REXLOG_INFO("Added the tag to a picture with the logo");
    return true;
  }

  // One size of a picture in the game's memory
  struct Part {
    keys::Level level;
    uint32_t address, size;
    std::vector<uint8_t> original, shown;
    std::array<std::vector<uint8_t>, 2> drawn = {};  // For the keyboard and the controller, kept for the next change
    std::array<uint32_t, 2> drawn_version = {};
  };
  struct Placed {
    const keys::Picture* picture;
    std::vector<Part> parts;
  };
  struct Made {
    const keys::Picture* picture;
    std::vector<std::vector<uint8_t>> originals;
  };

  static bool IsButtonSize(const rex::gpu::TextureLoad& load) {
    for (const keys::Picture& picture : keys::kPictures)
      if (picture.width == load.width && picture.height == load.height && picture.format == load.format)
        // The byte order that the game uses for each of the formats.
        return load.endianness == (picture.format == keys::kFormat8888 ? 2u : 1u);
    return false;
  }

  // By a small part of it, because other pictures have this size too and reading a whole one takes time.
  static bool IsManualPage(const rex::gpu::TextureLoad& load, rex::IPhysicalMemory& memory) {
    const keys::Picture& page = keys::kPages[0];
    if (load.width != page.width || load.height != page.height || load.format != page.format || load.endianness != 1) return false;
    const auto span = memory.GetReadOnlyPhysicalSpan({load.address, load.size});
    if (!span) return false;
    const keys::Level level = keys::GetLevels(load.width, load.height, load.format, load.pitch)[0];
    const auto* bytes = reinterpret_cast<const uint8_t*>(span->data());
    std::vector<uint8_t> title;
    for (uint32_t y = 0; y < keys::kPageTitleRows; ++y) {
      for (uint32_t x = 0; x < keys::kPageTitleColumns; ++x) {
        const uint32_t offset = level.GetOffset((keys::kPageTitleTop + y) * level.columns() + keys::kPageTitleLeft + x);
        if (offset + level.unit > span->size()) return false;
        title.insert(title.end(), bytes + offset, bytes + offset + level.unit);
      }
    }
    return keys::GetHash(title) == keys::kPageTitle;
  }

  static std::vector<uint8_t> Read(rex::IPhysicalMemory& memory, const Part& part) {
    const auto span = memory.GetReadOnlyPhysicalSpan({part.address, part.size});
    if (!span) return {};
    return keys::Gather(part.level, reinterpret_cast<const uint8_t*>(span->data()), span->size());
  }

  std::string GetLabel(const std::string& bind) const {
    const auto found = settings_.Find("hid.keybind_" + bind);
    return found ? keys::GetKeyLabel((*found)->GetText()) : std::string();
  }

  // Returns true when a key or the keyboard option changed.
  bool ReadLabels() {
    ready_ = true;
    keys::Labels now;
    const auto keyboard = settings_.Find("hid.mnk_mode");
    keyboard_ = keyboard && (*keyboard)->GetText() == "true";
    if (keyboard_) {
      using keys::Button;
      static constexpr std::pair<Button, const char*> kBinds[] = {
          {Button::kA, "a"},
          {Button::kB, "b"},
          {Button::kX, "x"},
          {Button::kY, "y"},
          {Button::kLB, "left_shoulder"},
          {Button::kRB, "right_shoulder"},
          {Button::kLT, "left_trigger"},
          {Button::kRT, "right_trigger"},
          {Button::kBack, "back"},
          {Button::kStart, "start"},
          {Button::kRightPress, "rstick_press"},
          {Button::kLeftLeft, "lstick_left"},
          {Button::kLeftUp, "lstick_up"},
          {Button::kLeftRight, "lstick_right"},
          {Button::kLeftDown, "lstick_down"},
          {Button::kRightLeft, "rstick_left"},
          {Button::kRightUp, "rstick_up"},
          {Button::kRightRight, "rstick_right"},
          {Button::kRightDown, "rstick_down"},
          {Button::kPadUp, "dpad_up"},
          {Button::kPadDown, "dpad_down"},
          {Button::kPadLeft, "dpad_left"},
          {Button::kPadRight, "dpad_right"},
      };
      const auto at = [&now](Button button) -> std::string& { return now[static_cast<size_t>(button)]; };
      for (const auto& [button, bind] : kBinds) at(button) = GetLabel(bind);
      at(Button::kLeft) = keys::GetStickLabel(at(Button::kLeftUp), at(Button::kLeftLeft), at(Button::kLeftDown),
                                              at(Button::kLeftRight));
      at(Button::kRight) = keys::GetStickLabel(at(Button::kRightUp), at(Button::kRightLeft),
                                               at(Button::kRightDown), at(Button::kRightRight));
      at(Button::kPad) = keys::GetStickLabel(at(Button::kPadUp), at(Button::kPadLeft), at(Button::kPadDown), at(Button::kPadRight));
    }
    keys::Labels buttons;
    ReadButtons(buttons);
    bool changed = false;
    for (size_t i = 0; i < 2; ++i) {
      keys::Labels& labels = i == 0 ? now : buttons;
      if (labels == labels_[i]) continue;
      labels_[i] = std::move(labels);
      ++version_[i];
      changed = true;
    }
    return changed;
  }

  // The buttons of the player's controller. On an Xbox controller, those that are not swapped keep the game's pictures.
  void ReadButtons(keys::Labels& labels) const {
    const auto setting = settings_.Find("hid.pad_buttons");
    if (!setting) return;
    const controls::Buttons buttons = controls::Parse((*setting)->GetText());
    const controls::Brand brand = GetPadBrand();
    // In the order of controls::kControls. The game has no picture of a press of the left stick, and the sticks stay.
    using keys::Button;
    constexpr Button kNone = Button::kCount;
    static constexpr Button kOrder[controls::kCount] = {
        Button::kA,  Button::kB,  Button::kX,     Button::kY,    Button::kLB, Button::kRB,
        Button::kLT, Button::kRT, Button::kStart, Button::kBack, kNone,       Button::kRightPress,
        kNone, kNone, kNone, kNone, kNone, kNone, kNone, kNone,
        Button::kPadUp, Button::kPadDown, Button::kPadLeft, Button::kPadRight};
    for (size_t i = 0; i < std::size(kOrder); ++i)
      // The directions look the same on all of them, and so does the right stick except for the R3 of PlayStation.
      if (kOrder[i] != Button::kCount &&
          (buttons[i] != i || (brand != controls::Brand::kXbox && (i < 10 || (i == 11 && brand == controls::Brand::kPlayStation)))))
        labels[static_cast<size_t>(kOrder[i])] = controls::GetButtonLabel(buttons[i], brand);
  }

  // Shows the keys, or the game's own buttons when there is no key to show.
  void Place(rex::IPhysicalMemory& memory, uint32_t address, Placed placed) {
    Made made{placed.picture, {}};
    for (Part& part : placed.parts) {
      if (part.drawn_version[shown_] != version_[shown_]) {
        part.drawn[shown_] = keys::MakeLevel(*placed.picture, part.level, part.original, labels_[shown_]);
        part.drawn_version[shown_] = version_[shown_];
      }
      const std::vector<uint8_t>& wanted = part.drawn[shown_];
      if (!Write(memory, part, wanted)) return;
      part.shown = wanted;
      made.originals.push_back(part.original);
    }
    if (placed.parts[0].shown != placed.parts[0].original)
      made_[keys::GetHash(placed.parts[0].shown)] = std::move(made);
    placed_[address] = std::move(placed);
  }

  static bool Write(rex::IPhysicalMemory& memory, const Part& part, const std::vector<uint8_t>& wanted) {
    const uint32_t unit = part.level.unit;
    for (uint32_t i = 0; i < part.level.count(); ++i) {
      const uint8_t* from = wanted.data() + size_t{i} * unit;
      if (std::equal(from, from + unit, part.shown.data() + size_t{i} * unit)) continue;
      // Units that are next to each other are written at once.
      const uint32_t offset = part.level.GetOffset(i);
      uint32_t count = 1;
      while ((i + count) % part.level.columns() != 0 && part.level.GetOffset(i + count) == offset + count * unit) ++count;
      if (!memory.CopyToPhysical(part.address + offset, std::as_bytes(std::span(from, size_t{count} * unit)))) return false;
      i += count - 1;
    }
    return true;
  }

  rex::SettingsRegistry& settings_;
  std::array<keys::Labels, 2> labels_;  // For the keyboard and the controller
  std::map<uint32_t, Placed> placed_;  // By address
  std::map<uint64_t, Made> made_;      // By the hash of our picture
  uint32_t found_ = 0;
  bool page_found_ = false;
  uint64_t frame_ = 0;
  std::array<uint32_t, 2> version_ = {1, 1};  // Never 0, which marks a part that was not drawn yet
  bool ready_ = false;
  bool keyboard_ = true;
  size_t shown_ = 0;
  std::vector<uint64_t> tagged_;  // By the hash of the place of the tag
};

std::unique_ptr<KeyIcons> g_icons;

}  // namespace

void UpdatePadBrand() {
  if (!g_settings) return;
  const auto choice = g_settings->Find("madden25.button_pictures");
  g_brand.store(controls::ChooseBrand(choice ? (*choice)->GetText() : "", g_connected.load(std::memory_order_relaxed)), std::memory_order_relaxed);
}

bool HasPad() { return g_has_pad.load(std::memory_order_relaxed); }

controls::Brand GetPadBrand() { return g_brand.load(std::memory_order_relaxed); }

void StartKeyIcons(rex::SettingsRegistry& settings) {
  rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS();
  if (!graphics) return;
  g_settings = &settings;
  if (!g_icons) g_icons = std::make_unique<KeyIcons>(settings);
  graphics->SetTextureLoadListener(g_icons.get());
}

void StopKeyIcons() {
  // The object stays, because the graphics thread can still be in it.
  if (rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS()) graphics->SetTextureLoadListener(nullptr);
}

void NoteInput(rex::hid::IInputSystem& input, const rex::hid::PadState& pad) {
  static std::mutex mutex;
  static std::vector<rex::VirtualKey> keys;
  static bool keyboard = false, mouse = false;
  static uint32_t reads = 0;
  std::lock_guard lock(mutex);
  if (!g_settings) return;
  if (reads++ % 60 == 0) {
    const auto pad_info = input.GetPadInfo(0);
    g_has_pad.store(pad_info.has_value(), std::memory_order_relaxed);
    static uint32_t known = 0;
    const uint32_t id = pad_info ? pad_info->vendor << 16 | pad_info->product : 0;
    if (pad_info && id != known)
      REXLOG_INFO("Controller: {:04X}:{:04X}, kind {}", pad_info->vendor, pad_info->product, static_cast<int>(pad_info->type));
    known = id;
    const auto get = [](const std::string& name) {
      const auto found = g_settings->Find(name);
      return found ? (*found)->GetText() : std::string();
    };
    g_connected.store(pad_info ? GetBrand(pad_info->type) : controls::Brand::kXbox, std::memory_order_relaxed);
    UpdatePadBrand();
    keyboard = get("hid.mnk_mode") == "true";
    mouse = get("hid.mnk_mouse") == "true";
    keys.clear();
    for (const char* bind : kKeyBinds) {
      const std::string text = get(std::string("hid.keybind_") + bind);
      for (size_t at = 0; at < text.size();) {
        const size_t end = std::min(text.find(',', at), text.size());
        std::string name = text.substr(at, end - at);
        // Of two keys at once, the last one is enough.
        if (const size_t plus = name.rfind('+'); plus != std::string::npos) name.erase(0, plus + 1);
        std::erase(name, ' ');
        if (const rex::VirtualKey key = input.ParseVirtualKey(name); key != rex::VirtualKey::kNone) keys.push_back(key);
        at = end + 1;
      }
    }
  }
  const Device before = g_device.load(std::memory_order_relaxed);
  // Before the first press, a controller that is plugged in decides.
  Device now = before != Device::kNone  ? before
               : input.GetPadInfo(0)    ? Device::kController
                                        : Device::kKeyboard;
  const bool key_down =
      keyboard && std::ranges::any_of(keys, [&input](rex::VirtualKey key) { return input.IsKeyDown(key); });
  // The pad was read a moment before the keys, so a key that was just let go still counts.
  static std::chrono::steady_clock::time_point last_key;
  const auto time = std::chrono::steady_clock::now();
  if (key_down) last_key = time;
  if (key_down || time - last_key > std::chrono::milliseconds(250))
    now = GetDevice(now, key_down, keyboard && mouse, pad);
  UpdateMouse(now);
  if (now == before) return;
  g_device.store(now, std::memory_order_relaxed);
}

}  // namespace madden25
