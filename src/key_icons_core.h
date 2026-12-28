// Draws keyboard keys and puts them into the game's button pictures. No engine or Windows code, so
// that it can be tested alone.
#pragma once

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <span>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "letters.h"

namespace madden25::keys {

// The buttons that the game has a picture of.
enum class Button {
  kA, kB, kX, kY, kLB, kRB, kLT, kRT, kBack, kStart, kLeft, kRight, kRightPress,
  kLeftLeft, kLeftUp, kLeftRight, kLeftDown, kRightLeft, kRightUp, kRightRight, kRightDown,
  kPadUp, kPadDown, kPadLeft, kPadRight, kPad, kCount
};

using Labels = std::array<std::string, static_cast<size_t>(Button::kCount)>;

struct Area {
  float left, top, right, bottom;
};

// What is behind a button. Most pictures have nothing there. A page of the manual is one whole picture, so what the
// button covered has to be made again.
enum class Ground {
  kNone,
  kStripes,  // The rows of the lists. Their pattern repeats every 20 pixels.
  kSides,    // Anything else, from what is left and right of the button
};

// The place of one button in a picture.
struct Cell {
  Button button;
  Area clear;   // What belongs to the button, in whole blocks of 4
  Area key;     // Where the key goes. A long name can widen it to the limits.
  Area limits;
  Ground ground = Ground::kNone;
  Area place = {};   // Where the button is. The two directions of a stick share one.
  float shade = 1;   // For a button that the picture shows darker
};

struct Picture {
  uint64_t hash;  // Of the game's picture. The picture itself is not part of this project.
  uint32_t width, height;
  uint32_t format;
  std::span<const Cell> cells;
};

constexpr uint32_t kFormat8888 = 6;
constexpr uint32_t kFormatDXT1 = 18;
constexpr uint32_t kFormatDXT5 = 20;

constexpr Cell MakeSmall(Button button) {
  return {button, {0, 0, 32, 32}, {3, 3.5f, 29, 28.5f}, {0.5f, 3.5f, 31.5f, 28.5f}};
}
constexpr Cell MakeWide(Button button) {
  return {button, {0, 0, 64, 32}, {17, 3.5f, 47, 28.5f}, {9, 3.5f, 55, 28.5f}};
}
constexpr Cell MakeBig(Button button) {
  return {button, {0, 0, 32, 32}, {2, 2, 30, 30}, {0.3f, 2, 31.7f, 30}};
}
constexpr Cell MakeStick(Button button) {
  return {button, {0, 0, 64, 64}, {0.5f, 3.5f, 31.5f, 28.5f}, {0.5f, 3.5f, 31.5f, 28.5f}};
}
// A place in the sheet of the match, which has squares of 64 pixels in a row.
constexpr Cell MakeSheet(Button button, int index, Area key, Area limits) {
  const float x = static_cast<float>(index) * 64;
  return {button,
          {x, 0, x + 64, 64},
          {x + key.left, key.top, x + key.right, key.bottom},
          {x + limits.left, limits.top, x + limits.right, limits.bottom}};
}

constexpr Cell kCells[] = {
    MakeBig(Button::kA), MakeBig(Button::kB), MakeBig(Button::kX), MakeBig(Button::kY),
    {Button::kRB, {0, 0, 64, 32}, {8, 2, 36, 30}, {4, 2, 40, 30}},
    MakeSmall(Button::kA), MakeSmall(Button::kB), MakeSmall(Button::kX), MakeSmall(Button::kY),
    MakeWide(Button::kLB), MakeWide(Button::kRB), MakeSmall(Button::kLT), MakeSmall(Button::kRT),
    MakeSmall(Button::kBack),
    {Button::kStart, {200, 0, 256, 64}, {206, 14, 250, 50}, {202, 14, 254, 50}},
    MakeStick(Button::kLeft), MakeStick(Button::kRight), MakeWide(Button::kRightPress),
    MakeStick(Button::kPad)};

constexpr Area kRound = {11, 12, 52, 53}, kRoundLimits = {8, 12, 55, 53};
constexpr Area kShoulder = {13, 13, 52, 52}, kShoulderLimits = {7, 13, 58, 52};
constexpr Area kStick = {8, 12, 56, 54};
constexpr Cell kSheetCells[] = {
    MakeSheet(Button::kA, 0, kRound, kRoundLimits),
    MakeSheet(Button::kB, 1, kRound, kRoundLimits),
    MakeSheet(Button::kX, 2, kRound, kRoundLimits),
    MakeSheet(Button::kY, 3, kRound, kRoundLimits),
    MakeSheet(Button::kLB, 6, kShoulder, kShoulderLimits),
    MakeSheet(Button::kRB, 7, kShoulder, kShoulderLimits),
    MakeSheet(Button::kLT, 8, kShoulder, kShoulderLimits),
    MakeSheet(Button::kRT, 9, kShoulder, kShoulderLimits),
    MakeSheet(Button::kLeft, 10, kStick, kStick),
    MakeSheet(Button::kRight, 11, kStick, kStick),
    MakeSheet(Button::kBack, 14, kRound, kRoundLimits),
    MakeSheet(Button::kStart, 15, kRound, kRoundLimits),
    MakeSheet(Button::kLeftLeft, 16, kRound, kRoundLimits),
    MakeSheet(Button::kLeftUp, 17, kRound, kRoundLimits),
    MakeSheet(Button::kLeftRight, 18, kRound, kRoundLimits),
    MakeSheet(Button::kLeftDown, 19, kRound, kRoundLimits),
    MakeSheet(Button::kRightLeft, 20, kRound, kRoundLimits),
    MakeSheet(Button::kRightUp, 21, kRound, kRoundLimits),
    MakeSheet(Button::kRightRight, 22, kRound, kRoundLimits),
    MakeSheet(Button::kRightDown, 23, kRound, kRoundLimits),
};

constexpr std::span<const Cell> One(size_t index) { return {kCells + index, 1}; }

constexpr Picture kPictures[] = {
    // All buttons of a match, also the ones over the receivers. This one has smaller copies.
    {0xf754e920346de39f, 2048, 64, kFormatDXT1, kSheetCells},
    // Single buttons, first a set that loads with a match and then the ones of the menus
    {0x6593b59947165482, 32, 32, kFormat8888, One(0)},
    {0x8453733365fd61c6, 32, 32, kFormat8888, One(1)},
    {0x48cf02d25e750480, 32, 32, kFormat8888, One(2)},
    {0xbf43f41c864e9857, 32, 32, kFormat8888, One(3)},
    {0xaf4032208d50661d, 64, 32, kFormat8888, One(4)},
    {0x420e83d4b3db7728, 32, 32, kFormat8888, One(5)},
    {0x9d3aedd7d32731e5, 32, 32, kFormat8888, One(6)},
    {0xeec5913ae2407439, 32, 32, kFormat8888, One(7)},
    {0xd6ef36968a6b234d, 32, 32, kFormat8888, One(8)},
    {0x467ba5e8740077e7, 64, 32, kFormat8888, One(9)},
    {0xd90ff4a1dff8ebcc, 64, 32, kFormat8888, One(10)},
    {0x03da94e616b77e94, 32, 32, kFormat8888, One(11)},
    {0x449f66f0c6c57dc3, 32, 32, kFormat8888, One(12)},
    {0x0cb6a6a1d2829692, 32, 32, kFormat8888, One(13)},
    {0xb390dba44cf05daf, 256, 64, kFormatDXT5, One(14)},
    {0x82d16b63f4a25d99, 64, 64, kFormatDXT5, One(15)},
    {0x9220d9e05d3266ea, 64, 64, kFormatDXT5, One(16)},
    {0xd4ba7bd45ea1b189, 64, 32, kFormat8888, One(17)},
    {0x43dd3248a154521c, 64, 64, kFormatDXT5, One(18)},  // The D-pad of the instant replay
};

// Labels that are drawn and not written.
constexpr char kFourArrows = '\x01', kArrowUp = '\x02', kArrowRight = '\x03', kArrowDown = '\x04',
               kArrowLeft = '\x05';
// Before a letter: it is on a round button of a controller, in one of these colors.
constexpr char kGreen = '\x06', kRed = '\x07', kBlue = '\x08', kYellow = '\x0b';
// Before the name of a button of a Switch controller.
constexpr char kSwitch = '\x0c';
// The same for the signs of a PlayStation controller, and the signs themselves.
constexpr char kCrossColor = '\x0e', kCircleColor = '\x0f', kSquareColor = '\x10', kTriangleColor = '\x11';
constexpr char kCross = '\x12', kCircle = '\x13', kSquare = '\x14', kTriangle = '\x15', kPlus = '\x16', kMinus = '\x17';
// Before a name: a dark button that is not round, such as the shoulder buttons.
constexpr char kDark = '\x18';

// What a key shows. Empty when there is no short name for it, or when it needs a second key.
inline std::string GetKeyLabel(std::string_view keys) {
  std::string name(keys.substr(0, keys.find(',')));
  while (!name.empty() && name.back() == ' ') name.pop_back();
  if (name.find('+') != std::string::npos) return {};
  static constexpr std::pair<std::string_view, std::string_view> kNames[] = {
      {"Up", "\x02"}, {"Right", "\x03"}, {"Down", "\x04"}, {"Left", "\x05"},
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
  if (up == std::string(1, kArrowUp) && left == std::string(1, kArrowLeft) &&
      down == std::string(1, kArrowDown) && right == std::string(1, kArrowRight))
    return std::string(1, kFourArrows);
  for (const std::string* label : {&up, &left, &down, &right})
    if (label->size() == 1 && (*label)[0] <= kArrowLeft) return {};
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

// How a button of a controller looks. The rim and the ring are parts of its height.
struct Look {
  Pixel ring, letter;
  Pixel body{0.08f, 0.08f, 0.08f, 1};
  float lighter = 0.2f;  // Of the body at the bottom
  Pixel rim{};
  float rim_width = 0.03f, ring_width = 0.12f;
};

inline bool IsButton(const std::string& label) { return label[0] > kArrowLeft && label[0] < ' '; }

// The colors of a button by the mark before its name. On the field, a Switch controller has colors for the letters.
inline Look GetLook(const std::string& label, bool field) {
  const auto ring = [](const Pixel& color, const Pixel& letter) {
    Look look{color, letter};
    look.rim = {color.r * 0.25f, color.g * 0.25f, color.b * 0.25f, 1};
    return look;
  };
  constexpr Pixel kGrayRing{0.5f, 0.52f, 0.56f, 1}, kLight{0.97f, 0.97f, 0.97f, 1}, kInk{0.07f, 0.08f, 0.08f, 1};
  switch (label[0]) {
    case kGreen: return ring({0.05f, 0.75f, 0.12f, 1}, {0.47f, 0.9f, 0.5f, 1});
    case kRed: return ring({0.86f, 0.13f, 0.13f, 1}, {1, 0.47f, 0.47f, 1});
    case kBlue: return ring({0.08f, 0.42f, 0.78f, 1}, {0.36f, 0.76f, 1, 1});
    case kYellow: return ring({0.93f, 0.6f, 0.08f, 1}, {1, 0.85f, 0.12f, 1});
    case kCrossColor: return ring(kGrayRing, {0.55f, 0.74f, 1, 1});
    case kCircleColor: return ring(kGrayRing, {1, 0.42f, 0.42f, 1});
    case kSquareColor: return ring(kGrayRing, {1, 0.58f, 0.85f, 1});
    case kTriangleColor: return ring(kGrayRing, {0.35f, 0.9f, 0.7f, 1});
    case kDark: {
      Look look = ring({0.62f, 0.63f, 0.66f, 1}, kLight);
      look.ring_width = 0.1f;
      return look;
    }
    default: break;
  }
  const char letter = label.size() == 2 ? label[1] : ' ';
  Pixel color{0.95f, 0.95f, 0.95f, 1};
  if (field && letter == 'A') color = {0.98f, 0.21f, 0.14f, 1};
  if (field && letter == 'B') color = {1, 0.84f, 0.17f, 1};
  if (field && letter == 'X') color = {0.29f, 0.43f, 1, 1};
  if (field && letter == 'Y') color = {0.3f, 0.88f, 0.46f, 1};
  const bool shoulder = letter == 'L' || letter == 'R' || label.size() > 2;
  if (field && shoulder) return {kLight, kLight, kInk, 0, kLight, 0, 0.08f};
  // The dark rim is for menus with a light ground.
  return {color, kInk, color, 0, {0.12f, 0.12f, 0.12f, 1}, field ? 0 : 0.05f, 0};
}

// Distance to a rectangle with round corners, negative inside.
inline float GetDistance(const Area& r, float radius, float x, float y) {
  const float dx = std::max({r.left + radius - x, x - (r.right - radius), 0.0f});
  const float dy = std::max({r.top + radius - y, y - (r.bottom - radius), 0.0f});
  if (dx > 0 || dy > 0) return std::sqrt(dx * dx + dy * dy) - radius;
  return std::max({r.left - x, x - r.right, r.top - y, y - r.bottom});
}

// The same with a radius of its own for the two upper corners.
inline float GetDistance(const Area& r, float left, float right, float bottom, float x, float y) {
  const bool upper = y < (r.top + r.bottom) / 2;
  return GetDistance(r, !upper ? bottom : x < (r.left + r.right) / 2 ? left : right, x, y);
}

inline void AddArrow(Lines& lines, Point middle, int turns, float tip, float base, float half) {
  std::array<Point, 3> at = {Point{0, -tip}, Point{half, -base}, Point{-half, -base}};
  for (Point& p : at) {
    for (int i = 0; i < turns; ++i) p = {-p.y, p.x};
    p = {p.x + middle.x, p.y + middle.y};
  }
  for (size_t i = 0; i < 3; ++i) lines.push_back({at[i], at[(i + 1) % 3]});
}

// The signs of the round buttons. An outline has a second one inside that goes the other way around.
inline void AddSign(Lines& lines, Point middle, char sign, float height) {
  const auto add = [&](std::span<const Point> points, bool back) {
    for (size_t i = 0; i < points.size(); ++i) {
      std::array<Point, 2> line = {points[i], points[(i + 1) % points.size()]};
      if (back) std::swap(line[0], line[1]);
      for (Point& p : line) p = {middle.x + p.x * height, middle.y + p.y * height};
      lines.push_back(line);
    }
  };
  const auto bar = [&](float half, float thick, float turn) {
    std::array<Point, 4> p = {Point{-half, -thick}, Point{half, -thick}, Point{half, thick}, Point{-half, thick}};
    for (Point& q : p) q = {q.x * std::cos(turn) - q.y * std::sin(turn), q.x * std::sin(turn) + q.y * std::cos(turn)};
    add(p, false);
  };
  const auto ring = [&](int corners, float radius, float inner, float turn, float down) {
    for (const float r : {radius, inner}) {
      std::vector<Point> p;
      for (int i = 0; i < corners; ++i) {
        const float angle = turn + 6.2831853f * static_cast<float>(i) / static_cast<float>(corners);
        p.push_back({std::cos(angle) * r, std::sin(angle) * r + down});
      }
      add(p, r == inner);
    }
  };
  constexpr float kQuarter = 1.5707963f;
  switch (sign) {
    case kCross:
      bar(0.29f, 0.045f, kQuarter / 2);
      bar(0.29f, 0.045f, -kQuarter / 2);
      break;
    case kCircle:
      ring(32, 0.26f, 0.17f, 0, 0);
      break;
    case kSquare:
      ring(4, 0.32f, 0.195f, kQuarter / 2, 0);
      break;
    case kTriangle:
      ring(3, 0.33f, 0.15f, -kQuarter, 0.055f);
      break;
    case kPlus:
      bar(0.25f, 0.06f, kQuarter);
      [[fallthrough]];
    case kMinus:
      bar(0.25f, 0.06f, 0);
      break;
    default:
      break;
  }
}

inline Area Scale(const Area& area, float scale) {
  return {area.left * scale, area.top * scale, area.right * scale, area.bottom * scale};
}

// Draws the key in the place of its button. The scale is less than 1 for a smaller copy.
inline void DrawKey(const Cell& cell, const std::string& name, float scale, uint32_t width,
                    std::vector<Pixel>& pixels, bool field = false) {
  const bool button = IsButton(name);
  const Look look = button ? GetLook(name, field) : Look{};
  const std::string label = button ? name.substr(1) : name;
  const Area clear = Scale(cell.clear, scale), limits = Scale(cell.limits, scale);
  Area key = Scale(cell.key, scale);
  const float height = key.bottom - key.top;
  const Point middle = {(key.left + key.right) / 2, (key.top + key.bottom) / 2 - height * 0.02f};
  const bool trigger = label == "L2" || label == "R2" || label == "ZL" || label == "ZR";
  const bool left_side = label == "L1" || label == "L" || label == "ZL", right_side = label == "R1" || label == "R" || label == "ZR";
  const bool round = button && name[0] != kDark && label.size() == 1 && !left_side && !right_side;
  if (round) {
    key.left = middle.x - height / 2;
    key.right = middle.x + height / 2;
  }
  Lines lines;
  if (label[0] == kFourArrows) {
    for (int turns = 0; turns < 4; ++turns)
      AddArrow(lines, middle, turns, height * 0.4f, height * 0.13f, height * 0.17f);
  } else if (label[0] >= kCross && label[0] <= kMinus) {
    AddSign(lines, middle, label[0], height);
  } else if (label[0] <= kArrowLeft) {
    AddArrow(lines, middle, label[0] - kArrowUp, height * 0.27f, height * -0.2f, height * 0.3f);
  } else {
    const float wanted = height * (label.size() == 1 ? 0.6f : 0.48f);
    const float text_width = GetTextWidth(label);
    const float padding = height * 0.13f;
    const float room = limits.right - limits.left - 2 * padding;
    float sy = wanted / letters::kCapHeight, sx = round || (button && label.size() == 1) ? sy * 1.25f : sy;
    if (text_width * sx > room) {
      sx = room / text_width;
      sy = std::min(sy, sx / kNarrowest);
    }
    const float need = text_width * sx + 2 * padding;
    if (!round && need > key.right - key.left) {
      const float center = (limits.left + limits.right) / 2;
      key.left = center - need / 2;
      key.right = center + need / 2;
    }
    float x = (key.left + key.right - text_width * sx) / 2;
    const float baseline = middle.y + letters::kCapHeight * sy / 2;
    for (char c : label) {
      const letters::Letter* letter = FindLetter(c);
      if (!letter) continue;
      AddLetter(lines, letter->outline, x, baseline, sx, sy);
      x += (static_cast<float>(letter->width) + kSpacing) * sx;
    }
  }

  // Each pixel is the average of several points. The large sheet needs fewer of them.
  const int samples = clear.right - clear.left > 32 && height > 32 ? 4 : 6;
  const float step = 1.0f / static_cast<float>(samples);
  const float radius = height * (round ? 0.5f : name[0] == kSwitch ? 0.07f : 0.2f);
  // A shoulder button is rounder on its outer side, and a trigger of a PlayStation controller on both.
  float upper_left = radius, upper_right = radius;
  if (button && !round) {
    const bool both = trigger && name[0] == kDark;
    if (both || left_side) upper_left = height * 0.42f;
    if (both || right_side) upper_right = height * 0.42f;
  }
  const float edge = std::max(height * 0.055f, 0.8f);
  const uint32_t left = static_cast<uint32_t>(clear.left), right = static_cast<uint32_t>(clear.right);
  std::vector<std::pair<float, int>> crossings;
  for (uint32_t py = static_cast<uint32_t>(clear.top); py < static_cast<uint32_t>(clear.bottom); ++py) {
    for (uint32_t px = left; px < right; ++px) pixels[py * width + px] = {};
    for (int row = 0; row < samples; ++row) {
      const float y = static_cast<float>(py) + (static_cast<float>(row) + 0.5f) * step;
      crossings.clear();
      for (const auto& [a, b] : lines)
        if ((a.y <= y) != (b.y <= y))
          crossings.emplace_back(a.x + (y - a.y) / (b.y - a.y) * (b.x - a.x), a.y < b.y ? 1 : -1);
      std::sort(crossings.begin(), crossings.end());
      const float down = (y - key.top) / height;
      const float front = down > 0.86f ? 0.62f : 0.97f - 0.12f * down;  // The front of the key, and its top
      size_t next = 0;
      int winding = 0;
      for (uint32_t px = left; px < right; ++px) {
        Pixel& pixel = pixels[py * width + px];
        for (int column = 0; column < samples; ++column) {
          const float x = static_cast<float>(px) + (static_cast<float>(column) + 0.5f) * step;
          while (next < crossings.size() && crossings[next].first <= x) winding += crossings[next++].second;
          const float distance = GetDistance(key, upper_left, upper_right, radius, x, y);
          if (distance > 0) continue;
          if (button) {
            const float more = look.lighter * down;
            const Pixel body{look.body.r + more, look.body.g + more, look.body.b + more, 1};
            const float rim = height * look.rim_width, ring = height * (look.ring_width > 0 ? look.ring_width : look.rim_width);
            const Pixel& color = distance >= -rim ? look.rim : distance >= -ring ? look.ring : winding != 0 ? look.letter : body;
            pixel = {pixel.r + color.r, pixel.g + color.g, pixel.b + color.b, pixel.a + 1};
            continue;
          }
          pixel.r += distance >= -edge ? 0.12f : winding != 0 ? 0.06f : front;
          pixel.a += 1;
        }
      }
    }
    for (uint32_t px = left; px < right; ++px) {
      Pixel& pixel = pixels[py * width + px];
      if (button) {
        const float count = pixel.a;
        pixel = count > 0 ? Pixel{pixel.r / count, pixel.g / count, pixel.b / count, count * step * step}
                          : Pixel{look.ring.r, look.ring.g, look.ring.b, 0};
        continue;
      }
      const float shade = pixel.a > 0 ? pixel.r / pixel.a : 0.12f;
      pixel = {shade, shade, shade, pixel.a * step * step};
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

// One size of a picture in the game's memory. A unit is a pixel or a block of 4 x 4.
struct Level {
  uint32_t width, height;
  uint32_t unit, unit_log2, block;  // Bytes in a unit, and pixels in a row of it
  uint32_t pitch;                   // In units
  uint32_t first_row = 0;           // In units. Small sizes share their memory.
  uint32_t offset = 0;              // From the start of the memory
  bool smaller = false;             // In the memory of the smaller copies

  uint32_t columns() const { return width / block; }
  uint32_t count() const { return columns() * (height / block); }
  uint32_t GetOffset(uint32_t index) const {
    return offset + GetTiledOffset(index % columns(), index / columns() + first_row, pitch, unit_log2);
  }
};

inline std::vector<Level> GetLevels(uint32_t width, uint32_t height, uint32_t format, uint32_t pitch) {
  Level base{width, height, 4, 2, 1, (pitch + 31) & ~31u};
  if (format != kFormat8888) {
    base.unit = format == kFormatDXT1 ? 8 : 16;
    base.unit_log2 = format == kFormatDXT1 ? 3 : 4;
    base.block = 4;
    base.pitch = (pitch / 4 + 31) & ~31u;
  }
  std::vector<Level> levels = {base};
  if (format == kFormatDXT1) {
    // The sheet. Its copies from 256 x 8 on are too small to show anything.
    levels.push_back({1024, 32, 8, 3, 4, 256, 0, 0, true});
    levels.push_back({512, 16, 8, 3, 4, 128, 4, 65536, true});
  }
  return levels;
}

// Takes only the bytes of the picture, because the memory between them can belong to other pictures.
// Returns nothing when the picture does not fit in the memory.
inline std::vector<uint8_t> Gather(const Level& level, const uint8_t* memory, size_t size) {
  std::vector<uint8_t> out(size_t{level.count()} * level.unit);
  for (uint32_t i = 0; i < level.count(); ++i) {
    const uint32_t offset = level.GetOffset(i);
    if (offset + level.unit > size) return {};
    std::copy_n(memory + offset, level.unit, out.data() + size_t{i} * level.unit);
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

inline uint16_t PackColor(float v) {
  return static_cast<uint16_t>((static_cast<int>(v * 31 + 0.5f) << 11) |
                               (static_cast<int>(v * 63 + 0.5f) << 5) | static_cast<int>(v * 31 + 0.5f));
}

// The console keeps blocks in big endian 16 bit words.
template <size_t kSize>
void StoreBlock(const std::array<uint8_t, kSize>& bytes, uint8_t* out) {
  for (size_t i = 0; i < kSize; ++i) out[i] = bytes[i ^ 1];
}

// Packs 4 x 4 pixels. A pixel in this format is either there or not.
inline void PackDXT1(const std::array<Pixel, 16>& block, uint8_t* out) {
  float light = 0, dark = 1;
  bool holes = false;
  for (const Pixel& p : block) {
    if (p.a < 0.5f) {
      holes = true;
      continue;
    }
    light = std::max(light, p.r);
    dark = std::min(dark, p.r);
  }
  if (light < dark) light = dark = 0;
  // The order of the two colors tells whether a block can have holes: then it has one step between
  // them, and else two.
  const uint16_t c0 = PackColor(holes ? dark : light), c1 = PackColor(holes ? light : dark);
  uint32_t color = 0;
  for (size_t i = 0; i < 16; ++i) {
    const Pixel& p = block[i];
    uint32_t index = 0;
    if (holes) {
      if (p.a < 0.5f) {
        index = 3;
      } else if (c0 != c1) {
        const int step = std::clamp(static_cast<int>((p.r - dark) / (light - dark) * 2 + 0.5f), 0, 2);
        index = step == 0 ? 0 : step == 2 ? 1 : 2;
      }
    } else if (c0 != c1) {
      const int step = std::clamp(static_cast<int>((light - p.r) / (light - dark) * 3 + 0.5f), 0, 3);
      index = step == 0 ? 0 : step == 3 ? 1 : static_cast<uint32_t>(step) + 1;
    }
    color |= index << (2 * i);
  }
  std::array<uint8_t, 8> bytes = {static_cast<uint8_t>(c0), static_cast<uint8_t>(c0 >> 8),
                                  static_cast<uint8_t>(c1), static_cast<uint8_t>(c1 >> 8)};
  for (size_t i = 0; i < 4; ++i) bytes[4 + i] = static_cast<uint8_t>(color >> (8 * i));
  StoreBlock(bytes, out);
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
  const uint16_t c0 = PackColor(light), c1 = PackColor(dark);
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
  StoreBlock(bytes, out);
}

// The colors of a block, without its alpha.
inline void UnpackColors(const uint8_t* block, std::array<Pixel, 16>& pixels) {
  std::array<uint8_t, 8> bytes;
  for (size_t i = 0; i < 8; ++i) bytes[i] = block[8 + (i ^ 1)];
  const auto unpack = [](uint32_t c) {
    return Pixel{static_cast<float>(c >> 11) / 31, static_cast<float>(c >> 5 & 63) / 63, static_cast<float>(c & 31) / 31, 1};
  };
  const Pixel a = unpack(bytes[0] | bytes[1] << 8), b = unpack(bytes[2] | bytes[3] << 8);
  for (size_t i = 0; i < 16; ++i) {
    constexpr std::array<float, 4> kSteps = {0, 1, 1.0f / 3, 2.0f / 3};
    const float t = kSteps[bytes[4 + i / 4] >> (i % 4 * 2) & 3];
    pixels[i] = {a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, 1};
  }
}

// Packs 16 colors and leaves the alpha of the block as it is. Goes from the darkest color to the one that is
// farthest from it.
inline void PackColors(const std::array<Pixel, 16>& pixels, uint8_t* block) {
  const auto distance = [](const Pixel& a, const Pixel& b) {
    return (a.r - b.r) * (a.r - b.r) + 2 * (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b);
  };
  const auto light = [](const Pixel& p) { return p.r + 2 * p.g + p.b; };
  const Pixel dark = *std::ranges::min_element(pixels, {}, light);
  const Pixel far = *std::ranges::max_element(pixels, {}, [&](const Pixel& p) { return distance(p, dark); });
  const auto pack = [](const Pixel& p) {
    const auto level = [](float v, float most) { return static_cast<int>(std::clamp(v, 0.0f, 1.0f) * most + 0.5f); };
    return static_cast<uint16_t>(level(p.r, 31) << 11 | level(p.g, 63) << 5 | level(p.b, 31));
  };
  const uint16_t c0 = pack(far), c1 = pack(dark);
  std::array<uint8_t, 8> bytes = {static_cast<uint8_t>(c0), static_cast<uint8_t>(c0 >> 8), static_cast<uint8_t>(c1),
                                  static_cast<uint8_t>(c1 >> 8)};
  const float length = distance(far, dark);
  for (size_t i = 0; i < 16; ++i) {
    const Pixel& p = pixels[i];
    const float along = (far.r - p.r) * (far.r - dark.r) + 2 * (far.g - p.g) * (far.g - dark.g) + (far.b - p.b) * (far.b - dark.b);
    const int step = length > 0 ? std::clamp(static_cast<int>(along / length * 3 + 0.5f), 0, 3) : 0;
    bytes[4 + i / 4] |= static_cast<uint8_t>((step == 0 ? 0 : step == 3 ? 1 : step + 1) << (i % 4 * 2));
  }
  for (size_t i = 0; i < 8; ++i) block[8 + i] = bytes[i ^ 1];
}

// The same for the format where a pixel is either there or not.
inline void PackColorsDXT1(const std::array<Pixel, 16>& pixels, uint8_t* out) {
  std::array<Pixel, 16> solid = pixels;
  const auto there = std::ranges::find_if(pixels, [](const Pixel& p) { return p.a >= 0.5f; });
  const bool holes = std::ranges::any_of(pixels, [](const Pixel& p) { return p.a < 0.5f; });
  if (there != pixels.end())
    for (Pixel& p : solid)
      if (p.a < 0.5f) p = *there;
  std::array<uint8_t, 16> packed{};
  PackColors(solid, packed.data());
  std::array<uint8_t, 8> bytes;
  for (size_t i = 0; i < 8; ++i) bytes[i] = packed[8 + (i ^ 1)];
  const uint16_t c0 = static_cast<uint16_t>(bytes[0] | bytes[1] << 8), c1 = static_cast<uint16_t>(bytes[2] | bytes[3] << 8);
  // The order of the two colors tells whether a block can have holes.
  const bool swap = holes ? c0 > c1 : c0 < c1;
  if (swap) {
    std::swap(bytes[0], bytes[2]);
    std::swap(bytes[1], bytes[3]);
  }
  for (size_t i = 0; i < 16; ++i) {
    uint32_t index = bytes[4 + i / 4] >> (i % 4 * 2) & 3;
    // Of the two steps between, a block with holes only has the middle.
    if (c0 == c1) index = 0;
    else if (swap) index ^= 1;
    if (holes) index = pixels[i].a < 0.5f ? 3 : std::min(index, 2u);
    bytes[4 + i / 4] = static_cast<uint8_t>((bytes[4 + i / 4] & ~(3 << (i % 4 * 2))) | index << (i % 4 * 2));
  }
  StoreBlock(bytes, out);
}

// A page of the manual with the keys in place of its buttons.
inline std::vector<uint8_t> MakePage(const Picture& picture, const std::vector<uint8_t>& original, const Labels& labels) {
  std::vector<uint8_t> out = original;
  const uint32_t width = picture.width, columns = width / 4;
  std::vector<Pixel> page(size_t{width} * picture.height), keys(page.size());
  std::vector<bool> known(size_t{columns} * (picture.height / 4)), changed(known.size());
  const auto at = [&page, width](int x, int y) -> Pixel& { return page[static_cast<size_t>(y) * width + static_cast<size_t>(x)]; };
  const auto each_block = [&](const Area& area, const auto& use) {
    for (uint32_t y = static_cast<uint32_t>(area.top) / 4; y < static_cast<uint32_t>(area.bottom) / 4; ++y)
      for (uint32_t x = static_cast<uint32_t>(area.left) / 4; x < static_cast<uint32_t>(area.right) / 4; ++x) use(x, y);
  };
  const auto unpack = [&](uint32_t x, uint32_t y) {
    if (known[y * columns + x]) return;
    known[y * columns + x] = true;
    std::array<Pixel, 16> block;
    UnpackColors(original.data() + size_t{y * columns + x} * 16, block);
    for (size_t p = 0; p < 16; ++p) page[(y * 4 + p / 4) * width + x * 4 + p % 4] = block[p];
  };
  // Both keys of a pair are needed.
  std::vector<const Cell*> cells;
  for (const Cell& cell : picture.cells)
    if (std::ranges::none_of(picture.cells, [&](const Cell& other) {
          return other.place.left == cell.place.left && other.place.top == cell.place.top && labels[static_cast<size_t>(other.button)].empty();
        }))
      cells.push_back(&cell);

  constexpr int kStripesAt = 36, kStripes = 20, kRim = 2, kSide = 4;
  for (const Cell* cell : cells) {
    each_block(cell->clear, [&](uint32_t x, uint32_t y) { changed[y * columns + x] = true; });
    const int left = static_cast<int>(cell->place.left) - kRim, right = static_cast<int>(cell->place.right) + kRim;
    const int top = static_cast<int>(cell->place.top) - kRim, bottom = static_cast<int>(cell->place.bottom) + kRim;
    const auto down = [](int v) { return static_cast<float>(v & ~3); };
    const Area around = {down(left - kSide), down(top), down(right + kSide + 3), down(bottom + 3)};
    each_block(around, unpack);
    each_block({down(left), down(top), down(right + 3), down(bottom + 3)}, [&](uint32_t x, uint32_t y) { changed[y * columns + x] = true; });
    if (cell->ground == Ground::kStripes) each_block({kStripesAt & ~3, around.top, down(kStripesAt + kStripes + 3), around.bottom}, unpack);
  }
  for (const Cell* cell : cells) {
    each_block(cell->clear, unpack);
    const int left = static_cast<int>(cell->place.left) - kRim, right = static_cast<int>(cell->place.right) + kRim;
    for (int y = static_cast<int>(cell->place.top) - kRim; y < static_cast<int>(cell->place.bottom) + kRim; ++y) {
      Pixel before, after;
      for (int i = 1; i <= kSide; ++i) {
        const auto add = [](Pixel& sum, const Pixel& p) { sum = {sum.r + p.r / kSide, sum.g + p.g / kSide, sum.b + p.b / kSide, 1}; };
        add(before, at(left - i, y));
        add(after, at(right - 1 + i, y));
      }
      for (int x = left; x < right; ++x) {
        const float t = (static_cast<float>(x - left) + 0.5f) / static_cast<float>(right - left);
        at(x, y) = cell->ground == Ground::kStripes
                       ? at(kStripesAt + (x - kStripesAt) % kStripes, y)
                       : Pixel{before.r + (after.r - before.r) * t, before.g + (after.g - before.g) * t, before.b + (after.b - before.b) * t, 1};
      }
    }
  }
  for (const Cell* cell : cells) {
    DrawKey(*cell, labels[static_cast<size_t>(cell->button)], 1, width, keys, cell->key.bottom - cell->key.top > 30);
    for (int y = static_cast<int>(cell->clear.top); y < static_cast<int>(cell->clear.bottom); ++y) {
      for (int x = static_cast<int>(cell->clear.left); x < static_cast<int>(cell->clear.right); ++x) {
        const Pixel& key = keys[static_cast<size_t>(y) * width + static_cast<size_t>(x)];
        Pixel& to = at(x, y);
        const auto mix = [&](float from, float color) { return from + (color * cell->shade - from) * key.a; };
        to = {mix(to.r, key.r), mix(to.g, key.g), mix(to.b, key.b), 1};
      }
    }
  }
  for (uint32_t i = 0; i < changed.size(); ++i) {
    if (!changed[i]) continue;
    std::array<Pixel, 16> block;
    for (size_t p = 0; p < 16; ++p) block[p] = page[(i / columns * 4 + p / 4) * width + i % columns * 4 + p % 4];
    PackColors(block, out.data() + size_t{i} * 16);
  }
  return out;
}

// Returns the bytes of one size of the picture with the keys in place of the buttons. A button without
// a label stays.
inline std::vector<uint8_t> MakeLevel(const Picture& picture, const Level& level,
                                      const std::vector<uint8_t>& original, const Labels& labels) {
  if (picture.cells[0].ground != Ground::kNone) return MakePage(picture, original, labels);
  std::vector<uint8_t> out = original;
  std::vector<Pixel> pixels(size_t{level.width} * level.height);
  const float scale = static_cast<float>(level.width) / static_cast<float>(picture.width);
  for (const Cell& cell : picture.cells) {
    const std::string& label = labels[static_cast<size_t>(cell.button)];
    if (label.empty()) continue;
    // The sheet of the match has the icons over the receivers.
    DrawKey(cell, label, scale, level.width, pixels, picture.format == kFormatDXT1);
    const Area clear = Scale(cell.clear, scale);
    const auto units = [&level](float v) { return static_cast<uint32_t>(v) / level.block; };
    for (uint32_t y = units(clear.top); y < units(clear.bottom); ++y) {
      for (uint32_t x = units(clear.left); x < units(clear.right); ++x) {
        uint8_t* to = out.data() + size_t{y * level.columns() + x} * level.unit;
        const Pixel* from = pixels.data() + size_t{y * level.width + x} * level.block;
        if (level.block == 1) {
          to[0] = ToByte(from->a);
          to[1] = ToByte(from->r);
          to[2] = ToByte(from->g);
          to[3] = ToByte(from->b);
          continue;
        }
        std::array<Pixel, 16> block;
        for (size_t p = 0; p < 16; ++p) block[p] = from[p / 4 * level.width + p % 4];
        const bool colored = IsButton(label);
        if (level.unit == 8) {
          colored ? PackColorsDXT1(block, to) : PackDXT1(block, to);
        } else {
          PackDXT5(block, to);
          if (colored) PackColors(block, to);
        }
      }
    }
  }
  return out;
}

}  // namespace madden25::keys
