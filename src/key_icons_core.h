// Draws keyboard keys and puts them into the game's button pictures. No engine or Windows code, so
// that it can be tested alone.
#pragma once

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <string>
#include <string_view>
#include <vector>

#include "letters.h"

namespace madden25::keys {

// The buttons that the game has a picture of.
enum class Button { kA, kB, kX, kY, kLB, kRB, kLT, kRT, kBack, kStart, kLeft, kRight, kRightPress };

// The part of a picture that shows the button. The rest stays as it is.
struct Area {
  float left, top, right, bottom;
};

struct Icon {
  uint64_t hash;  // Of the game's picture. The picture itself is not part of this project.
  Button button;
  uint32_t width, height;
  uint32_t format;
  Area key;         // Where the key goes. A long name can widen it to the limits.
  Area limits;
  uint32_t clear_from;  // The first column that belongs to the button.
};

constexpr uint32_t kFormat8888 = 6;
constexpr uint32_t kFormatDXT5 = 20;
constexpr Area kSquare = {3, 3.5f, 29, 28.5f}, kWhole = {0.5f, 3.5f, 31.5f, 28.5f};
constexpr Area kWide = {17, 3.5f, 47, 28.5f}, kWideLimits = {9, 3.5f, 55, 28.5f};

constexpr Icon kIcons[] = {
    {0x420e83d4b3db7728, Button::kA, 32, 32, kFormat8888, kSquare, kWhole, 0},
    {0x9d3aedd7d32731e5, Button::kB, 32, 32, kFormat8888, kSquare, kWhole, 0},
    {0xeec5913ae2407439, Button::kX, 32, 32, kFormat8888, kSquare, kWhole, 0},
    {0xd6ef36968a6b234d, Button::kY, 32, 32, kFormat8888, kSquare, kWhole, 0},
    {0x467ba5e8740077e7, Button::kLB, 64, 32, kFormat8888, kWide, kWideLimits, 0},
    {0xd90ff4a1dff8ebcc, Button::kRB, 64, 32, kFormat8888, kWide, kWideLimits, 0},
    {0x03da94e616b77e94, Button::kLT, 32, 32, kFormat8888, kSquare, kWhole, 0},
    {0x449f66f0c6c57dc3, Button::kRT, 32, 32, kFormat8888, kSquare, kWhole, 0},
    {0x0cb6a6a1d2829692, Button::kBack, 32, 32, kFormat8888, kSquare, kWhole, 0},
    {0xb390dba44cf05daf, Button::kStart, 256, 64, kFormatDXT5, {206, 14, 250, 50}, {202, 14, 254, 50}, 200},
    {0x82d16b63f4a25d99, Button::kLeft, 64, 64, kFormatDXT5, kWhole, kWhole, 0},
    {0x9220d9e05d3266ea, Button::kRight, 64, 64, kFormatDXT5, kWhole, kWhole, 0},
    {0xd4ba7bd45ea1b189, Button::kRightPress, 64, 32, kFormat8888, kWide, kWideLimits, 0},
};

constexpr std::string_view kArrows = "\x01";

// What a key shows. Empty when there is no short name for it, or when it needs a second key.
inline std::string GetKeyLabel(std::string_view keys) {
  std::string name(keys.substr(0, keys.find(',')));
  while (!name.empty() && name.back() == ' ') name.pop_back();
  if (name.find('+') != std::string::npos) return {};
  static constexpr std::pair<std::string_view, std::string_view> kNames[] = {
      {"Return", "ENTER"},   {"Escape", "ESC"},    {"Control", "CTRL"},  {"Backspace", "BKSP"},
      {"Delete", "DEL"},     {"Insert", "INS"},    {"PageUp", "PGUP"},   {"PageDown", "PGDN"},
      {"CapsLock", "CAPS"},  {"Backtick", "TILDE"}, {"Semicolon", "SEMI"}, {"Backslash", "BSLSH"},
      {"Period", "DOT"},     {"LBracket", "LBR"},  {"RBracket", "RBR"},  {"NumpadEnter", "ENTER"},
      {"WheelUp", "WHUP"},   {"WheelDown", "WHDN"}, {"Mouse4", "MB4"},   {"Mouse5", "MB5"}};
  for (const auto& [from, to] : kNames)
    if (name == from) return std::string(to);
  if (name.size() == 7 && name.starts_with("Numpad")) return "NUM" + name.substr(6);
  for (char& c : name) {
    if (c >= 'a' && c <= 'z') c = static_cast<char>(c - 'a' + 'A');
    if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return {};
  }
  return name.size() <= 5 ? name : std::string();
}

// One name for the four keys of a stick, such as WASD.
inline std::string GetStickLabel(const std::string& up, const std::string& left,
                                 const std::string& down, const std::string& right) {
  if (up == "UP" && left == "LEFT" && down == "DOWN" && right == "RIGHT") return std::string(kArrows);
  if (up.size() == 1 && left.size() == 1 && down.size() == 1 && right.size() == 1)
    return up + left + down + right;
  return {};
}

struct Pixel {
  float r = 0, g = 0, b = 0, a = 0;
};

struct Point {
  float x, y;
};

using Lines = std::vector<std::array<Point, 2>>;

// Adds the outline of a letter. The outlines have moves, lines and quadratic curves.
inline void AddLetter(Lines& lines, const char* outline, float x, float baseline, float sx, float sy) {
  Point at{}, start{};
  const auto number = [&outline] {
    char* end = nullptr;
    const float value = static_cast<float>(std::strtol(outline, &end, 10));
    outline = end;
    return value;
  };
  const auto point = [&] {
    const float px = number(), py = number();
    return Point{x + px * sx, baseline - py * sy};
  };
  while (*outline) {
    const char step = *outline++;
    if (step == 'Z') {
      lines.push_back({at, start});
      at = start;
    } else if (step == 'M') {
      at = start = point();
    } else if (step == 'L') {
      const Point to = point();
      lines.push_back({at, to});
      at = to;
    } else if (step == 'Q') {
      const Point bend = point(), to = point();
      Point from = at;
      for (int i = 1; i <= 6; ++i) {
        const float t = static_cast<float>(i) / 6, u = 1 - t;
        const Point next{u * u * at.x + 2 * u * t * bend.x + t * t * to.x,
                         u * u * at.y + 2 * u * t * bend.y + t * t * to.y};
        lines.push_back({from, next});
        from = next;
      }
      at = to;
    }
  }
}

inline bool IsInside(const Lines& lines, float x, float y) {
  int winding = 0;
  for (const auto& [a, b] : lines) {
    if ((a.y <= y) == (b.y <= y)) continue;
    if (a.x + (y - a.y) / (b.y - a.y) * (b.x - a.x) > x) winding += a.y < b.y ? 1 : -1;
  }
  return winding != 0;
}

inline const letters::Letter* FindLetter(char c) {
  for (const letters::Letter& letter : letters::kLetters)
    if (letter.character == c) return &letter;
  return nullptr;
}

constexpr float kSpacing = 110;    // Between letters, in font units. Small letters need the room.
constexpr float kNarrowest = 0.86f;  // How much a long name can be squeezed.

inline float GetTextWidth(std::string_view text) {
  float width = -kSpacing;
  for (char c : text)
    if (const letters::Letter* letter = FindLetter(c)) width += static_cast<float>(letter->width) + kSpacing;
  return width;
}

// Distance to a rectangle with round corners, negative inside.
inline float GetDistance(const Area& r, float radius, float x, float y) {
  const float dx = std::max({r.left + radius - x, x - (r.right - radius), 0.0f});
  const float dy = std::max({r.top + radius - y, y - (r.bottom - radius), 0.0f});
  if (dx > 0 || dy > 0) return std::sqrt(dx * dx + dy * dy) - radius;
  return std::max({r.left - x, x - r.right, r.top - y, y - r.bottom});
}

// Draws the key over the pixels of an icon, which are cleared first.
inline void DrawKey(const Icon& icon, const std::string& label, std::vector<Pixel>& pixels) {
  Area key = icon.key;
  const float height = key.bottom - key.top;
  const float wanted = height * (label.size() == 1 ? 0.6f : 0.48f);
  const float text_width = GetTextWidth(label);
  const float padding = height * 0.13f;
  Lines lines;
  if (label == kArrows) {
    const float x = (key.left + key.right) / 2, y = (key.top + key.bottom) / 2;
    const float inner = height * 0.13f, outer = height * 0.4f, half = height * 0.17f;
    const std::array<Point, 3> up = {Point{0, -outer}, Point{half, -inner}, Point{-half, -inner}};
    for (int turn = 0; turn < 4; ++turn) {
      std::array<Point, 3> at = up;
      for (Point& p : at) {
        for (int i = 0; i < turn; ++i) p = {-p.y, p.x};
        p = {p.x + x, p.y + y};
      }
      for (int i = 0; i < 3; ++i) lines.push_back({at[i], at[(i + 1) % 3]});
    }
  } else {
    float sy = wanted / letters::kCapHeight;
    const float room = icon.limits.right - icon.limits.left - 2 * padding;
    float sx = sy;
    if (text_width * sx > room) {
      sx = room / text_width;
      sy = std::min(sy, sx / kNarrowest);
    }
    const float need = text_width * sx + 2 * padding;
    if (need > key.right - key.left) {
      const float middle = (icon.limits.left + icon.limits.right) / 2;
      key.left = middle - need / 2;
      key.right = middle + need / 2;
    }
    float x = (key.left + key.right - text_width * sx) / 2;
    const float baseline = (key.top + key.bottom + letters::kCapHeight * sy) / 2 - height * 0.02f;
    for (char c : label) {
      const letters::Letter* letter = FindLetter(c);
      if (!letter) continue;
      AddLetter(lines, letter->outline, x, baseline, sx, sy);
      x += (static_cast<float>(letter->width) + kSpacing) * sx;
    }
  }

  constexpr int kSamples = 6;
  const float radius = height * 0.2f, edge = height * 0.055f;
  for (uint32_t py = 0; py < icon.height; ++py) {
    for (uint32_t px = icon.clear_from; px < icon.width; ++px) {
      Pixel sum;
      for (int s = 0; s < kSamples * kSamples; ++s) {
        const float x = static_cast<float>(px) + (static_cast<float>(s % kSamples) + 0.5f) / kSamples;
        const float y = static_cast<float>(py) + (static_cast<float>(s / kSamples) + 0.5f) / kSamples;
        const float distance = GetDistance(key, radius, x, y);
        if (distance > 0) continue;
        float shade = 0.12f;                               // The dark edge
        if (distance < -edge) {
          const float down = (y - key.top) / height;
          shade = down > 0.86f ? 0.62f : 0.97f - 0.12f * down;  // The front of the key, and its top
          if (IsInside(lines, x, y)) shade = 0.06f;
        }
        sum.r += shade;
        sum.a += 1;
      }
      Pixel& out = pixels[py * icon.width + px];
      const float shade = sum.a > 0 ? sum.r / sum.a : 0.12f;
      out = {shade, shade, shade, sum.a / (kSamples * kSamples)};
    }
  }
}

// Where a texel or a block is in the memory of a tiled picture. Rows are in units, not texels.
inline uint32_t GetTiledOffset(uint32_t x, uint32_t y, uint32_t pitch, uint32_t unit_log2) {
  const uint32_t macro = ((x >> 5) + (y >> 5) * (pitch >> 5)) << (unit_log2 + 7);
  const uint32_t micro = ((x & 7) + ((y & 0xE) << 2)) << unit_log2;
  const uint32_t offset = macro + ((micro & ~0xFu) << 1) + (micro & 0xF) + ((y & 1) << 4);
  return ((offset & ~0x1FFu) << 3) + ((y & 16) << 7) + ((offset & 0x1C0) << 2) +
         (((((y & 8) >> 2) + (x >> 3)) & 3) << 6) + (offset & 0x3F);
}

struct Layout {
  uint32_t columns, rows, unit, unit_log2, pitch;
};

inline Layout GetLayout(uint32_t width, uint32_t height, uint32_t format, uint32_t pitch) {
  if (format == kFormatDXT5)
    return {(width + 3) / 4, (height + 3) / 4, 16, 4, (pitch / 4 + 31) & ~31u};
  return {width, height, 4, 2, (pitch + 31) & ~31u};
}

inline uint32_t GetOffset(const Layout& layout, uint32_t unit) {
  return GetTiledOffset(unit % layout.columns, unit / layout.columns, layout.pitch, layout.unit_log2);
}

// Takes only the bytes of the picture, because the memory between them can belong to other pictures.
// Returns nothing when the picture does not fit in the memory.
inline std::vector<uint8_t> Gather(const Layout& layout, const uint8_t* memory, size_t size) {
  std::vector<uint8_t> out(size_t{layout.columns} * layout.rows * layout.unit);
  for (uint32_t i = 0; i < layout.columns * layout.rows; ++i) {
    const uint32_t offset = GetOffset(layout, i);
    if (offset + layout.unit > size) return {};
    std::copy_n(memory + offset, layout.unit, out.data() + size_t{i} * layout.unit);
  }
  return out;
}

inline uint64_t GetHash(const std::vector<uint8_t>& bytes) {
  uint64_t hash = 0xcbf29ce484222325;
  for (uint8_t byte : bytes) hash = (hash ^ byte) * 0x100000001b3;
  return hash;
}

inline uint8_t ToByte(float value) {
  return static_cast<uint8_t>(std::clamp(value, 0.0f, 1.0f) * 255 + 0.5f);
}

// Packs 4 x 4 pixels. The keys are gray, so the colors lie on one line and this is close to exact.
inline void PackDXT5(const std::array<Pixel, 16>& block, uint8_t* out) {
  std::array<uint8_t, 16> bytes{};
  uint8_t high = 0, low = 255;
  float light = 0, dark = 1;
  for (const Pixel& p : block) {
    high = std::max(high, ToByte(p.a));
    low = std::min(low, ToByte(p.a));
    if (p.a == 0) continue;
    light = std::max(light, p.r);
    dark = std::min(dark, p.r);
  }
  if (light < dark) light = dark = 0.12f;
  bytes[0] = high;
  bytes[1] = low;
  uint64_t alpha = 0;
  uint32_t color = 0;
  const auto pack = [](float v) {
    return static_cast<uint16_t>((static_cast<int>(v * 31 + 0.5f) << 11) |
                                 (static_cast<int>(v * 63 + 0.5f) << 5) | static_cast<int>(v * 31 + 0.5f));
  };
  const uint16_t c0 = pack(light), c1 = pack(dark);
  for (int i = 0; i < 16; ++i) {
    const Pixel& p = block[static_cast<size_t>(i)];
    // Steps from the first value to the second: 0 to 7 for the alpha and 0 to 3 for the color.
    const int a = high > low ? ((high - ToByte(p.a)) * 7 + (high - low) / 2) / (high - low) : 0;
    const int c = light > dark ? std::clamp(static_cast<int>((light - p.r) / (light - dark) * 3 + 0.5f), 0, 3) : 0;
    alpha |= uint64_t{static_cast<uint64_t>(a == 0 ? 0 : a == 7 ? 1 : a + 1)} << (3 * i);
    color |= static_cast<uint32_t>(c == 0 ? 0 : c == 3 ? 1 : c + 1) << (2 * i);
  }
  for (size_t i = 0; i < 6; ++i) bytes[2 + i] = static_cast<uint8_t>(alpha >> (8 * i));
  bytes[8] = static_cast<uint8_t>(c0);
  bytes[9] = static_cast<uint8_t>(c0 >> 8);
  bytes[10] = static_cast<uint8_t>(c1);
  bytes[11] = static_cast<uint8_t>(c1 >> 8);
  for (size_t i = 0; i < 4; ++i) bytes[12 + i] = static_cast<uint8_t>(color >> (8 * i));
  // The console keeps these in big endian 16 bit words.
  for (size_t i = 0; i < 16; ++i) out[i] = bytes[i ^ 1];
}

// Returns the bytes of the picture with the key in place of the button.
inline std::vector<uint8_t> MakePicture(const Icon& icon, const std::vector<uint8_t>& original,
                                        const std::string& label) {
  std::vector<Pixel> pixels(size_t{icon.width} * icon.height);
  DrawKey(icon, label, pixels);
  std::vector<uint8_t> out = original;
  if (icon.format == kFormat8888) {
    for (size_t i = 0; i < pixels.size(); ++i) {
      out[i * 4] = ToByte(pixels[i].a);
      out[i * 4 + 1] = ToByte(pixels[i].r);
      out[i * 4 + 2] = ToByte(pixels[i].g);
      out[i * 4 + 3] = ToByte(pixels[i].b);
    }
    return out;
  }
  const uint32_t columns = icon.width / 4;
  for (uint32_t i = 0; i < columns * (icon.height / 4); ++i) {
    const uint32_t x = i % columns * 4, y = i / columns * 4;
    if (x < icon.clear_from) continue;
    std::array<Pixel, 16> block;
    for (uint32_t p = 0; p < 16; ++p) block[p] = pixels[(y + p / 4) * icon.width + x + p % 4];
    PackDXT5(block, out.data() + size_t{i} * 16);
  }
  return out;
}

}  // namespace madden25::keys
