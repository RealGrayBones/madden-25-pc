// The game's textures as .dds files: where their sizes are in memory, their names, and the file format. No
// engine or Windows code, so that it can be tested alone.
#pragma once

#include <algorithm>
#include <array>
#include <bit>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <optional>
#include <span>
#include <string>
#include <vector>

#include "key_icons_core.h"

namespace madden25::textures {

struct Format {
  uint32_t id;  // The console's number
  const char* name;
  uint32_t unit, block;  // Bytes in a unit, and pixels in a row of it
  std::array<char, 4> code;  // In a .dds file, 0 for plain colors
};

constexpr Format kFormats[] = {
    {6, "argb", 4, 1, {}},
    {18, "dxt1", 8, 4, {'D', 'X', 'T', '1'}},
    {19, "dxt3", 16, 4, {'D', 'X', 'T', '3'}},
    {20, "dxt5", 16, 4, {'D', 'X', 'T', '5'}},
    {49, "bc5", 16, 4, {'B', 'C', '5', 'U'}},
    {59, "bc4", 8, 4, {'B', 'C', '4', 'U'}},
};

inline const Format* FindFormat(uint32_t id) {
  // The same picture for the console, sampled with more bits.
  if (id >= 51 && id <= 53) id -= 33;
  if (id == 50) id = 6;
  for (const Format& format : kFormats)
    if (format.id == id) return &format;
  return nullptr;
}

// One size of a texture in the game's memory
struct Level {
  uint32_t width, height;    // In pixels
  uint32_t columns, rows;    // In units
  uint32_t pitch;            // In units
  uint32_t x = 0, y = 0;     // The smallest sizes share their memory
  uint32_t offset = 0;       // From the start of the memory
  uint32_t layer = 0;        // Bytes from one picture of a stack to the next
  bool smaller = false;      // In the memory of the smaller sizes

