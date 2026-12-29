// Tells RecompLauncher about the game's achievements. This part needs no SDK. The messages are from docs/SPEC.md in
// github.com/elripalda/RecompAchievements: one JSON object on each line, over a pipe that RecompLauncher names in
// the environment variable RL_SESSION. The code is our own.
#pragma once

#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <deque>
#include <mutex>
#include <string>
#include <string_view>
#include <thread>
#include <utility>
#include <vector>

#include "discord_core.h"

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#else
#include <cerrno>
#include <sys/socket.h>
#include <sys/un.h>
#include <unistd.h>
#endif

namespace madden25::recomplauncher {

struct Entry {
  uint32_t id = 0;
  std::string title;
  std::string description;
  uint32_t gamerscore = 0;
};

inline std::string Hello() { return "{\"t\":\"hello\",\"sdk\":1,\"console\":\"x360\",\"memory\":false}\n"; }

// RecompLauncher cannot read the names from the disc by itself.
inline std::string NativeList(const std::vector<Entry>& entries) {
  std::string json = "{\"t\":\"native_list\",\"achievements\":[";
  for (const Entry& entry : entries) {
    if (json.back() != '[') json += ',';
    json += "{\"id\":" + std::to_string(entry.id) + ",\"title\":" + discord::Quote(entry.title) +
            ",\"description\":" + discord::Quote(entry.description) +
            ",\"gamerscore\":" + std::to_string(entry.gamerscore) + "}";
  }
  return json + "]}\n";
}

// Earlier: the player had it before this start. RecompLauncher keeps those out of its leaderboards.
inline std::string Unlocked(uint32_t id, bool earlier) {
  return "{\"t\":\"native\",\"id\":" + std::to_string(id) + (earlier ? ",\"earlier\":true}\n" : "}\n");
}

class Pipe {
 public:
  ~Pipe() { Close(); }

#ifdef _WIN32
  bool Open(const std::string& name) {
    pipe_ = CreateFileA(name.c_str(), GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
    if (!IsOpen()) return false;
    // A write that waits could wait for RecompLauncher while that waits for us to read.
    DWORD mode = PIPE_READMODE_BYTE | PIPE_NOWAIT;
    if (SetNamedPipeHandleState(pipe_, &mode, nullptr, nullptr)) return true;
    Close();
    return false;
  }
  bool IsOpen() const { return pipe_ != INVALID_HANDLE_VALUE; }
  void Close() {
    if (IsOpen()) CloseHandle(pipe_);
    pipe_ = INVALID_HANDLE_VALUE;
  }
  // Sends what fits now, and takes it off data. Does not wait. False when the connection is gone.
  bool Write(std::string_view& data) {
    DWORD sent = 0;
    if (!WriteFile(pipe_, data.data(), static_cast<DWORD>(data.size()), &sent, nullptr)) return false;
    data.remove_prefix(sent);
    return true;
  }
  // Adds what has arrived. Does not wait. False when the connection is gone.
  bool Read(std::string& input) {
    DWORD waiting = 0;
    if (!PeekNamedPipe(pipe_, nullptr, 0, nullptr, &waiting, nullptr)) return false;
    while (waiting > 0) {
      char data[4096];
      DWORD got = 0;
      if (!ReadFile(pipe_, data, waiting < sizeof(data) ? waiting : sizeof(data), &got, nullptr) || got == 0) return false;
      input.append(data, got);
      waiting -= got;
    }
    return true;
  }

 private:
  HANDLE pipe_ = INVALID_HANDLE_VALUE;
#else
  bool Open(const std::string& name) {
    sockaddr_un address{};
    address.sun_family = AF_UNIX;
    if (name.size() >= sizeof(address.sun_path)) return false;
    name.copy(address.sun_path, name.size());
    pipe_ = socket(AF_UNIX, SOCK_STREAM, 0);
    if (connect(pipe_, reinterpret_cast<sockaddr*>(&address), sizeof(address)) == 0) return true;
    Close();
    return false;
  }
  bool IsOpen() const { return pipe_ >= 0; }
  void Close() {
    if (IsOpen()) close(pipe_);
    pipe_ = -1;
  }
  bool Write(std::string_view& data) {
    const ssize_t sent = send(pipe_, data.data(), data.size(), MSG_NOSIGNAL | MSG_DONTWAIT);
    if (sent < 0) return errno == EAGAIN || errno == EWOULDBLOCK;
    data.remove_prefix(static_cast<size_t>(sent));
    return true;
  }
  bool Read(std::string& input) {
    char data[4096];
    for (;;) {
      const ssize_t got = recv(pipe_, data, sizeof(data), MSG_DONTWAIT);
      if (got == 0) return false;
      if (got < 0) return errno == EAGAIN || errno == EWOULDBLOCK;
      input.append(data, static_cast<size_t>(got));
    }
  }

 private:
  int pipe_ = -1;
#endif
};

// Sends from a thread of its own, so the game never waits for RecompLauncher.
class Link {
 public:
  Link(std::string session, const std::vector<Entry>& entries, const std::vector<uint32_t>& earlier)
      : session_(std::move(session)), start_(Hello() + NativeList(entries)) {
    for (const uint32_t id : earlier) lines_.push_back(Unlocked(id, true));
    thread_ = std::thread([this] { Run(); });
  }

