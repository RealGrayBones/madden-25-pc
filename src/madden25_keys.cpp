#include "madden25_keys.h"

#include <array>
#include <bit>
#include <map>
#include <memory>
#include <span>
#include <string>
#include <vector>

#include <rex/gpu/graphics_system.h>
#include <rex/guest.h>
#include <rex/logging/log_category.h>

#include "key_icons_core.h"

namespace madden25 {
namespace {

// The game keeps each button as a small picture. This finds them by their content when the game
// first draws them, and puts pictures of the player's keys in their place in the game's memory.
// Everything here runs on the graphics thread.
class KeyIcons final : public rex::gpu::ITextureLoadListener {
 public:
  explicit KeyIcons(rex::SettingsRegistry& settings) : settings_(settings) {}

  void OnTextureLoad(const rex::gpu::TextureLoad& load, rex::IPhysicalMemory& memory) override {
    if (!load.tiled || !IsButtonSize(load)) return;
    if (!ready_) ReadLabels();
    const keys::Layout layout = keys::GetLayout(load.width, load.height, load.format, load.pitch);
    std::vector<uint8_t> bytes = Read(memory, load.address, load.size, layout);
    if (bytes.empty()) return;
    const uint64_t hash = keys::GetHash(bytes);
    const auto known = placed_.find(load.address);
    if (known != placed_.end() && known->second.shown == bytes) return;

    const keys::Icon* icon = nullptr;
    for (const keys::Icon& candidate : keys::kIcons)
      if (candidate.hash == hash && candidate.width == load.width && candidate.format == load.format) icon = &candidate;
    // The game can also copy a picture that already has a key in it.
    if (!icon) {
      const auto made = made_.find(hash);
      if (made == made_.end()) {
        if (known != placed_.end()) placed_.erase(known);
        return;
      }
      icon = made->second.icon;
      Place(memory, {icon, layout, load.address, load.size, made->second.original, std::move(bytes)});
      return;
    }
    if (found_ |= 1u << (icon - keys::kIcons); found_ != logged_) {
      logged_ = found_;
      REXLOG_INFO("Key icons: found {} of the {} button pictures", std::popcount(found_), std::size(keys::kIcons));
    }
    Place(memory, {icon, layout, load.address, load.size, bytes, bytes});
  }

  void OnTextureFrame(rex::IPhysicalMemory& memory) override {
    // Four times a second at 60 FPS is quick enough for a change in the menu.
    if (++frame_ % 15 != 0 || !ReadLabels()) return;
    std::map<uint32_t, Placed> before;
    before.swap(placed_);
    for (auto& [address, picture] : before) {
      // Something else can be there by now.
      if (Read(memory, address, picture.size, picture.layout) != picture.shown) continue;
      Place(memory, std::move(picture));
    }
  }

 private:
  struct Placed {
    const keys::Icon* icon;
    keys::Layout layout;
    uint32_t address, size;
    std::vector<uint8_t> original, shown;
  };
  struct Made {
    const keys::Icon* icon;
    std::vector<uint8_t> original;
  };

  static bool IsButtonSize(const rex::gpu::TextureLoad& load) {
    for (const keys::Icon& icon : keys::kIcons)
      if (icon.width == load.width && icon.height == load.height && icon.format == load.format)
        // The byte order that the game uses for each of the two formats.
        return load.endianness == (icon.format == keys::kFormat8888 ? 2u : 1u);
    return false;
  }

  static std::vector<uint8_t> Read(rex::IPhysicalMemory& memory, uint32_t address, uint32_t size,
                                   const keys::Layout& layout) {
    const auto span = memory.GetReadOnlyPhysicalSpan({address, size});
    if (!span) return {};
    return keys::Gather(layout, reinterpret_cast<const uint8_t*>(span->data()), span->size());
  }

  std::string GetSetting(const std::string& name) const {
    const auto found = settings_.Find(name);
    return found ? (*found)->GetText() : std::string();
  }

