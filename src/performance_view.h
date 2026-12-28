// The details of the frame rate: a graph, the slowest frames and what holds the game back. Knows only ImGui
// and the numbers it gets, so it can be tested without the game.
#pragma once

#include <imgui.h>

#include <algorithm>
#include <array>
#include <cstdio>
#include <functional>
#include <vector>

namespace madden25::performance {

// Times are in microseconds.
struct Frame {
  int time = 0;
  int waited = 0;  // For the graphics card
};

enum class Limit { kNone, kGraphics, kProcessor };

struct Summary {
  double fps = 0;
  double low = 0;  // Of the slowest hundredth of the frames
  Limit limit = Limit::kNone;
};

class History {
 public:
  static constexpr size_t kSize = 1200;  // 10 seconds at 120

  void Add(const Frame& frame) {
    // A loading screen can stop the frames for a long time, and says nothing about the game.
    if (frame.time <= 0 || frame.time > 1000000) return;
    frames_[next_] = frame;
    next_ = (next_ + 1) % kSize;
    count_ = std::min(count_ + 1, kSize);
  }

  size_t count() const { return count_; }
  // 0 is the newest.
  const Frame& Get(size_t back) const { return frames_[(next_ + kSize - 1 - back) % kSize]; }

  // The frame rate is of the last second, and the slowest frames are of all that it keeps.
  Summary Summarize(double target) const {
    Summary out;
    if (count_ < 30) return out;
    double time = 0, waited = 0;
    size_t used = 0;
    for (; used < count_ && time < 1e6; ++used) {
      time += Get(used).time;
      waited += Get(used).waited;
    }
    out.fps = used * 1e6 / time;
    std::vector<int> times;
    for (size_t i = 0; i < count_; ++i) times.push_back(Get(i).time);
    const size_t slow = std::max<size_t>(1, count_ / 100);
    std::nth_element(times.begin(), times.begin() + static_cast<ptrdiff_t>(slow - 1), times.end(), std::greater<>());
    double sum = 0;
    for (size_t i = 0; i < slow; ++i) sum += times[i];
    out.low = slow * 1e6 / sum;
    // In recorded games, frames that were late for the graphics card waited more than a third of their time for
    // it, and the others less than a tenth.
    if (out.fps < target * 0.96) out.limit = waited > time * 0.15 ? Limit::kGraphics : Limit::kProcessor;
    return out;
  }

 private:
  std::array<Frame, kSize> frames_{};
  size_t next_ = 0, count_ = 0;
};

class View {
 public:
  void Draw(const History& history, double target, ImFont* text, ImFont* bold) {
    const ImVec2 screen = ImGui::GetIO().DisplaySize;
    // The text stays readable while the numbers change with every frame.
    const double now = ImGui::GetTime();
    if (now - updated_ > 0.5 || updated_ == 0) {
      updated_ = now;
      summary_ = history.Summarize(target);
    }
    const float s = std::max(0.6f, screen.y / 1080.0f);
    const ImVec2 at{16 * s, 12 * s}, size{330 * s, 148 * s};
    ImDrawList* list = ImGui::GetForegroundDrawList();
    list->AddRectFilled(at, {at.x + size.x, at.y + size.y}, IM_COL32(9, 12, 18, 205), 8 * s);

    constexpr ImU32 kAccent = IM_COL32(255, 196, 46, 255), kText = IM_COL32(245, 247, 250, 255), kDim = IM_COL32(170, 179, 194, 255);
    char line[96];
    std::snprintf(line, sizeof(line), "%.0f FPS", summary_.fps);
    list->AddText(bold, 28 * s, {at.x + 14 * s, at.y + 6 * s}, kAccent, line);
    std::snprintf(line, sizeof(line), "Slowest 1%%: %.0f FPS", summary_.low);
    list->AddText(text, 17 * s, {at.x + 150 * s, at.y + 14 * s}, kText, line);

    // One bar for each frame, as high as two frames of the chosen rate.
    const float left = at.x + 14 * s, width = size.x - 28 * s, top = at.y + 44 * s, bottom = at.y + 112 * s;
    const double wanted = 1e6 / target;
    const auto to_y = [&](double time) { return bottom - static_cast<float>(std::min(time / wanted / 2, 1.0)) * (bottom - top); };
    constexpr size_t kBars = 150;
    const float step = width / kBars;
    for (size_t i = 0; i < std::min(kBars, history.count()); ++i) {
      const int time = history.Get(i).time;
      const float x = left + width - (i + 1) * step;
      list->AddRectFilled({x, to_y(time)}, {x + step, bottom},
                          time > wanted * 1.5 ? IM_COL32(226, 84, 62, 255) : time > wanted * 1.1 ? kAccent : IM_COL32(86, 176, 120, 255));
    }
    list->AddLine({left, to_y(wanted)}, {left + width, to_y(wanted)}, IM_COL32(255, 255, 255, 110));

    const char* limit = history.count() < 30                 ? "Measuring..."
                        : summary_.limit == Limit::kGraphics  ? "Held back by the graphics card"
                        : summary_.limit == Limit::kProcessor ? "Held back by the processor"
                                                              : "Keeps up with your frame rate";
    list->AddText(text, 17 * s, {left, at.y + 119 * s}, summary_.limit == Limit::kNone ? kDim : kText, limit);
  }

 private:
  Summary summary_;
  double updated_ = 0;
};

}  // namespace madden25::performance
