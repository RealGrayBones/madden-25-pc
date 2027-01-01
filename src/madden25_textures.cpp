#include "madden25_textures.h"

#include <chrono>
#include <cctype>
#include <filesystem>
#include <fstream>
#include <map>
#include <memory>
#include <optional>
#include <set>
#include <string>
#include <tuple>
#include <vector>

#include <rex/guest.h>
#include <rex/logging/log_category.h>

#include "textures_core.h"

namespace madden25 {
namespace {

using std::chrono::steady_clock;
using textures::Level;
using textures::Name;

class TextureSettings final : public rex::SettingOwner {
 public:
  TextureSettings() : SettingOwner("textures") {}
  REX_SETTING(std::filesystem::path, folder, "", "Shows the .dds files of this folder in place of the game's textures",
              rex::kInitOnly);
  REX_SETTING(std::filesystem::path, save, "", "Saves each texture that the game shows in this folder. Slow",
              rex::kInitOnly);
};

TextureSettings& Settings() {
  static TextureSettings settings;
  return settings;
}

class Textures {
 public:
  Textures(std::filesystem::path folder, std::filesystem::path save) : save_(std::move(save)) {
    std::error_code error;
    if (!folder.empty()) Find(folder);
    if (!save_.empty()) {
      std::filesystem::create_directories(save_, error);
      list_.open(save_ / "list.csv", std::ios::binary);
      list_ << "seconds,name,address,sizes,endianness,saved\n";
    }
  }

  bool IsActive() const { return !files_.empty() || !save_.empty(); }

  void See(const rex::gpu::TextureLoad& load, rex::IPhysicalMemory& memory, rex::gpu::LargerTexture* larger) {
    larger_ = larger;
    larger_id_ = 0;
    Look(load, memory);
    // The memory can have another texture by now, which has no larger picture.
    if (larger) larger->id = larger_id_;
  }

 private:
  void Look(const rex::gpu::TextureLoad& load, rex::IPhysicalMemory& memory) {
    const textures::Format* format = textures::FindFormat(load.format);
    if (!format || !load.tiled || !load.layers || load.width < 32 || load.height < 32) return;
    const bool wanted = sizes_.contains({load.width, load.height, format});
    if (!wanted && save_.empty()) return;
    const steady_clock::time_point begin = steady_clock::now();
    if (start_ == steady_clock::time_point{}) start_ = begin;
    Handle(load, *format, memory);
    const steady_clock::time_point end = steady_clock::now();
    spent_ += std::chrono::duration<double, std::milli>(end - begin).count();
    ++seen_;
    if (end - told_ < std::chrono::seconds(10)) return;
    told_ = end;
    REXLOG_INFO("Textures: looked at {} in {:.1f} ms, {} replaced and {} saved so far", seen_, spent_, replaced_, known_.size());
    seen_ = 0;
    spent_ = 0;
  }

  struct File {
    std::filesystem::path path;
    // Of a version that cannot be used. The player can save a better one while the game runs.
    std::optional<std::filesystem::file_time_type> bad;
  };

  static bool IsBad(const File& file) {
    std::error_code error;
    return file.bad && *file.bad == std::filesystem::last_write_time(file.path, error);
  }

  static std::vector<uint8_t> ReadBytes(const std::filesystem::path& path) {
    std::ifstream in(path, std::ios::binary | std::ios::ate);
    if (!in) return {};
    std::vector<uint8_t> bytes(static_cast<size_t>(in.tellg()));
    in.seekg(0);
    in.read(reinterpret_cast<char*>(bytes.data()), static_cast<std::streamsize>(bytes.size()));
    bytes.resize(static_cast<size_t>(in.gcount()));
    return bytes;
  }

  // Another one when the player saves the file again. Never 0.
  static uint64_t GetId(const Name& name, const File& file) {
    std::error_code error;
    const auto time = std::filesystem::last_write_time(file.path, error).time_since_epoch().count();
    return textures::Mix(uint64_t{name.quick} << 32 | name.full, static_cast<uint64_t>(time)) | 1;
  }

  void Find(const std::filesystem::path& folder) {
    std::error_code error;
    std::vector<std::filesystem::path> found;
    for (std::filesystem::recursive_directory_iterator at(folder, error), end; !error && at != end; at.increment(error)) {
      std::string kind = at->path().extension().string();
      for (char& c : kind) c = static_cast<char>(std::tolower(static_cast<unsigned char>(c)));
      if (kind == ".dds") found.push_back(at->path());
    }
    // Of two files for one texture, the first one by name wins.
    std::ranges::sort(found);
    for (const std::filesystem::path& path : found) {
      // A name can have any letters behind the part that counts.
      const std::u8string text = path.stem().u8string();
      const auto name = textures::ParseName({text.begin(), text.end()});
      if (!name) continue;
      files_.try_emplace(*name, File{path, {}});
      quick_.insert(name->quick);
      sizes_.insert({name->width, name->height, name->format});
    }
    REXLOG_INFO("Textures: {} files for the game", files_.size());
  }

