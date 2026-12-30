// The note at the bottom right after the start that says which key opens the F1 menu. It looks like the launcher. Knows
// only ImGui and the values below, so it can be tested without the game.
#pragma once

#include <imgui.h>

#include <algorithm>
#include <cmath>
#include <string>

namespace madden25::hint {

class View {
 public:
  // Seconds. The wait lets the window settle first.
  static constexpr float kWait = 1, kSlide = 0.35f, kStay = 6;

  // The launcher's letters for names, and the text font. Returns false once it is gone.
  bool Draw(const std::string& key, ImFont* letters, ImFont* text) {
    // A stop while the game loads must not use up the time that the player can read it.
    time_ += std::min(ImGui::GetIO().DeltaTime, 0.05f);
    const float at = time_ - kWait;
    if (at < 0) return true;
    if (at >= kSlide * 2 + kStay) return false;
    const float in = std::clamp(std::min(at, kSlide * 2 + kStay - at) / kSlide, 0.0f, 1.0f);
    const float shown = 1 - (1 - in) * (1 - in);
    if (!text) text = ImGui::GetFont();
    if (!letters) letters = text;

    // As in launcher\Controls.cs: the status card, and a key as in the line at the bottom.
    constexpr ImU32 kCard = IM_COL32(35, 39, 47, 255), kBar = IM_COL32(11, 13, 17, 255), kEdge = IM_COL32(12, 14, 18, 255),
                    kAccent = IM_COL32(247, 180, 19, 255), kInk = IM_COL32(21, 24, 30, 255), kCap = IM_COL32(233, 236, 241, 255),
                    kWhite = IM_COL32(255, 255, 255, 255), kDim = IM_COL32(205, 211, 221, 255);
    constexpr const char *kHead = "GAME SETTINGS", *kMore = "Graphics, controls and sound", *kBefore = "PRESS", *kAfter = "TO ACCESS SETTINGS";
    const ImVec2 screen = ImGui::GetIO().DisplaySize;
    const float s = std::max(0.6f, std::min(screen.x / 1920.0f, screen.y / 1080.0f));
    const auto width = [](ImFont* font, float size, const char* words) { return font->CalcTextSizeA(size, 10000, 0, words).x; };

    // The player can pick a key with a name that the launcher's letters do not have.
    const bool has = std::ranges::all_of(key, [&](char c) { return letters->IsGlyphInFont(static_cast<ImWchar>(static_cast<unsigned char>(c))); });
    ImFont* const cap_font = has ? letters : text;
    const float small = 16 * s, cap_size = 14 * s, gap = 8 * s;
    const float before = width(letters, small, kBefore), after = width(letters, small, kAfter);
    const float cap = std::max(width(cap_font, cap_size, key.c_str()) + 16 * s, 32 * s);
    const float line = before + gap + cap + gap + after;

    const ImVec2 size{std::max(360 * s, line + 32 * s), 122 * s};
    const ImVec2 from{std::round(screen.x - size.x), std::round(screen.y - size.y * shown)};
    const ImVec2 to{from.x + size.x, from.y + size.y};
    const float split = to.y - 38 * s;
    ImDrawList* list = ImGui::GetForegroundDrawList();
    list->AddRectFilled(from, to, kCard);

    // A route in chalk, as on the launcher's card
    list->PushClipRect(from, {to.x, split}, true);
    constexpr ImU32 kChalk = IM_COL32(255, 255, 255, 20);
    const ImVec2 run[] = {{to.x - 58 * s, from.y + 64 * s}, {to.x - 28 * s, from.y + 64 * s}, {to.x - 28 * s, from.y + 14 * s}};
    list->AddPolyline(run, 3, kChalk, 0, 6 * s);
    const ImVec2 head[] = {{to.x - 40 * s, from.y + 26 * s}, {to.x - 28 * s, from.y + 14 * s}, {to.x - 16 * s, from.y + 26 * s}};
    list->AddPolyline(head, 3, kChalk, 0, 6 * s);
    list->PopClipRect();

    DrawBall(*list, {from.x + 46 * s, from.y + 42 * s}, 27 * s, kAccent, kInk);
    const float left = from.x + 88 * s;
    list->AddText(letters, 23 * s, {left, from.y + 15 * s}, kAccent, kHead);
    list->AddText(text, 18 * s, {left, from.y + 43 * s}, kDim, kMore);

    list->AddRectFilled({from.x, split}, to, kBar);
    const float middle = (split + to.y) / 2;
    float x = from.x + (size.x - line) / 2;
    list->AddText(letters, small, {x, middle - small / 2}, kWhite, kBefore);
    x += before + gap;
    list->AddRectFilled({x, middle - 12 * s}, {x + cap, middle + 12 * s}, kCap, 4.5f * s);
    list->AddText(cap_font, cap_size, {x + (cap - width(cap_font, cap_size, key.c_str())) / 2, middle - cap_size / 2}, kInk, key.c_str());
    list->AddText(letters, small, {x + cap + gap, middle - small / 2}, kWhite, kAfter);
    list->AddRect(from, to, kEdge, 0, 0, 2 * s);
    return true;
  }

 private:
  // A football that points up to the right, r from the middle to a tip
  static void DrawBall(ImDrawList& list, const ImVec2& middle, float r, ImU32 color, ImU32 lines) {
    constexpr float kTurn = 0.7071f;
    const auto at = [&](float along, float across) {
      return ImVec2{middle.x + (along + across) * kTurn * r, middle.y + (across - along) * kTurn * r};
    };
    constexpr float kWide = 0.6f;
    list.PathLineTo(at(-1, 0));
    list.PathBezierCubicCurveTo(at(-0.55f, -kWide * 1.2f), at(0.55f, -kWide * 1.2f), at(1, 0), 24);
    list.PathBezierCubicCurveTo(at(0.55f, kWide * 1.2f), at(-0.55f, kWide * 1.2f), at(-1, 0), 24);
    list.PathFillConvex(color);
    const float thick = r * 0.09f;
    list.AddLine(at(-0.4f, 0), at(0.4f, 0), lines, thick);
    for (const float along : {-0.27f, -0.09f, 0.09f, 0.27f}) list.AddLine(at(along, -0.15f), at(along, 0.15f), lines, thick);
  }

  float time_ = 0;
};

}  // namespace madden25::hint
