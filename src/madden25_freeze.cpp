#include "madden25_freeze.h"

#include <atomic>
#include <chrono>
#include <condition_variable>
#include <filesystem>
#include <mutex>
#include <thread>

#include <rex/gpu/graphics_system.h>
#include <rex/logging/log_category.h>

#include "freeze_report.h"

namespace madden25 {
namespace {

using std::chrono::steady_clock;

class FreezeSettings final : public rex::SettingOwner {
 public:
  FreezeSettings() : SettingOwner("freeze") {}
  REX_SETTING(std::filesystem::path, report, "", "Write a report here when the game stops drawing", rex::kInitOnly);
};

FreezeSettings& Settings() {
  static FreezeSettings settings;
  return settings;
}

std::mutex g_mutex;
std::condition_variable g_wake;
bool g_stop = false;
std::thread g_thread;

#ifdef _WIN32
void WriteReport(const std::filesystem::path& path, uint64_t frames) {
  std::FILE* file = _wfopen(path.c_str(), L"ab");
  if (!file) return;
  std::fprintf(file, "The game has drawn nothing for 10 seconds, after %llu frames.\n",
               static_cast<unsigned long long>(frames));
  std::fflush(file);
  const std::vector<freeze::Stack> now = freeze::CollectStacks();
  std::this_thread::sleep_for(std::chrono::seconds(1));
  freeze::WriteStacks(file, now, freeze::CollectStacks());
  std::fclose(file);
}
#endif

void Watch(const std::filesystem::path& path) {
  constexpr int kSeconds = 10, kMostReports = 3;
  uint64_t last = 0;
  int reports = 0;
  bool reported = false;
  auto since = steady_clock::now();
  std::unique_lock lock(g_mutex);
  while (!g_wake.wait_for(lock, std::chrono::seconds(1), [] { return g_stop; })) {
    rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS();
    if (!graphics) continue;
    const uint64_t frames = graphics->GetFrameStats().frame_count;
    const auto now = steady_clock::now();
    if (frames != last) {
      if (reported) REXLOG_INFO("Freeze: the game draws again");
      last = frames;
      since = now;
      reported = false;
      continue;
    }
    // No frame yet means that the game is still starting.
    if (reported || last == 0 || reports == kMostReports || now - since < std::chrono::seconds(kSeconds)) continue;
    reported = true;
    ++reports;
    lock.unlock();
#ifdef _WIN32
    WriteReport(path, frames);
#endif
    REXLOG_WARN("Freeze: the game has drawn nothing for {} seconds, see {}", kSeconds, path.filename().string());
    lock.lock();
  }
}

}  // namespace

rex::Result<void> RegisterFreezeSettings(rex::SettingsRegistry& settings) { return settings.Register(Settings()); }

void StartFreezeReport() {
  const std::filesystem::path path = Settings().report.Get();
  if (path.empty() || g_thread.joinable()) return;
  g_stop = false;
  g_thread = std::thread(Watch, path);
}

void StopFreezeReport() {
  if (!g_thread.joinable()) return;
  {
    std::lock_guard lock(g_mutex);
    g_stop = true;
  }
  g_wake.notify_all();
  g_thread.join();
}

}  // namespace madden25