  // Returns true when a key or the keyboard option changed.
  bool ReadLabels() {
    ready_ = true;
    std::array<std::string, std::size(keys::kIcons)> now;
    if (GetSetting("hid.mnk_mode") == "true") {
      const auto key = [this](const char* bind) {
        return keys::GetKeyLabel(GetSetting(std::string("hid.keybind_") + bind));
      };
      // A stick can use names that a single key has no room for.
      const auto stick = [this](const std::string& side) {
        std::array<std::string, 4> labels;
        constexpr const char* kWays[] = {"up", "left", "down", "right"};
        for (size_t i = 0; i < 4; ++i)
          labels[i] = keys::GetKeyLabel(GetSetting("hid.keybind_" + side + "stick_" + kWays[i]));
        return keys::GetStickLabel(labels[0], labels[1], labels[2], labels[3]);
      };
      for (size_t i = 0; i < now.size(); ++i) {
        switch (keys::kIcons[i].button) {
          case keys::Button::kA: now[i] = key("a"); break;
          case keys::Button::kB: now[i] = key("b"); break;
          case keys::Button::kX: now[i] = key("x"); break;
          case keys::Button::kY: now[i] = key("y"); break;
          case keys::Button::kLB: now[i] = key("left_shoulder"); break;
          case keys::Button::kRB: now[i] = key("right_shoulder"); break;
          case keys::Button::kLT: now[i] = key("left_trigger"); break;
          case keys::Button::kRT: now[i] = key("right_trigger"); break;
          case keys::Button::kBack: now[i] = key("back"); break;
          case keys::Button::kStart: now[i] = key("start"); break;
          case keys::Button::kLeft: now[i] = stick("l"); break;
          case keys::Button::kRight: now[i] = stick("r"); break;
          case keys::Button::kRightPress: now[i] = key("rstick_press"); break;
        }
      }
    }
    if (now == labels_) return false;
    labels_ = std::move(now);
    return true;
  }

  // Shows the key, or the game's own picture when there is no key to show.
  void Place(rex::IPhysicalMemory& memory, Placed picture) {
    const std::string& label = labels_[static_cast<size_t>(picture.icon - keys::kIcons)];
    std::vector<uint8_t> wanted =
        label.empty() ? picture.original : keys::MakePicture(*picture.icon, picture.original, label);
    if (!label.empty()) made_[keys::GetHash(wanted)] = {picture.icon, picture.original};
    if (wanted != picture.shown) {
      const uint32_t unit = picture.layout.unit;
      for (uint32_t i = 0; i < wanted.size() / unit; ++i) {
        const uint8_t* from = wanted.data() + size_t{i} * unit;
        if (std::equal(from, from + unit, picture.shown.data() + size_t{i} * unit)) continue;
        // Runs of units that are next to each other are written at once.
        const uint32_t offset = keys::GetOffset(picture.layout, i);
        uint32_t count = 1;
        while ((i + count) % picture.layout.columns != 0 &&
               keys::GetOffset(picture.layout, i + count) == offset + count * unit)
          ++count;
        if (!memory.CopyToPhysical(picture.address + offset,
                                   std::as_bytes(std::span(from, size_t{count} * unit))))
          return;
        i += count - 1;
      }
      picture.shown = std::move(wanted);
    }
    placed_[picture.address] = std::move(picture);
  }

  rex::SettingsRegistry& settings_;
  std::array<std::string, std::size(keys::kIcons)> labels_;
  std::map<uint32_t, Placed> placed_;  // By address
  std::map<uint64_t, Made> made_;      // By the hash of our picture
  uint32_t found_ = 0, logged_ = 0;
  uint64_t frame_ = 0;
  bool ready_ = false;
};

std::unique_ptr<KeyIcons> g_icons;

}  // namespace

void StartKeyIcons(rex::SettingsRegistry& settings) {
  rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS();
  if (!graphics) return;
  if (!g_icons) g_icons = std::make_unique<KeyIcons>(settings);
  graphics->SetTextureLoadListener(g_icons.get());
}

void StopKeyIcons() {
  // The object stays, because the graphics thread can still be in it.
  if (rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS()) graphics->SetTextureLoadListener(nullptr);
}

}  // namespace madden25
