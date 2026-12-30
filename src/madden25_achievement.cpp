#include "madden25_achievement.h"

#include <algorithm>
#include <atomic>
#include <iterator>
#include <string>
#include <thread>
#include <utility>
#include <vector>

#include <rex/kernel/title_runtime.h>
#include <rex/logging/log_category.h>
#include <rex/settings_registry.h>
#include <rex/xam/achievement_manager.h>

#include "madden25_recomplauncher.h"

#ifdef _WIN32
#include <windows.h>
#include <mmsystem.h>
#endif

namespace madden25 {
namespace {

rex::ScopeGuard g_listener;

#ifdef _WIN32
// Made for this project. It is not from the game, Xbox or Steam.
#pragma clang diagnostic push
#pragma clang diagnostic ignored "-Wpragmas"
#pragma clang diagnostic ignored "-Wunknown-warning-option"
#pragma clang diagnostic ignored "-Wc23-extensions"
constexpr unsigned char kSound[] = {
#embed "achievement.wav"
};
#pragma clang diagnostic pop

bool IsOn(rex::SettingsRegistry& settings, const char* name) {
  const auto found = settings.Find(name);
  return found && (*found)->GetText() == "true";
}

bool IsInFront() {
  DWORD process = 0;
  GetWindowThreadProcessId(GetForegroundWindow(), &process);
  return process == GetCurrentProcessId();
}

void Play() {
  // Not linked, so that a missing library in someone's build tools cannot stop the build.
  using PlaySoundType = BOOL(WINAPI*)(LPCWSTR, HMODULE, DWORD);
  static const HMODULE library = LoadLibraryExW(L"winmm.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
  static const auto play =
      library ? reinterpret_cast<PlaySoundType>(reinterpret_cast<void*>(GetProcAddress(library, "PlaySoundW"))) : nullptr;
  if (!play || !play(reinterpret_cast<LPCWSTR>(kSound), nullptr, SND_MEMORY | SND_SYNC | SND_NODEFAULT))
    REXLOG_WARN("The achievement sound did not play");
}
#endif

// The same as $Unavailable in tools\common.ps1, which says why.
constexpr uint32_t kUnavailable[] = {147, 176, 177, 180, 181, 188, 198, 202, 203, 205,
                                     206, 207, 208, 213, 214, 215, 224, 228, 229, 230};

}  // namespace

void RemoveUnavailableAchievements(rex::kernel::TitleRuntime& title) {
  auto& manager = title.GetAchievementManager();
  auto list = manager.ListAchievements();
  std::erase_if(list, [](const auto& achievement) {
    return std::ranges::find(kUnavailable, achievement.id) != std::end(kUnavailable);
  });
  manager.ReplaceAchievements(std::move(list));
}

void StartAchievementSound([[maybe_unused]] rex::kernel::TitleRuntime& title,
                           [[maybe_unused]] rex::SettingsRegistry& settings) {
#ifdef _WIN32
  g_listener = title.GetAchievementManager().RegisterNotificationCallback([&settings](const rex::xam::AchievementEvent&) {
    if (!IsOn(settings, "madden25.achievement_sound") || IsOn(settings, "apu.mute")) return;
    if (IsOn(settings, "apu.mute_unfocused") && !IsInFront()) return;
    if (HasRecompLauncherMessage()) return;
    // Several can unlock at once. One sound is enough then.
    static std::atomic<bool> playing{false};
    if (playing.exchange(true)) return;
    // The game waits for this function, and opening the sound device can take a moment.
    std::thread([] {
      Play();
      playing = false;
    }).detach();
  });
#endif
}

void StopAchievementSound() { g_listener = {}; }

}  // namespace madden25
