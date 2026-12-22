#include "madden25_discord.h"

#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdlib>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <thread>

#include <rex/logging/log_category.h>
#include <rex/platform/perf.h>
#include <rex/settings_registry.h>

#include "discord_core.h"
#include "madden25_status.h"

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#else
#include <fcntl.h>
#include <sys/socket.h>
#include <sys/un.h>
#include <unistd.h>
#endif

namespace madden25 {
namespace {

// The number of the project's application at discord.com/developers. It is public, not a password.
constexpr const char* kApplicationId = "1584760513823248555";

class DiscordSettings final : public rex::SettingOwner {
 public:
  DiscordSettings() : SettingOwner("discord") {}
  REX_SETTING(bool, status, true, "Show the game as your status in Discord");
  REX_SETTING(std::string, application, kApplicationId, "The Discord application ID",
              rex::kInitOnly);
};

DiscordSettings& Settings() {
  static DiscordSettings settings;
  return settings;
}

// Discord's local connection. No call waits for an answer.
class Pipe {
 public:
  ~Pipe() { Close(); }

#ifdef _WIN32
  bool Open() {
    for (int i = 0; i < 10; ++i) {
      const std::string name = "\\\\.\\pipe\\discord-ipc-" + std::to_string(i);
      pipe_ = CreateFileA(name.c_str(), GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
      if (IsOpen()) return true;
    }
    return false;
  }
  bool IsOpen() const { return pipe_ != INVALID_HANDLE_VALUE; }
  void Close() {
    if (IsOpen()) CloseHandle(pipe_);
    pipe_ = INVALID_HANDLE_VALUE;
    input_.clear();
  }
  bool Write(const std::string& data) {
    DWORD sent = 0;
    return WriteFile(pipe_, data.data(), static_cast<DWORD>(data.size()), &sent, nullptr) &&
           sent == data.size();
  }

 private:
  bool Fill() {
    DWORD waiting = 0;
    if (!PeekNamedPipe(pipe_, nullptr, 0, nullptr, &waiting, nullptr)) return false;
    while (waiting > 0) {
      char data[4096];
      DWORD got = 0;
      if (!ReadFile(pipe_, data, waiting < sizeof(data) ? waiting : sizeof(data), &got, nullptr) || got == 0)
        return false;
      input_.append(data, got);
      waiting -= got;
    }
    return true;
  }
  HANDLE pipe_ = INVALID_HANDLE_VALUE;
#else
  bool Open() {
    const char* folder = std::getenv("XDG_RUNTIME_DIR");
    for (int i = 0; i < 10; ++i) {
      sockaddr_un address{};
      address.sun_family = AF_UNIX;
      const std::string name = std::string(folder ? folder : "/tmp") + "/discord-ipc-" + std::to_string(i);
      if (name.size() >= sizeof(address.sun_path)) return false;
      name.copy(address.sun_path, name.size());
      pipe_ = socket(AF_UNIX, SOCK_STREAM, 0);
      if (connect(pipe_, reinterpret_cast<sockaddr*>(&address), sizeof(address)) == 0) return true;
      Close();
    }
    return false;
  }
  bool IsOpen() const { return pipe_ >= 0; }
  void Close() {
    if (IsOpen()) close(pipe_);
    pipe_ = -1;
    input_.clear();
  }
  bool Write(const std::string& data) {
    return send(pipe_, data.data(), data.size(), MSG_NOSIGNAL) == static_cast<ssize_t>(data.size());
  }

 private:
  bool Fill() {
    char data[4096];
    for (;;) {
      const ssize_t got = recv(pipe_, data, sizeof(data), MSG_DONTWAIT);
      if (got == 0) return false;
      if (got < 0) return errno == EAGAIN || errno == EWOULDBLOCK;
      input_.append(data, static_cast<size_t>(got));
    }
  }
  int pipe_ = -1;
#endif

 public:
  struct Received {
    uint32_t opcode;
    std::string json;
  };

  // Takes the next complete message. Sets alive to false when the connection is gone.
  std::optional<Received> Read(bool& alive) {
    alive = Fill();
    if (input_.size() < 8) return {};
    const uint32_t size = discord::ReadNumber(input_.data() + 4);
    if (size > discord::kMaxMessage) {
      alive = false;
      return {};
    }
    if (input_.size() < 8 + size) return {};
    Received message{discord::ReadNumber(input_.data()), input_.substr(8, size)};
    input_.erase(0, 8 + size);
    return message;
  }

 private:
  std::string input_;
};

class Worker {
 public:
  Worker() : thread_([this] { Run(); }) {}