  ~Link() {
    {
      std::lock_guard lock(mutex_);
      stop_ = true;
    }
    wake_.notify_all();
    thread_.join();
  }

  void Unlock(uint32_t id) {
    {
      std::lock_guard lock(mutex_);
      lines_.push_back(Unlocked(id, false));
    }
    wake_.notify_all();
  }

  // RecompLauncher shows its own message and plays its own sound.
  bool IsQuiet() const { return quiet_; }
  bool WasConnected() const { return connected_; }

 private:
  void Run() {
    using Clock = std::chrono::steady_clock;
    Pipe pipe;
    std::string input;
    std::string line;       // being sent now
    std::string_view rest;  // the part of it that is still to go
    bool greeting = false;  // line is start_, and not from lines_
    Clock::time_point next_try{};
    Clock::time_point give_up = Clock::time_point::max();
    for (;;) {
      if (!pipe.IsOpen() && Clock::now() >= next_try) {
        next_try = Clock::now() + std::chrono::seconds(2);
        if (pipe.Open(session_)) {
          input.clear();
          line = start_;
          rest = line;
          greeting = true;
        }
      }
      if (pipe.IsOpen() && !pipe.Read(input)) pipe.Close();
      for (size_t end; (end = input.find('\n')) != std::string::npos; input.erase(0, end + 1)) {
        if (std::string_view(input).substr(0, end).find("\"quiet\"") != std::string_view::npos) quiet_ = true;
      }
      // Longer than any message that matters here.
      if (input.size() > 1024 * 1024) input.clear();
      if (pipe.IsOpen() && !rest.empty() && !pipe.Write(rest)) pipe.Close();

      std::unique_lock lock(mutex_);
      if (!pipe.IsOpen()) {
        // A line that did not arrive is still in lines_, and goes again on the next connection. Twice does no harm.
        rest = {};
      } else if (rest.empty()) {
        if (greeting) {
          greeting = false;
          connected_ = true;
        } else if (!line.empty()) {
          lines_.pop_front();
        }
        line.clear();
        if (!lines_.empty()) {
          line = lines_.front();
          rest = line;
          continue;
        }
      }
      // The last lines get half a second, so the game always closes soon.
      if (stop_) {
        if (!pipe.IsOpen() || rest.empty()) break;
        if (give_up == Clock::time_point::max()) give_up = Clock::now() + std::chrono::milliseconds(500);
        if (Clock::now() >= give_up) break;
      }
      if (!rest.empty()) {
        lock.unlock();
        std::this_thread::sleep_for(std::chrono::milliseconds(5));
      } else {
        const bool open = pipe.IsOpen();
        wake_.wait_for(lock, std::chrono::milliseconds(250), [&] { return stop_ || (open && !lines_.empty()); });
      }
    }
  }

  const std::string session_;
  const std::string start_;
  std::mutex mutex_;
  std::condition_variable wake_;
  std::deque<std::string> lines_;
  bool stop_ = false;
  std::atomic<bool> quiet_{false};
  std::atomic<bool> connected_{false};
  std::thread thread_;
};

}  // namespace madden25::recomplauncher