  uint32_t size(const Format& format) const { return columns * rows * format.unit; }
};

inline uint32_t CeilLog2(uint32_t value) { return value <= 1 ? 0 : 32 - static_cast<uint32_t>(std::countl_zero(value - 1)); }

// Only for tiled 2D textures whose short side is above 16, so that the largest size has memory of its own. The digits
// and letters of the jerseys are stacks of pictures, and the levels are those of the first one. Each smaller size of a
// stack has room for a multiple of 4 pictures.
inline std::vector<Level> GetLevels(uint32_t width, uint32_t height, const Format& format, uint32_t pitch,
                                    uint32_t max_level, bool packed, uint32_t layers = 1) {
  const auto units = [&](uint32_t texels) { return (texels + format.block - 1) / format.block; };
  const auto tiles = [](uint32_t count) { return (count + 31) & ~31u; };
  const auto bytes = [&](uint32_t across, uint32_t down) { return (across * tiles(down) * format.unit + 4095) & ~4095u; };
  const uint32_t log2_width = CeilLog2(width), log2_height = CeilLog2(height), log2_size = std::min(log2_width, log2_height);
  if (log2_size <= 4) return {};
  const uint32_t first_packed = packed ? log2_size - 4 : UINT32_MAX;
  std::vector<Level> levels = {{width, height, units(width), units(height), tiles(units(pitch))}};
  levels[0].layer = bytes(levels[0].pitch, levels[0].rows);
  const uint32_t room = layers > 1 ? (layers + 3) & ~3u : 1;
  max_level = std::min(max_level, std::max(log2_width, log2_height));
  uint32_t offset = 0;
  for (uint32_t i = 1; i <= max_level; ++i) {
    if (!(std::max(width, height) >> i)) break;
    const uint32_t stored = std::min(i, first_packed);
    Level level{std::max(width >> i, 1u), std::max(height >> i, 1u), 0, 0, 0};
    level.columns = units(level.width);
    level.rows = units(level.height);
    level.pitch = tiles(units(std::max((1u << log2_width) >> stored, 1u)));
    level.layer = bytes(level.pitch, units(std::max((1u << log2_height) >> stored, 1u)));
    level.smaller = true;
    level.offset = offset;
    if (i >= first_packed) {
      const uint32_t step = i - first_packed;
      const bool wide = log2_width > log2_height;
      const uint32_t at = step < 3 ? 16u >> step : (1u << ((wide ? log2_width : log2_height) - first_packed)) >> (step - 2);
      // The first three go beside each other along the short side, and the rest along the long one.
      ((step < 3) == wide ? level.y : level.x) = at / format.block;
      // The very smallest ones lie in a third dimension. Nobody can see them.
      if (step >= 3 && at < 4) break;
    } else {
      offset += level.layer * room;
    }
    levels.push_back(level);
  }
  return levels;
}

inline uint32_t GetOffset(const Level& level, const Format& format, uint32_t column, uint32_t row) {
  return level.offset + keys::GetTiledOffset(column + level.x, row + level.y, level.pitch,
                                             static_cast<uint32_t>(std::countr_zero(format.unit)));
}

// The bytes in the order of a file. The console's words are big endian: 1 swaps 16 bits, 2 swaps 32 and 3 halves.
inline void Swap(uint8_t* bytes, size_t size, uint32_t endianness) {
  constexpr uint32_t kFlip[] = {0, 1, 3, 2};
  const uint32_t flip = kFlip[endianness & 3];
  if (!flip) return;
  for (size_t i = 0; i + 4 <= size; i += 4) {
    const uint8_t word[4] = {bytes[i], bytes[i + 1], bytes[i + 2], bytes[i + 3]};
    for (uint32_t k = 0; k < 4; ++k) bytes[i + k] = word[k ^ flip];
  }
}

// Empty when the level does not fit in the memory.
inline std::vector<uint8_t> Read(const Level& level, const Format& format, std::span<const uint8_t> memory) {
  std::vector<uint8_t> out(level.size(format));
  uint8_t* to = out.data();
  for (uint32_t row = 0; row < level.rows; ++row)
    for (uint32_t column = 0; column < level.columns; ++column, to += format.unit) {
      const size_t offset = GetOffset(level, format, column, row);
      if (offset + format.unit > memory.size()) return {};
      std::memcpy(to, memory.data() + offset, format.unit);
    }
  return out;
}

inline uint64_t Mix(uint64_t hash, uint64_t word) { return std::rotl((hash ^ word) * 0x9e3779b97f4a7c15, 29); }

inline uint32_t Fold(uint64_t hash) { return static_cast<uint32_t>(hash ^ hash >> 32); }

// Of 64 units of the texture, to rule out nearly all others quickly.
inline std::optional<uint32_t> GetQuickHash(const Level& level, const Format& format, std::span<const uint8_t> memory) {
  uint64_t hash = 0x6d61646465;
  for (uint32_t i = 0; i < 64; ++i) {
    const uint32_t row = (i / 8 * 2 + 1) * level.rows / 16, column = (i % 8 * 2 + 1) * level.columns / 16;
    const size_t offset = GetOffset(level, format, column, row);
    if (offset + format.unit > memory.size()) return std::nullopt;
    for (uint32_t k = 0; k < format.unit; k += 4) {
      uint32_t word;
      std::memcpy(&word, memory.data() + offset + k, 4);
      hash = Mix(hash, word);
    }
  }
  return Fold(hash);
}

inline uint32_t GetFullHash(std::span<const uint8_t> bytes) {
  uint64_t hash = 0x6e666c3235;
  for (size_t i = 0; i + 4 <= bytes.size();) {
    uint64_t word = 0;
    const size_t count = std::min<size_t>(8, bytes.size() - i);
    std::memcpy(&word, bytes.data() + i, count);
    hash = Mix(hash, word);
    i += count;
  }
  return Fold(hash);
}

// Tells a texture from all others: by its content in the game's memory, its size and its format.
struct Name {
  uint32_t quick = 0, full = 0, width = 0, height = 0;
  const Format* format = nullptr;
  auto operator<=>(const Name&) const = default;