  ~Worker() {
    {
      std::lock_guard lock(mutex_);
      stop_ = true;
    }
    wake_.notify_all();
#ifdef _WIN32
    // A write waits when Discord hangs. This ends it, so the game can always close.
    while (!done_) {
      CancelSynchronousIo(static_cast<HANDLE>(thread_.native_handle()));
      std::this_thread::sleep_for(std::chrono::milliseconds(5));
    }
#endif
    thread_.join();
  }

 private:
  bool Wait() {
    std::unique_lock lock(mutex_);
    return !wake_.wait_for(lock, std::chrono::seconds(1), [this] { return stop_; });
  }

  void Run() {
    const int64_t started = std::chrono::duration_cast<std::chrono::seconds>(
                                std::chrono::system_clock::now().time_since_epoch())
                                .count();
#ifdef _WIN32
    const uint32_t process = GetCurrentProcessId();
#else
    const auto process = static_cast<uint32_t>(getpid());
#endif
    discord::Scene scene;
    Pipe pipe;
    discord::Text shown;
    bool ready = false;
    uint32_t nonce = 0;
    int next_try = 0;
    int next_update = 0;
    for (int second = 0; Wait(); ++second) {
      const auto counter = rex::platform::FindCounter("draw_calls");
      const bool in_game = scene.Add(counter ? rex::platform::GetSnapshotCounter(*counter) : 0);
      discord::Text text;
      if (Settings().status.Get()) {
        const auto game = GetGameStatus();
        text = game ? discord::Describe(*game) : discord::Text{in_game ? "In a game" : "In the menus", ""};
      }
      if (!pipe.IsOpen()) {
        if (text.first.empty() || second < next_try) continue;
        next_try = second + 15;
        if (!pipe.Open()) continue;  // Discord is not running.
        ready = false;
        shown = {};
        if (!pipe.Write(discord::Handshake(Settings().application.Get()))) pipe.Close();
        continue;
      }
      bool alive = true;
      while (auto message = pipe.Read(alive)) {
        if (message->opcode == discord::kPing) {
          alive = pipe.Write(discord::Message(discord::kPong, message->json));
        } else if (message->opcode == discord::kClose) {
          REXLOG_WARN("Discord: closed the connection, {}", message->json);
          alive = false;
          next_try = second + 300;
        } else if (message->json.find("\"evt\":\"READY\"") != std::string::npos) {
          REXLOG_INFO("Discord: connected");
          ready = true;
        } else if (message->json.find("\"evt\":\"ERROR\"") != std::string::npos) {
          REXLOG_WARN("Discord: {}", message->json);
        }
        if (!alive) break;
      }
      // Discord takes 5 updates in 20 seconds.
      if (alive && ready && text != shown && second >= next_update) {
        alive = pipe.Write(discord::Activity(text, started, process, ++nonce));
        shown = text;
        next_update = second + 5;
      }
      if (!alive) pipe.Close();
    }
    done_ = true;
  }

  std::mutex mutex_;
  std::condition_variable wake_;
  bool stop_ = false;
  std::atomic<bool> done_{false};
  std::thread thread_;
};

std::unique_ptr<Worker> g_worker;

}  // namespace

rex::Result<void> RegisterDiscordSettings(rex::SettingsRegistry& settings) {
  return settings.Register(Settings());
}

bool HasDiscordApp() { return !Settings().application.Get().empty(); }

void StartDiscord() {
  if (HasDiscordApp() && !g_worker) g_worker = std::make_unique<Worker>();
}

void StopDiscord() { g_worker.reset(); }

}  // namespace madden25