  void Handle(const rex::gpu::TextureLoad& load, const textures::Format& format, rex::IPhysicalMemory& memory) {
    const auto open = [&memory](uint32_t address, uint32_t size) {
      const auto span = memory.GetReadOnlyPhysicalSpan({address, size});
      return span ? std::span(reinterpret_cast<const uint8_t*>(span->data()), span->size()) : std::span<const uint8_t>();
    };
    const bool smaller = load.mip_address && load.mip_address != load.address && load.mip_size;
    std::vector<Level> levels = textures::GetLevels(load.width, load.height, format, load.pitch,
                                                    smaller ? load.mip_max_level : 0, load.packed_mips, load.layers);
    if (levels.empty()) return;
    const std::span<const uint8_t> base = open(load.address, load.size);
    // Each picture of a stack has a file of its own.
    for (uint32_t layer = 0; layer < load.layers; ++layer) {
      HandleLayer(load, format, levels, memory, base, open, smaller);
      for (Level& level : levels) level.offset += level.layer;
    }
  }

  template <typename Open>
  void HandleLayer(const rex::gpu::TextureLoad& load, const textures::Format& format, const std::vector<Level>& levels,
                   rex::IPhysicalMemory& memory, std::span<const uint8_t> base, const Open& open, bool smaller) {
    const auto quick = textures::GetQuickHash(levels[0], format, base);
    if (!quick || (save_.empty() && !quick_.contains(*quick))) return;
    const std::vector<uint8_t> first = textures::Read(levels[0], format, base);
    if (first.empty()) return;
    const Name name{*quick, textures::GetFullHash(first), load.width, load.height, &format};
    if (!save_.empty()) Save(load, name, levels, base, smaller ? open(load.mip_address, load.mip_size) : base.first(0));
    if (const auto file = files_.find(name); file != files_.end() && !IsBad(file->second))
      Replace(load, name, levels, file->second, memory, base, smaller ? open(load.mip_address, load.mip_size) : base.first(0));
  }

  void Replace(const rex::gpu::TextureLoad& load, const Name& name, const std::vector<Level>& levels, File& file,
               rex::IPhysicalMemory& memory, std::span<const uint8_t> base, std::span<const uint8_t> smaller) {
    const uint64_t id = GetId(name, file);
    if (larger_ && larger_->id == id) {
      // It is shown already.
      larger_id_ = id;
      return;
    }
    std::vector<uint8_t> bytes = ReadBytes(file.path);
    const textures::Loaded loaded = textures::ReadFile(bytes, name);
    if (!loaded.problem.empty() || loaded.levels.size() < levels.size()) {
      std::error_code error;
      file.bad = std::filesystem::last_write_time(file.path, error);
      REXLOG_WARN("Textures: {} is not used, {}", name.Text(),
                  loaded.problem.empty() ? "it has " + std::to_string(loaded.levels.size()) + " of the " +
                                               std::to_string(levels.size()) + " sizes (mipmaps)"
                                         : loaded.problem);
      return;
    }
    if (loaded.width != name.width) {
      if (!larger_) {
        if (told_larger_++ < 20) REXLOG_WARN("Textures: {} is not used, this texture cannot be larger", name.Text());
        return;
      }
      // The game's memory has no room for it, so the graphics driver keeps it.
      larger_->width = loaded.width;
      larger_->height = loaded.height;
      larger_->levels = static_cast<uint32_t>(loaded.levels.size());
      size_t size = 0;
      for (const std::span<const uint8_t> level : loaded.levels) size += level.size();
      // The levels are one behind the other in the file.
      const size_t start = static_cast<size_t>(loaded.levels[0].data() - bytes.data());
      larger_->pixels.assign(bytes.begin() + start, bytes.begin() + start + size);
      larger_->id = larger_id_ = id;
      if (replaced_++ < 200) REXLOG_INFO("Textures: replaced {} with {}x{}", name.Text(), loaded.width, loaded.height);
      return;
    }
    const textures::Format& format = *name.format;
    // Unless its name says that it is meant to be so.
    const bool own = file.path.filename().u8string().find(u8"own-shine") != std::u8string::npos;
    const bool solid = !own && textures::HasAlpha(format) && textures::IsSolid(format, loaded.levels[0]);
    for (size_t i = 0; i < levels.size(); ++i) {
      const Level& level = levels[i];
      std::vector<uint8_t> data(loaded.levels[i].begin(), loaded.levels[i].end());
      if (solid) {
        std::vector<uint8_t> own = textures::Read(level, format, level.smaller ? smaller : base);
        textures::Swap(own.data(), own.size(), load.endianness);
        textures::TakeAlpha(format, data, own);
      }
      textures::Swap(data.data(), data.size(), load.endianness);
      const uint32_t address = level.smaller ? load.mip_address : load.address;
      const uint32_t size = level.smaller ? load.mip_size : load.size;
      for (uint32_t row = 0; row < level.rows; ++row)
        for (uint32_t column = 0; column < level.columns;) {
          // Units that are next to each other are written at once.
          const uint32_t offset = textures::GetOffset(level, format, column, row);
          uint32_t count = 1;
          while (column + count < level.columns &&
                 textures::GetOffset(level, format, column + count, row) == offset + count * format.unit)
            ++count;
          const size_t length = size_t{count} * format.unit;
          if (offset + length > size) return;
          const uint8_t* from = data.data() + size_t{row * level.columns + column} * format.unit;
          if (!memory.CopyToPhysical(address + offset, std::as_bytes(std::span(from, length)))) return;
          column += count;
        }
    }
    if (replaced_++ < 200) REXLOG_INFO("Textures: replaced {}", name.Text());
  }

