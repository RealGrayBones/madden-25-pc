// Draws "PC PORT" of our own under the game's logo, into the player's copy of the title pictures. The plate behind the
// logo goes on downward for it. No engine or Windows code, so that it can be tested alone.
#pragma once

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <span>
#include <vector>

#include "key_icons_core.h"

namespace madden25::logo {

// Where the tag goes in the picture, in whole blocks of 4
constexpr uint32_t kLeft = 828, kTop = 420, kWidth = 140, kHeight = 64;
// A part of the logo that tells the picture, in pixels
constexpr uint32_t kProbeLeft = 400, kProbeTop = 384, kProbeWidth = 64, kProbeHeight = 24;

// The title screen and the picture while the game starts have the same layout. Only the hash of the part is here.
struct Picture {
  uint64_t probe;
  uint32_t format;
  uint32_t endianness;
};
constexpr uint32_t kPictureWidth = 1024, kPictureHeight = 512;
constexpr Picture kPictures[] = {{0xb84300dadcc3696d, keys::kFormatDXT5, 1}, {0x6de57dc76b2bd4bb, keys::kFormat8888, 2}};

// The units of an area, row by row. Empty when they are not all in the memory.
inline std::vector<uint32_t> GetOffsets(const keys::Level& level, uint32_t left, uint32_t top, uint32_t width, uint32_t height, size_t size) {
  std::vector<uint32_t> offsets;
  for (uint32_t y = top / level.block; y < (top + height) / level.block; ++y)
    for (uint32_t x = left / level.block; x < (left + width) / level.block; ++x) {
      offsets.push_back(level.GetOffset(y * level.columns() + x));
      if (offsets.back() + level.unit > size) return {};
    }
  return offsets;
}

inline std::vector<uint8_t> Read(const uint8_t* memory, std::span<const uint32_t> offsets, uint32_t unit) {
  std::vector<uint8_t> out;
  for (uint32_t offset : offsets) out.insert(out.end(), memory + offset, memory + offset + unit);
  return out;
}

// Wide block letters of our own, in the same form as letters.h. A hole goes the other way around.
struct Letter {
  float width;
  bool red;
  const char* outline;
};
constexpr const char* kP =
    "M0 0L0 1760L1100 1760Q1450 1760 1450 1410L1450 950Q1450 600 1100 600L450 600L450 0Z"
    "M450 960L950 960Q1010 960 1010 1020L1010 1340Q1010 1400 950 1400L450 1400Z";
constexpr const char* kC =
    "M350 0Q0 0 0 350L0 1410Q0 1760 350 1760L1100 1760Q1450 1760 1450 1410L1450 1130L1010 1130L1010 1340"
    "Q1010 1400 950 1400L510 1400Q450 1400 450 1340L450 420Q450 360 510 360L950 360Q1010 360 1010 420"
    "L1010 630L1450 630L1450 350Q1450 0 1100 0Z";
constexpr const char* kO =
    "M350 0Q0 0 0 350L0 1410Q0 1760 350 1760L1100 1760Q1450 1760 1450 1410L1450 350Q1450 0 1100 0Z"
    "M510 360L940 360Q1000 360 1000 420L1000 1340Q1000 1400 940 1400L510 1400Q450 1400 450 1340L450 420Q450 360 510 360Z";
constexpr const char* kR =
    "M0 0L0 1760L1100 1760Q1450 1760 1450 1410L1450 1000Q1450 760 1240 700L1500 0L1030 0L800 640L450 640L450 0Z"
    "M450 1000L950 1000Q1010 1000 1010 1060L1010 1340Q1010 1400 950 1400L450 1400Z";
constexpr const char* kT = "M0 1400L0 1760L1400 1760L1400 1400L925 1400L925 0L475 0L475 1400Z";
constexpr Letter kText[] = {{1450, false, kP}, {1450, false, kC}, {1450, true, kP}, {1450, true, kO}, {1500, true, kR}, {1400, true, kT}};

// Even noise from 0 to 1 with cells of one unit
inline float GetNoise(float x, float y) {
  const auto at = [](int cx, int cy) {
    uint32_t h = static_cast<uint32_t>(cx) * 374761393u + static_cast<uint32_t>(cy) * 668265263u;
    h = (h ^ h >> 13) * 1274126177u;
    return static_cast<float>((h ^ h >> 16) & 1023) / 1023;
  };
  const int cx = static_cast<int>(std::floor(x)), cy = static_cast<int>(std::floor(y));
  const auto smooth = [](float t) { return t * t * (3 - 2 * t); };
  const float tx = smooth(x - static_cast<float>(cx)), ty = smooth(y - static_cast<float>(cy));
  const float top = at(cx, cy) + (at(cx + 1, cy) - at(cx, cy)) * tx;
  const float bottom = at(cx, cy + 1) + (at(cx + 1, cy + 1) - at(cx, cy + 1)) * tx;
  return top + (bottom - top) * ty;
}

// The new part with its transparency. Positions are those of the whole picture.
inline std::vector<keys::Pixel> MakeTag(float texture) {
  using namespace keys;
  // The plate behind the 25 ends at 440 and has a round corner at the right.
  constexpr Area kPlate = {836, 420, 962.5f, 473};
  constexpr float kOldEnd = 438.5f, kCorner = 21, kRadius = 11, kSide = 4;
  constexpr float kLetterTop = 443.5f, kLetterHeight = 22.5f, kGap = 3, kWordGap = 9, kPadding = 7;
  float units = 0;
  for (const Letter& letter : kText) units += letter.width;
  const float sy = kLetterHeight / letters::kCapHeight;
  const float sx = (kPlate.right - kPlate.left - 2 * kPadding - 4 * kGap - kWordGap) / units;
  std::array<Lines, 2> lines;
  float x = kPlate.left + kPadding;
  for (const Letter& letter : kText) {
    if (letter.red && lines[1].empty()) x += kWordGap - kGap;
    AddLetter(lines[letter.red], letter.outline, x, kLetterTop + kLetterHeight, sx, sy);
    x += letter.width * sx + kGap;
  }
  const auto inside = [](const Lines& of, float px, float py) {
    int winding = 0;
    for (const auto& [a, b] : of)
      if ((a.y <= py) != (b.y <= py) && a.x + (py - a.y) / (b.y - a.y) * (b.x - a.x) <= px) winding += a.y < b.y ? 1 : -1;
    return winding != 0;
  };
  // Below the old plate, and what its round corner left open
  const auto is_new = [&](float px, float py) {
    if (py >= kOldEnd) return true;
    const float dx = px - (kPlate.right - kCorner), dy = py - (kOldEnd + 2 - kCorner);
    return dx > 0 && dy > 0 && dx * dx + dy * dy > (kCorner - 2.5f) * (kCorner - 2.5f);
  };
  const auto get_distance = [&](float px, float py) { return GetDistance(kPlate, 0, 0, kRadius, px, py); };
  const auto gray = [](float v, float warm) { return Pixel{v, v - warm, v - warm, 1}; };
  const auto get = [&](float px, float py) -> Pixel {
    if (!is_new(px, py)) return {};
    const float distance = get_distance(px, py);
    if (distance <= 0) {
      const bool red = inside(lines[1], px, py);
      if (red || inside(lines[0], px, py)) {
        const float down = (py - kLetterTop) / kLetterHeight;
        // Like the logo, a letter is a little lower than the plate: dark at its upper and left side.
        const float deep = inside(lines[red], px - 1.1f, py - 1.1f) ? 1.0f : 0.6f;
        if (red) {
          const auto line = [texture](float v) { return v - 2.4f * std::floor(v / 2.4f) < 0.8f ? 1 - 0.2f * texture : 1 + 0.06f * texture; };
          const float light = deep * line(px) * line(py) * (0.82f + 0.36f * GetNoise(px / 9, py / 7)) * (1.06f - 0.14f * down);
          return {0.71f * light, 0.12f * light, 0.13f * light, 1};
        }
        const float grain = GetNoise(px / 1.5f, py / 1.2f);
        const float light = deep * (0.11f + 0.05f * GetNoise(px / 8, py / 6) + (grain > 0.62f ? 0.35f * texture * (grain - 0.62f) : 0));
        return {light, light * 1.05f, light * 1.06f, 1};
      }
      // A light rim around the letters
      for (const Lines& of : lines)
        if (inside(of, px - 1, py - 1) || inside(of, px, py - 1) || inside(of, px - 1, py)) return {0.94f, 0.955f, 0.955f, 1};
      if (distance > -1.3f) return {0.95f, 0.955f, 0.955f, 1};
      return gray(0.905f - 0.055f * std::clamp((py - 440) / 33, 0.0f, 1.0f), 0.018f);
    }
    // The side of the plate below it, and its shadow
    for (float step = 0.5f; step <= kSide; step += 0.5f)
      if (get_distance(px + step * 0.4f, py - step) <= 0) {
        const float dark = 0.5f + 0.17f * step / kSide;
        return {dark, dark + 0.02f, dark + 0.035f, 1};
      }
    const float shadow = get_distance(px + 1.5f, py - kSide - 1);
    return {0.25f, 0.3f, 0.34f, std::clamp(0.35f * (1 - shadow / 3.5f), 0.0f, 0.35f)};
  };
  constexpr int kSamples = 4;
  std::vector<Pixel> tag(size_t{kWidth} * kHeight);
  for (uint32_t i = 0; i < tag.size(); ++i) {
    Pixel sum;
    for (int s = 0; s < kSamples * kSamples; ++s) {
      const Pixel p = get(static_cast<float>(kLeft + i % kWidth) + (static_cast<float>(s % kSamples) + 0.5f) / kSamples,
                          static_cast<float>(kTop + i / kWidth) + (static_cast<float>(s / kSamples) + 0.5f) / kSamples);
      sum = {sum.r + p.r * p.a, sum.g + p.g * p.a, sum.b + p.b * p.a, sum.a + p.a};
    }
    if (sum.a > 0) tag[i] = {sum.r / sum.a, sum.g / sum.a, sum.b / sum.a, sum.a / (kSamples * kSamples)};
  }
  return tag;
}

// Packs the 16 colors of a block and leaves its alpha. Tries every pair of its colors, and then fits the best pair to all
// of them. Slower than keys::PackColors, but small letters stay clean.
inline void PackBest(const std::array<keys::Pixel, 16>& pixels, uint8_t* block) {
  using keys::Pixel;
  const auto pack = [](const Pixel& p) {
    const auto level = [](float v, float most) { return static_cast<int>(std::clamp(v, 0.0f, 1.0f) * most + 0.5f); };
    return static_cast<uint16_t>(level(p.r, 31) << 11 | level(p.g, 63) << 5 | level(p.b, 31));
  };
  const auto unpack = [](uint32_t c) {
    return Pixel{static_cast<float>(c >> 11) / 31, static_cast<float>(c >> 5 & 63) / 63, static_cast<float>(c & 31) / 31, 1};
  };
  constexpr std::array<float, 4> kSteps = {0, 1, 1.0f / 3, 2.0f / 3};
  float best = 1e9f;
  uint16_t best0 = 0, best1 = 0;
  std::array<uint8_t, 16> steps{};
  const auto attempt = [&](uint16_t c0, uint16_t c1) {
    if (c0 < c1) std::swap(c0, c1);
    const Pixel a = unpack(c0), b = unpack(c1);
    std::array<Pixel, 4> colors;
    for (size_t k = 0; k < 4; ++k)
      colors[k] = {a.r + (b.r - a.r) * kSteps[k], a.g + (b.g - a.g) * kSteps[k], a.b + (b.b - a.b) * kSteps[k], 1};
    std::array<uint8_t, 16> chosen{};
    float sum = 0;
    for (size_t i = 0; i < 16 && sum < best; ++i) {
      float least = 1e9f;
      for (size_t k = 0; k < 4; ++k) {
        const float r = pixels[i].r - colors[k].r, g = pixels[i].g - colors[k].g, blue = pixels[i].b - colors[k].b;
        if (const float error = r * r + 2 * g * g + blue * blue; error < least) {
          least = error;
          chosen[i] = static_cast<uint8_t>(k);
        }
      }
      sum += least;
    }
    if (sum >= best) return;
    best = sum;
    best0 = c0;
    best1 = c1;
    steps = chosen;
  };
  for (size_t i = 0; i < 16; ++i)
    for (size_t j = i; j < 16; ++j) attempt(pack(pixels[i]), pack(pixels[j]));
  for (int round = 0; round < 3; ++round) {
    float aa = 0, ab = 0, bb = 0;
    Pixel pa, pb;
    for (size_t i = 0; i < 16; ++i) {
      const float b = kSteps[steps[i]], a = 1 - b;
      aa += a * a;
      ab += a * b;
      bb += b * b;
      const Pixel& p = pixels[i];
      pa = {pa.r + a * p.r, pa.g + a * p.g, pa.b + a * p.b, 1};
      pb = {pb.r + b * p.r, pb.g + b * p.g, pb.b + b * p.b, 1};
    }
    const float all = aa * bb - ab * ab;
    if (all < 1e-4f) break;
    const auto solve = [all](float x, const Pixel& p, float y, const Pixel& q) {
      return Pixel{(x * p.r - y * q.r) / all, (x * p.g - y * q.g) / all, (x * p.b - y * q.b) / all, 1};
    };
    attempt(pack(solve(bb, pa, ab, pb)), pack(solve(aa, pb, ab, pa)));
  }
  std::array<uint8_t, 8> bytes = {static_cast<uint8_t>(best0), static_cast<uint8_t>(best0 >> 8), static_cast<uint8_t>(best1),
                                  static_cast<uint8_t>(best1 >> 8)};
  for (size_t i = 0; i < 16; ++i) bytes[4 + i / 4] |= static_cast<uint8_t>(steps[i] << (i % 4 * 2));
  for (size_t i = 0; i < 8; ++i) block[8 + i] = bytes[i ^ 1];
}

// Puts the tag on the units that Read gave for its area.
inline void AddTag(std::vector<uint8_t>& units, const keys::Level& level) {
  // Compressed blocks have few colors, so the texture of the letters is weaker there.
  const std::vector<keys::Pixel> tag = MakeTag(level.block == 1 ? 1 : 0.35f);
  const uint32_t columns = kWidth / level.block;
  for (uint32_t i = 0; i * level.unit < units.size(); ++i) {
    uint8_t* unit = units.data() + size_t{i} * level.unit;
    std::array<keys::Pixel, 16> pixels;
    const uint32_t count = level.block * level.block;
    if (level.block == 1) pixels[0] = {unit[1] / 255.0f, unit[2] / 255.0f, unit[3] / 255.0f, 1};
    else keys::UnpackColors(unit, pixels);
    bool covered = false;
    for (uint32_t p = 0; p < count; ++p) {
      const uint32_t x = i % columns * level.block + p % level.block, y = i / columns * level.block + p / level.block;
      const keys::Pixel& from = tag[size_t{y} * kWidth + x];
      keys::Pixel& to = pixels[p];
      covered |= from.a > 0;
      to = {to.r + (from.r - to.r) * from.a, to.g + (from.g - to.g) * from.a, to.b + (from.b - to.b) * from.a, 1};
    }
    if (!covered) continue;
    if (level.block == 1) {
      unit[1] = keys::ToByte(pixels[0].r);
      unit[2] = keys::ToByte(pixels[0].g);
      unit[3] = keys::ToByte(pixels[0].b);
    } else {
      PackBest(pixels, unit);
    }
  }
}

}  // namespace madden25::logo
