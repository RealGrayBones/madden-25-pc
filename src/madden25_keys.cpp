#include "madden25_keys.h"

#include <algorithm>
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
#include <rex/logging/log_category.h>

#include "key_icons_core.h"

namespace madden25 {
namespace {

enum class Device { kNone, kKeyboard, kController };

// What the player used last
std::atomic<Device> g_device{Device::kNone};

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

// The game keeps its buttons as small pictures and in one sheet. This finds them by their content when
// the game first draws them, and puts pictures of the player's keys in their place in the game's memory.
// Everything here runs on the graphics thread.
class KeyIcons final : public rex::gpu::ITextureLoadListener {
 public:
  explicit KeyIcons(rex::SettingsRegistry& settings) : settings_(settings) {}

  void OnTextureLoad(const rex::gpu::TextureLoad& load, rex::IPhysicalMemory& memory) override {
    if (!load.tiled || load.layers != 1 || !IsButtonSize(load)) return;
    if (!ready_) ReadLabels();
    std::vector<Part> parts;
    for (const keys::Level& level : keys::GetLevels(load.width, load.height, load.format, load.pitch)) {
      if (level.smaller && (load.mip_max_level < 2 || !load.packed_mips)) break;
      Part part{level, level.smaller ? load.mip_address : load.address, level.smaller ? load.mip_size : load.size, {}, {}, {}, 0};
      part.shown = part.original = Read(memory, part);
      if (part.shown.empty()) break;
      parts.push_back(std::move(part));
    }
    if (parts.empty()) return;
    const auto known = placed_.find(load.address);
    if (known != placed_.end() && known->second.parts[0].shown == parts[0].shown) return;

    const uint64_t hash = keys::GetHash(parts[0].shown);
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
    const bool show = g_device.load(std::memory_order_relaxed) != Device::kController;
    if (!changed && show == show_) return;
    show_ = show;
    std::map<uint32_t, Placed> before;
    before.swap(placed_);
    for (auto& [address, placed] : before) {
      // Something else can be there by now.
      if (std::ranges::all_of(placed.parts, [&](const Part& part) { return Read(memory, part) == part.shown; }))
        Place(memory, address, std::move(placed));
    }
  }

 private:
  // One size of a picture in the game's memory
  struct Part {
    keys::Level level;
    uint32_t address, size;
    std::vector<uint8_t> original, shown;
    std::vector<uint8_t> drawn = {};  // With the keys, kept for the next change to the keyboard
    uint32_t drawn_version = 0;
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
    if (keyboard && (*keyboard)->GetText() == "true") {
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
      };
      const auto at = [&now](Button button) -> std::string& { return now[static_cast<size_t>(button)]; };
      for (const auto& [button, bind] : kBinds) at(button) = GetLabel(bind);
      at(Button::kLeft) = keys::GetStickLabel(at(Button::kLeftUp), at(Button::kLeftLeft), at(Button::kLeftDown),
                                              at(Button::kLeftRight));
      at(Button::kRight) = keys::GetStickLabel(at(Button::kRightUp), at(Button::kRightLeft),
                                               at(Button::kRightDown), at(Button::kRightRight));
    }
    if (now == labels_) return false;
    labels_ = std::move(now);
    ++version_;
    return true;
  }

  // Shows the keys, or the game's own buttons when there is no key to show.
  void Place(rex::IPhysicalMemory& memory, uint32_t address, Placed placed) {
    Made made{placed.picture, {}};
    for (Part& part : placed.parts) {
      if (show_ && part.drawn_version != version_) {
        part.drawn = keys::MakeLevel(*placed.picture, part.level, part.original, labels_);
        part.drawn_version = version_;
      }
      const std::vector<uint8_t>& wanted = show_ ? part.drawn : part.original;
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
  keys::Labels labels_;
  std::map<uint32_t, Placed> placed_;  // By address
  std::map<uint64_t, Made> made_;      // By the hash of our picture
  uint32_t found_ = 0;
  uint64_t frame_ = 0;
  uint32_t version_ = 1;  // Never 0, which marks a part that was not drawn yet
  bool ready_ = false;
  bool show_ = true;
};

std::unique_ptr<KeyIcons> g_icons;
rex::SettingsRegistry* g_settings = nullptr;

}  // namespace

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
    const auto get = [](const std::string& name) {
      const auto found = g_settings->Find(name);
      return found ? (*found)->GetText() : std::string();
    };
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
  if (now == before) return;
  g_device.store(now, std::memory_order_relaxed);
}

}  // namespace madden25