  // What the game draws itself changes all the time. Only textures that stay are saved.
  bool IsMoving(const rex::gpu::TextureLoad& load, uint32_t offset) {
    Place& place = places_[{load.address + offset, load.width, load.height}];
    const steady_clock::time_point now = steady_clock::now();
    place.changes = now - place.last < std::chrono::milliseconds(500) ? place.changes + 1 : 0;
    place.last = now;
    return place.changes > 5;
  }

  void Save(const rex::gpu::TextureLoad& load, const Name& name, const std::vector<Level>& levels,
            std::span<const uint8_t> base, std::span<const uint8_t> smaller) {
    if (IsMoving(load, levels[0].offset) || known_.contains(name)) return;
    if (saved_bytes_ > kMostBytes) {
      if (!full_) REXLOG_WARN("Textures: 4 GB are saved, which is the most");
      full_ = true;
      return;
    }
    known_.insert(name);
    std::vector<uint8_t> file = textures::MakeHeader(load.width, load.height, *name.format, static_cast<uint32_t>(levels.size()));
    bool whole = true;
    for (const Level& level : levels) {
      std::vector<uint8_t> data = textures::Read(level, *name.format, level.smaller ? smaller : base);
      whole = whole && !data.empty();
      if (!whole) break;
      textures::Swap(data.data(), data.size(), load.endianness);
      file.insert(file.end(), data.begin(), data.end());
    }
    if (whole) {
      // What is not a picture to paint on goes to a folder of its own: how deep a surface is, and masks.
      const std::span<uint8_t> pixels = std::span(file).subspan(textures::kHeader);
      if (name.format->id == 49 || name.format->id == 59) {
        Write(save_ / "surfaces", name, file);
      } else {
        if (!textures::IsSolid(*name.format, pixels)) {
          Write(save_ / "with-alpha", name, file);
          textures::MakeSolid(*name.format, pixels);
        }
        Write(save_, name, file);
      }
    }
    char line[160];
    std::snprintf(line, sizeof(line), "%.2f,%s,%08x,%zu,%u,%d\n", std::chrono::duration<double>(steady_clock::now() - start_).count(),
                  name.Text().c_str(), load.address + levels[0].offset, levels.size(), load.endianness, whole);
    list_ << line << std::flush;
  }

  void Write(const std::filesystem::path& folder, const Name& name, const std::vector<uint8_t>& file) {
    std::error_code error;
    std::filesystem::create_directories(folder, error);
    const std::filesystem::path path = folder / (name.Text() + ".dds");
    if (std::filesystem::exists(path, error)) return;
    std::ofstream(path, std::ios::binary).write(reinterpret_cast<const char*>(file.data()), static_cast<std::streamsize>(file.size()));
    saved_bytes_ += file.size();
  }

  struct Place {
    steady_clock::time_point last{};
    int changes = 0;
  };

  static constexpr uint64_t kMostBytes = 4ull << 30;

  std::filesystem::path save_;
  std::map<Name, File> files_;
  std::set<uint32_t> quick_;
  std::set<std::tuple<uint32_t, uint32_t, const textures::Format*>> sizes_;
  std::set<Name> known_;
  std::map<std::tuple<uint32_t, uint32_t, uint32_t>, Place> places_;
  std::ofstream list_;
  rex::gpu::LargerTexture* larger_ = nullptr;  // Of the texture that is looked at, or null
  uint64_t larger_id_ = 0;
  int told_larger_ = 0;
  uint64_t saved_bytes_ = 0, replaced_ = 0, seen_ = 0;
  double spent_ = 0;
  bool full_ = false;
  steady_clock::time_point start_{}, told_{};
};

std::unique_ptr<Textures> g_textures;

}  // namespace

rex::Result<void> RegisterTextureSettings(rex::SettingsRegistry& settings) { return settings.Register(Settings()); }

void StartTextures() {
  if (g_textures) return;
  const std::filesystem::path folder = Settings().folder.Get(), save = Settings().save.Get();
  if (folder.empty() && save.empty()) return;
  auto made = std::make_unique<Textures>(folder, save);
  if (made->IsActive()) g_textures = std::move(made);
}

void SeeTexture(const rex::gpu::TextureLoad& load, rex::IPhysicalMemory& memory, rex::gpu::LargerTexture* larger) {
  if (g_textures) g_textures->See(load, memory, larger);
}

}  // namespace madden25
