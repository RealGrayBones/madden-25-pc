#include "madden25_recomplauncher.h"

#include <cstdlib>
#include <memory>
#include <string_view>
#include <vector>

#include <rex/kernel/title_runtime.h>
#include <rex/logging/log_category.h>
#include <rex/xam/achievement_manager.h>

#include "recomplauncher_core.h"

namespace madden25 {
namespace {

std::unique_ptr<recomplauncher::Link> g_link;
rex::ScopeGuard g_listener;

}  // namespace

void StartRecompLauncher(rex::kernel::TitleRuntime& title) {
  const char* session = std::getenv("RL_SESSION");
  if (!session || g_link) return;
#ifdef _WIN32
  // Only ever a pipe of RecompLauncher on this PC.
  if (!std::string_view(session).starts_with(R"(\\.\pipe\RecompLauncher-)")) return;
#endif
  auto& manager = title.GetAchievementManager();
  std::vector<recomplauncher::Entry> entries;
  std::vector<uint32_t> earlier;
  for (const auto& achievement : manager.ListAchievements()) {
    entries.push_back({achievement.id, achievement.label, achievement.description, achievement.gamerscore});
    if (manager.IsUnlocked(achievement.id)) earlier.push_back(achievement.id);
  }
  REXLOG_INFO("RecompLauncher: {} achievements, {} unlocked before", entries.size(), earlier.size());
  g_link = std::make_unique<recomplauncher::Link>(session, entries, earlier);
  g_listener = manager.RegisterNotificationCallback(
      [](const rex::xam::AchievementEvent& event) { g_link->Unlock(event.achievement.id); });
}

void StopRecompLauncher() {
  g_listener = {};
  if (g_link) REXLOG_INFO("RecompLauncher: {}", g_link->WasConnected() ? "was connected" : "never connected");
  g_link.reset();
}

bool HasRecompLauncherMessage() { return g_link && g_link->IsQuiet(); }

}  // namespace madden25
