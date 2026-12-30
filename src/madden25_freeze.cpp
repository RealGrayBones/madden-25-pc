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
#include "madden25_crash.h"

namespace madden25 {
namespace {

using std::chrono::steady_clock;

class FreezeSettings final : public rex::SettingOwner {
 public:
  FreezeSettings() : SettingOwner("freeze") {}
  REX_SETTING(std::filesystem::path, report, "", "Write a report here when the game stops drawing", rex::kInitOnly);
  REX_SETTING(std::filesystem::path, profile, "", "Write here where the program spends its time", rex::kInitOnly);
};

FreezeSettings& Settings() {
  static FreezeSettings settings;
  return settings;
}

std::mutex g_mutex;
std::condition_variable g_wake;
bool g_stop = false;
std::thread g_thread;
std::thread g_profile_thread;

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

void Watch([[maybe_unused]] const std::filesystem::path& path) {
  constexpr int kSeconds = 10, kMostReports = 3;
  uint64_t last = 0;
  int reports = 0;
  bool reported = false;
  auto since = steady_clock::now();
  std::unique_lock lock(g_mutex);
  while (!g_wake.wait_for(lock, std::chrono::seconds(1), [] { return g_stop; })) {
    rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS();
    if (!graphics || HasCrashed()) continue;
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
    REXLOG_WARN("Freeze: the game has drawn nothing for {} seconds, see {}", kSeconds, path.filename().string());
#else
    REXLOG_WARN("Freeze: the game has drawn nothing for {} seconds, after {} frames", kSeconds, frames);
#endif
    lock.lock();
  }
}

#ifdef _WIN32
// One part of the file for each 15 seconds, so that menus and plays can be told apart. Looks at the
// threads 40 times a second.
void Measure(const std::filesystem::path& path) {
  std::FILE* file = _wfopen(path.c_str(), L"wb");
  if (!file) return;
  freeze::StartNames();
  freeze::Profile profile;
  std::unique_lock lock(g_mutex);
  const auto start = steady_clock::now();
  while (!g_stop) {
    lock.unlock();
    profile.Begin();
    const auto part = steady_clock::now();
    lock.lock();
    while (!g_wake.wait_for(lock, std::chrono::milliseconds(25), [] { return g_stop; }) &&
           steady_clock::now() - part < std::chrono::seconds(15)) {
      lock.unlock();
      profile.Sample();
      lock.lock();
    }
    lock.unlock();
    rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS();
    std::fprintf(file, "\n\n%lld seconds after the start, frame %llu",
                 static_cast<long long>(std::chrono::duration_cast<std::chrono::seconds>(part - start).count()),
                 static_cast<unsigned long long>(graphics ? graphics->GetFrameStats().frame_count : 0));
    profile.Write(file);
    lock.lock();
  }
  std::fclose(file);
}
#endif

}  // namespace

rex::Result<void> RegisterFreezeSettings(rex::SettingsRegistry& settings) { return settings.Register(Settings()); }

std::filesystem::path GetFreezeReportPath() { return Settings().report.Get(); }

void StartFreezeReport() {
  if (g_thread.joinable() || g_profile_thread.joinable()) return;
  g_stop = false;
#ifdef _WIN32
  // Both use the names of functions, which only one thread may do at a time.
  if (const std::filesystem::path path = Settings().profile.Get(); !path.empty()) {
    g_profile_thread = std::thread(Measure, path);
    return;
  }
#endif
  if (const std::filesystem::path path = Settings().report.Get(); !path.empty()) g_thread = std::thread(Watch, path);
}

void StopFreezeReport() {
  if (!g_thread.joinable() && !g_profile_thread.joinable()) return;
  {
    std::lock_guard lock(g_mutex);
    g_stop = true;
  }
  g_wake.notify_all();
  if (g_thread.joinable()) g_thread.join();
  if (g_profile_thread.joinable()) g_profile_thread.join();
}

}  // namespace madden25
