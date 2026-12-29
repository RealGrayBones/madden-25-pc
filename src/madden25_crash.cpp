#include "madden25_crash.h"

#include <atomic>
#include <chrono>
#include <csignal>
#include <cstdlib>
#include <filesystem>
#include <stdexcept>
#include <string>
#include <utility>

#include <rex/logging/log_category.h>
#include <rex/ppc/hook.h>
#include <rex/settings_registry.h>

#include "crash_snapshot.h"
#include "madden25_freeze.h"

namespace madden25 {
namespace {

using std::chrono::steady_clock;

class CrashSettings final : public rex::SettingOwner {
 public:
  CrashSettings() : SettingOwner("crash") {}
  REX_SETTING(std::string, test, "", "Crash on purpose to test the report: access, abort or throw", rex::kInitOnly);
  REX_SETTING(f64, test_seconds, 20.0, "When to do that, in seconds after the game's first step", rex::kInitOnly);
};

CrashSettings& Settings() {
  static CrashSettings settings;
  return settings;
}

// Zero while all is well.
std::atomic<uint32_t> g_crashed_thread{0};

#ifdef _WIN32

// The game's code and tables, from its executable.
constexpr u32 kImageStart = 0x82000000, kCodeEnd = 0x8433A114;

LPTOP_LEVEL_EXCEPTION_FILTER g_engine_filter = nullptr;
void(__cdecl* g_engine_abort)(int) = SIG_DFL;
bool g_show_message = false;
crash::Request g_request;
// Made at the start, because little can be relied on after a crash.
std::wstring g_message, g_message_without_snapshot, g_open_folder;

void MakeMessages() {
  std::error_code error;
  const std::filesystem::path report = GetFreezeReportPath();
  const std::filesystem::path run = report.empty() ? report : std::filesystem::absolute(report, error).parent_path();
  const std::filesystem::path root = run.parent_path().parent_path();
  std::wstring start = L"Sorry, Madden 25 has crashed. Anything since your last save is lost.\n\n";
  if (run.empty() || !std::filesystem::exists(root / L"Madden 25.exe", error)) {
    start += L"The log file has the details.";
    if (!run.empty()) start += L" It is in:\n" + run.wstring();
    g_message = g_message_without_snapshot = start;
    return;
  }
  if (const std::wstring path = (run / L"crash.dmp").wstring(); path.size() < std::size(g_request.path))
    path.copy(g_request.path, path.size());
  start += L"You can help us fix it:\n\n"
           L"1. Start \"Madden 25.exe\" in the game's folder, if its window does not open by itself:\n" +
           root.wstring() +
           L"\n2. Press \"Report a problem\" under \"Game files\". It makes a zip and shows you where it is.\n"
           L"3. Send us the zip and say what you were doing. Attach it to a new issue at "
           L"github.com/RealGrayBones/madden-25-pc/issues or post it in our Discord, discord.gg/C85HmfAYMU\n\n";
  const std::wstring end = L"Nothing is sent by itself, and everyone can read what you post there.\n\nOpen the game's folder now?";
  g_message = start +
              L"The zip has logs, your settings, your PC's hardware and a small snapshot of the game's memory from the "
              L"moment of the crash. The snapshot can hold names, such as your player's. " + end;
  g_message_without_snapshot = start + L"The zip has logs, your settings and your PC's hardware. " + end;
  g_open_folder = L"explorer.exe /select,\"" + (root / L"Madden 25.exe").wstring() + L"\"";
}

// A crash often breaks other threads too. Only the first may go on, because the end of another one would end the
// program while the snapshot is written or the message is open.
void KeepFirstThread() {
  uint32_t first = 0;
  if (!g_crashed_thread.compare_exchange_strong(first, GetCurrentThreadId()) && first != GetCurrentThreadId())
    Sleep(INFINITE);
}

// The engine has written its report to the log.
void OnCrash(EXCEPTION_POINTERS* exception) {
  static bool done = false;
  if (std::exchange(done, true)) return;
  g_request.thread = GetCurrentThreadId();
  g_request.exception = exception;
  if (const auto game = rex::ppc::GetBoundThread(); game.ctx) {
    g_request.registers = reinterpret_cast<uint64_t>(game.ctx);
    g_request.registers_size = sizeof(*game.ctx);
    g_request.stack = game.ctx->r1.u32;
    g_request.base = reinterpret_cast<uint64_t>(game.base);
    g_request.skip_from = kImageStart;
    g_request.skip_to = kCodeEnd;
  }
  const bool saved = crash::Save(g_request);
  if (!g_show_message) return;
  const std::wstring& message = saved ? g_message : g_message_without_snapshot;
  const bool can_open = !g_open_folder.empty();
  const int answer = MessageBoxW(nullptr, message.c_str(), L"Madden 25 PC",
                                 MB_ICONERROR | MB_TOPMOST | MB_SETFOREGROUND | (can_open ? MB_YESNO : MB_OK));
  if (answer != IDYES) return;
  static STARTUPINFOW startup;
  startup.cb = sizeof(startup);
  PROCESS_INFORMATION explorer{};
  if (!CreateProcessW(nullptr, g_open_folder.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &startup, &explorer))
    return;
  CloseHandle(explorer.hThread);
  CloseHandle(explorer.hProcess);
}

LONG WINAPI OnException(EXCEPTION_POINTERS* exception) {
  KeepFirstThread();
  // A C++ exception does not come back from here. It ends in abort, below.
  const LONG result = g_engine_filter ? g_engine_filter(exception) : EXCEPTION_CONTINUE_SEARCH;
  OnCrash(exception);
  return result;
}

void __cdecl OnAbort(int signal) {
  // Windows takes the handler away each time it is used.
  std::signal(SIGABRT, OnAbort);
  KeepFirstThread();
  if (g_engine_abort != SIG_DFL && g_engine_abort != SIG_IGN) g_engine_abort(signal);
  static CONTEXT context;
  static EXCEPTION_RECORD record;
  static EXCEPTION_POINTERS pointers{&record, &context};
  // A second abort on this thread must not change what the first one saved.
  if (!record.ExceptionCode) {
    RtlCaptureContext(&context);
    record.ExceptionCode = 0x40000015;  // STATUS_FATAL_APP_EXIT
    record.ExceptionFlags = EXCEPTION_NONCONTINUABLE;
    record.ExceptionAddress = reinterpret_cast<void*>(context.Rip);
  }
  OnCrash(&pointers);
}

// When the program was only started to save the snapshot of another one that crashed, it ends here.
[[maybe_unused]] const bool g_normal_start = (crash::RunHelper(), true);

#endif

}  // namespace

rex::Result<void> RegisterCrashSettings(rex::SettingsRegistry& settings) { return settings.Register(Settings()); }

bool HasCrashed() { return g_crashed_thread != 0; }

void InstallCrashHelp([[maybe_unused]] bool show_message) {
#ifdef _WIN32
  static bool installed = false;
  if (std::exchange(installed, true)) return;
  g_show_message = show_message;
  MakeMessages();
  g_engine_filter = SetUnhandledExceptionFilter(OnException);
  g_engine_abort = std::signal(SIGABRT, OnAbort);
  if (g_engine_abort == SIG_ERR) g_engine_abort = SIG_DFL;
#endif
}

void CrashIfTesting() {
  static const std::string kind = Settings().test.Get();
  if (kind.empty()) return;
  static const auto start = steady_clock::now();
  if (std::chrono::duration<double>(steady_clock::now() - start).count() < Settings().test_seconds.Get()) return;
  REXLOG_WARN("Crash: on purpose, because crash.test is '{}'", kind);
  if (kind == "abort") std::abort();
  if (kind == "throw") throw std::runtime_error("crash.test");
  *reinterpret_cast<volatile int*>(16) = 0;
}

}  // namespace madden25