  std::string Text() const {
    char text[64];
    std::snprintf(text, sizeof(text), "%08x%08x-%ux%u-%s", quick, full, width, height, format->name);
    return text;
  }
};

// Takes names with something behind them too, such as "<name> helmet".
inline std::optional<Name> ParseName(const std::string& text) {
  Name name;
  char format[8] = {};
  if (std::sscanf(text.c_str(), "%8x%8x-%ux%u-%4[a-z0-9]", &name.quick, &name.full, &name.width, &name.height, format) != 5)
    return std::nullopt;
  for (const Format& known : kFormats)
    if (std::string(known.name) == format) name.format = &known;
  return name.format ? std::optional(name) : std::nullopt;
}

// Beside the colors, most formats have a value from 0 to 255 for each pixel. On a uniform it is not how clear the
// cloth is, so editors show it wrong. A picture without it is solid, and the game then keeps its own values.
inline bool HasAlpha(const Format& format) { return format.id == 6 || format.id == 19 || format.id == 20; }

// In the order of a file.
inline bool IsSolid(const Format& format, std::span<const uint8_t> bytes) {
  if (!HasAlpha(format)) return true;
  for (size_t at = 0; at + format.unit <= bytes.size(); at += format.unit) {
    const uint8_t* unit = bytes.data() + at;
    if (format.id == 6) {
      if (unit[3] != 255) return false;
    } else if (format.id == 19) {
      for (int i = 0; i < 8; ++i)
        if (unit[i] != 255) return false;
    } else {
      // Two values and a choice of 3 bits for each pixel. Without a step of 0, the choices 6 and 7 are 0 and 255.
      uint64_t choices = 0;
      std::memcpy(&choices, unit, 8);
      choices >>= 16;
      for (int i = 0; i < 16; ++i, choices >>= 3) {
        const uint32_t choice = choices & 7;
        const bool full = choice == 0   ? unit[0] == 255
                          : choice == 1 ? unit[1] == 255
                          : choice == 7 && unit[0] <= unit[1] ? true
                          : choice == 6 && unit[0] <= unit[1] ? false
                                                              : unit[0] == 255 && unit[1] == 255;
        if (!full) return false;
      }
    }
  }
  return true;
}

inline void MakeSolid(const Format& format, std::span<uint8_t> bytes) {
  if (!HasAlpha(format)) return;
  for (size_t at = 0; at + format.unit <= bytes.size(); at += format.unit) {
    uint8_t* unit = bytes.data() + at;
    if (format.id == 6) unit[3] = 255;
    if (format.id == 19) std::memset(unit, 255, 8);
    if (format.id == 20) {
      std::memset(unit, 0, 8);
      unit[0] = unit[1] = 255;
    }
  }
}

// Takes the values of another picture of the same size.
inline void TakeAlpha(const Format& format, std::span<uint8_t> bytes, std::span<const uint8_t> from) {
  if (!HasAlpha(format) || bytes.size() != from.size()) return;
  for (size_t at = 0; at + format.unit <= bytes.size(); at += format.unit)
    std::memcpy(bytes.data() + at + (format.id == 6 ? 3 : 0), from.data() + at + (format.id == 6 ? 3 : 0), format.id == 6 ? 1 : 8);
}

namespace detail {
inline void Put(std::vector<uint8_t>& out, uint32_t value) {
  for (int i = 0; i < 4; ++i) out.push_back(static_cast<uint8_t>(value >> 8 * i));
}
inline uint32_t Get(std::span<const uint8_t> in, size_t at) {
  return in[at] | in[at + 1] << 8 | in[at + 2] << 16 | static_cast<uint32_t>(in[at + 3]) << 24;
}
}  // namespace detail

constexpr size_t kHeader = 128;

// The start of a .dds file. The levels follow, from the largest to the smallest.
inline std::vector<uint8_t> MakeHeader(uint32_t width, uint32_t height, const Format& format, uint32_t levels) {
  std::vector<uint8_t> out = {'D', 'D', 'S', ' '};
  const bool plain = format.code[0] == 0;
  const uint32_t columns = (width + format.block - 1) / format.block, rows = (height + format.block - 1) / format.block;
  for (uint32_t value : {124u, 0x1007u | (plain ? 0x8u : 0x80000u) | (levels > 1 ? 0x20000u : 0u), height, width,
                         columns * format.unit * (plain ? 1 : rows), 0u, levels})
    detail::Put(out, value);
  for (int i = 0; i < 11; ++i) detail::Put(out, 0);
  detail::Put(out, 32);
  detail::Put(out, plain ? 0x41 : 0x4);
  if (plain) detail::Put(out, 0); else for (char c : format.code) out.push_back(static_cast<uint8_t>(c));
  for (uint32_t value : {32u, 0xFF0000u, 0xFF00u, 0xFFu, 0xFF000000u}) detail::Put(out, plain ? value : 0);
  detail::Put(out, 0x1000 | (levels > 1 ? 0x400008 : 0));
  for (int i = 0; i < 4; ++i) detail::Put(out, 0);
  return out;
}

// The levels of a .dds file, or a reason why it cannot be used for this texture.
struct Loaded {
  std::vector<std::span<const uint8_t>> levels;
  std::string problem;
  uint32_t width = 0, height = 0;  // Of the file, which can have more pixels than the texture
};

constexpr uint32_t kMostTimes = 8, kMostPixels = 16384;  // The second is the limit of Direct3D

// A picture can be as large as the texture, or a whole number of times wider and higher.
inline bool IsSizeFor(const Name& name, uint32_t width, uint32_t height) {
  const uint32_t times = width / name.width;
  return times >= 1 && times <= kMostTimes && width == name.width * times && height == name.height * times &&
         (times == 1 || (width <= kMostPixels && height <= kMostPixels));
}

inline Loaded ReadFile(std::span<const uint8_t> file, const Name& name) {
  const auto fail = [](std::string why) { return Loaded{{}, std::move(why), 0, 0}; };
  if (file.size() < kHeader || std::memcmp(file.data(), "DDS ", 4) != 0) return fail("it is not a .dds file");
  const uint32_t whole_width = detail::Get(file, 16), whole_height = detail::Get(file, 12);
  if (!IsSizeFor(name, whole_width, whole_height))
    return fail("its size is " + std::to_string(whole_width) + " x " + std::to_string(whole_height));
  const Format& format = *name.format;
  size_t at = kHeader;
  const uint32_t code = detail::Get(file, 84);
  uint32_t wanted = 0;
  std::memcpy(&wanted, format.code.data(), 4);
  if (code == 0x30315844 && file.size() >= kHeader + 20) {  // "DX10", which newer programs write
    const uint32_t kind = detail::Get(file, 128);
    const uint32_t first = format.id == 18 ? 70 : format.id == 19 ? 73 : format.id == 20 ? 76 : format.id == 59 ? 79 : format.id == 49 ? 82 : 87;
    if (kind < first || kind > first + (format.id == 6 ? 0 : 2)) return fail("its format is not " + std::string(format.name));
    at += 20;
  } else if (format.id == 6) {
    if (!(detail::Get(file, 80) & 0x40) || detail::Get(file, 88) != 32 || detail::Get(file, 92) != 0xFF0000)
      return fail("its format is not argb");
  } else if (code != wanted && !(format.id == 49 && code == 0x32495441) && !(format.id == 59 && code == 0x31495441)) {
    return fail("its format is not " + std::string(format.name));
  }
  Loaded out;
  out.width = whole_width;
  out.height = whole_height;
  const uint32_t count = std::max(1u, detail::Get(file, 28));
  for (uint32_t i = 0; i < count && i < 15; ++i) {
    const uint32_t width = std::max(whole_width >> i, 1u), height = std::max(whole_height >> i, 1u);
    const size_t size = size_t{(width + format.block - 1) / format.block} * ((height + format.block - 1) / format.block) * format.unit;
    if (at + size > file.size()) break;
    out.levels.push_back(file.subspan(at, size));
    at += size;
  }
  if (out.levels.empty()) return fail("it is cut off");
  return out;
}

}  // namespace madden25::textures
