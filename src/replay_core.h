// Input recordings: the file format and the playback position. No SDK types, so tests build it alone.
//
// Time in a recording is the number of times the game has read controller 0. The game reads it from
// its own loop, so read N of a playback is meant to be the same moment as read N of the recording.
// Frame number and milliseconds are stored too, only to measure how far a playback drifts.
//
// One line per change: read frame ms buttons lt rt lx ly rx ry  (buttons in hexadecimal)
#pragma once

#include <cstdint>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <optional>
#include <sstream>
#include <string>
#include <vector>

namespace madden25::replay {

struct Pad {
  uint16_t buttons = 0;
  uint8_t lt = 0, rt = 0;
  int16_t lx = 0, ly = 0, rx = 0, ry = 0;
  bool operator==(const Pad&) const = default;
};

struct Entry {
  uint64_t read = 0;
  uint64_t frame = 0;
  uint64_t ms = 0;
  Pad pad;
};

inline constexpr const char* kHeader = "madden25-replay 1";
// An unchanged pad is still written this often, so that drift can be measured in quiet stretches.
inline constexpr uint64_t kKeepAliveReads = 600;

class Writer {
 public:
  ~Writer() { Close(); }

  bool Open(const std::filesystem::path& path) {
    Close();
#ifdef _WIN32
    if (_wfopen_s(&file_, path.c_str(), L"wb") != 0) file_ = nullptr;
#else
    file_ = std::fopen(path.c_str(), "wb");
#endif
    last_.reset();
    if (file_) std::fprintf(file_, "%s\n", kHeader);
    return file_ != nullptr;
  }

  bool IsOpen() const { return file_ != nullptr; }

  void Add(const Entry& entry) {
    if (!file_ || (last_ && last_->pad == entry.pad &&
                   entry.read - last_->read < kKeepAliveReads)) {
      return;
    }
    const Pad& p = entry.pad;
    std::fprintf(file_, "%llu %llu %llu %04x %u %u %d %d %d %d\n",
                 static_cast<unsigned long long>(entry.read),
                 static_cast<unsigned long long>(entry.frame),
                 static_cast<unsigned long long>(entry.ms), static_cast<unsigned>(p.buttons),
                 static_cast<unsigned>(p.lt), static_cast<unsigned>(p.rt), p.lx, p.ly, p.rx, p.ry);
    // Hands the line to the system at once, so a crash of the game loses nothing.
    std::fflush(file_);
    last_ = entry;
  }

  void Close() {
    if (file_) std::fclose(file_);
    file_ = nullptr;
  }

 private:
  std::FILE* file_ = nullptr;
  std::optional<Entry> last_;
};

// Reads a recording. A last line cut short by a crash is dropped. Any other bad line is an error.
inline std::optional<std::vector<Entry>> Load(const std::filesystem::path& path,
                                              std::string& error) {
  std::ifstream in(path, std::ios::binary);
  if (!in) {
    error = "cannot open the recording";
    return std::nullopt;
  }
  std::stringstream buffer;
  buffer << in.rdbuf();
  std::string text = buffer.str();
  std::erase(text, '\r');
  text.resize(text.rfind('\n') == std::string::npos ? 0 : text.rfind('\n') + 1);

  std::istringstream lines(text);
  std::string line;
  if (!std::getline(lines, line) || line != kHeader) {
    error = "not a madden25 recording";
    return std::nullopt;
  }
  std::vector<Entry> entries;
  for (size_t number = 2; std::getline(lines, line); ++number) {
    if (line.empty() || line[0] == '#') continue;
    std::istringstream fields(line);
    Entry e;
    long long buttons = 0, lt = 0, rt = 0, axis[4] = {};
    fields >> e.read >> e.frame >> e.ms >> std::hex >> buttons >> std::dec >> lt >> rt;
    for (long long& a : axis) fields >> a;
    bool good = !fields.fail() && (fields >> std::ws).eof() && buttons >= 0 && buttons <= 0xFFFF &&
                lt >= 0 && lt <= 255 && rt >= 0 && rt <= 255;
    for (long long a : axis) good = good && a >= -32768 && a <= 32767;
    if (!good || (!entries.empty() && e.read <= entries.back().read)) {
      error = "bad line " + std::to_string(number);
      return std::nullopt;
    }
    e.pad = {static_cast<uint16_t>(buttons), static_cast<uint8_t>(lt), static_cast<uint8_t>(rt),
             static_cast<int16_t>(axis[0]),  static_cast<int16_t>(axis[1]),
             static_cast<int16_t>(axis[2]),  static_cast<int16_t>(axis[3])};
    entries.push_back(e);
  }
  if (entries.empty()) {
    error = "the recording is empty";
    return std::nullopt;
  }
  return entries;
}

class Player {
 public:
  explicit Player(std::vector<Entry> entries) : entries_(std::move(entries)) {}

  // Moves to a read. Returns the entry that starts exactly there, or null.
  const Entry* Advance(uint64_t read) {
    const Entry* reached = nullptr;
    while (next_ < entries_.size() && entries_[next_].read <= read) {
      pad_ = entries_[next_].pad;
      reached = entries_[next_].read == read ? &entries_[next_] : nullptr;
      ++next_;
    }
    // The last input stays for one keep alive period: a crash can follow right after it.
    done_ = next_ == entries_.size() && read >= entries_.back().read + kKeepAliveReads;
    if (done_) pad_ = {};
    return reached;
  }

  const Pad& Current() const { return pad_; }
  bool IsDone() const { return done_; }

 private:
  std::vector<Entry> entries_;
  size_t next_ = 0;
  Pad pad_;
  bool done_ = false;
};

}  // namespace madden25::replay
