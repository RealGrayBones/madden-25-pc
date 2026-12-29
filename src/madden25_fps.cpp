#include "madden25_fps.h"

#include <bit>
#include <cstring>
#include <chrono>
#include <map>
#include <mutex>

#include <rex/logging/log_category.h>
#include <rex/ppc/hook.h>
#include <rex/settings_registry.h>

#include "generated/default/madden25_funcs.h"
#include "madden25_crash.h"

namespace madden25 {
namespace {

using std::chrono::steady_clock;

class FpsSettings final : public rex::SettingOwner {
 public:
  FpsSettings() : SettingOwner("fps") {}
  REX_SETTING(f64, rate, 0.0, "Pictures per second the game draws, 0 for its own 65. Above 60 is experimental, expect bugs", rex::Range{0.0, 480.0});
  REX_SETTING(f64, steps, 0.0, "Steps per second the game plays, 0 for its own 60", rex::Range{0.0, 480.0});
  REX_SETTING(bool, log, false, "Write how fast the game's clocks run to the log");
};

FpsSettings& Settings() {
  static FpsSettings settings;
  return settings;
}

// The game (60 per second), its picture (65) and two others (60 and 30) each run in a thread with a clock like
// this. 0x82550950 sleeps until the next
// step is due, and 0x824FBFE8 then sets how much time the step gets. Times are in nanoseconds.
constexpr u32 kKind = 44;      // 0: each step gets the period, 1: the time that passed, 2: that, up to a limit
constexpr u32 kPeriod = 64;    // Between two steps
constexpr u32 kLimit = 80;     // The most time for one step
constexpr u32 kEarly = 96;     // How much sooner than the period the next step can start
constexpr u32 kStep = 104;     // What the last step got

struct Clock {
  u64 period = 0;   // The game's own
  u64 written = 0;  // Ours, 0 when the game's own is in place
  u32 kind = ~0u;
  u32 steps = 0;
  double game_time = 0;
  steady_clock::time_point since{};
};

std::mutex g_mutex;
std::map<u32, Clock> g_clocks;

template <typename T>
T Load(const u8* at) {
  T value;
  __builtin_memcpy(&value, at, sizeof(value));
  return std::byteswap(value);
}

void Store(u8* at, u64 value) {
  value = std::byteswap(value);
  __builtin_memcpy(at, &value, sizeof(value));
}

// Before the game asks how long it has to wait
void OnWait(u32 address, u8* clock) {
  const f64 rate = Settings().rate.Get();
  const f64 steps = Settings().steps.Get();
  const bool log = Settings().log.Get();
  if (rate <= 0 && steps <= 0 && !log) return;
  std::lock_guard lock(g_mutex);
  Clock& known = g_clocks[address];
  const u64 period = Load<u64>(clock + kPeriod);
  // The game can change the period, for example for a film.
  bool changed = false;
  if (known.written == 0 || period != known.written) {
    changed = known.period != period;
    known.period = period;
    known.written = 0;
  }
  f64 ours = 0;
  if (known.period > 15'000'000 && known.period < 15'800'000) ours = rate;
  if (known.period > 16'000'000 && known.period < 17'500'000) ours = steps;
  const u64 wanted = ours > 0 ? static_cast<u64>(1e9 / ours) : known.period;
  if (wanted != period) {
    Store(clock + kPeriod, wanted);
    if (Load<u64>(clock + kEarly) > wanted) Store(clock + kEarly, wanted);
    known.written = wanted == known.period ? 0 : wanted;
  }
  const u32 kind = Load<u32>(clock + kKind);
  if (log && (changed || kind != known.kind))
    REXLOG_INFO("Clock {:08X}: kind {}, period {} ns, limit {} ns, early {} ns, now {} ns", address, kind,
                known.period, Load<u64>(clock + kLimit), Load<u64>(clock + kEarly), wanted);
  known.kind = kind;
}

// After a step
void OnStep(u32 address, const u8* clock) {
  if (!Settings().log.Get()) return;
  std::lock_guard lock(g_mutex);
  Clock& known = g_clocks[address];
  const auto now = steady_clock::now();
  if (known.since == steady_clock::time_point{}) known.since = now;
  ++known.steps;
  known.game_time += static_cast<double>(Load<u64>(clock + kStep)) / 1e9;
  const double seconds = std::chrono::duration<double>(now - known.since).count();
  if (seconds < 5) return;
  // 1.00 is normal speed
  REXLOG_INFO("Clock {:08X}: {:.1f} steps per second, speed {:.3f}, period {} ns, early {} ns", address,
              known.steps / seconds, known.game_time / seconds, Load<u64>(clock + kPeriod),
              Load<u64>(clock + kEarly));
  known.since = now;
  known.steps = 0;
  known.game_time = 0;
}

}  // namespace

rex::Result<void> RegisterFpsSettings(rex::SettingsRegistry& settings) { return settings.Register(Settings()); }

}  // namespace madden25

REX_EXTERN(__imp__sub_82504020);
REX_EXTERN(__imp__sub_825437B0);

// How long until the next step. r3 = the clock
REX_HOOK_RAW(sub_82504020) {
  madden25::OnWait(ctx.r3.u32, reinterpret_cast<u8*>(REX_RAW_ADDR(ctx.r3.u32)));
  __imp__sub_82504020(ctx, base);
}

// Counts a step after it is done. r3 = the clock
REX_HOOK_RAW(sub_825437B0) {
  madden25::CrashIfTesting();
  const u32 clock = ctx.r3.u32;
  __imp__sub_825437B0(ctx, base);
  madden25::OnStep(clock, reinterpret_cast<const u8*>(REX_RAW_ADDR(clock)));
}
