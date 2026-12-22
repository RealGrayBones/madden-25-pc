// The parts of the Discord status that need no SDK, no Windows and no Discord: messages and the
// rule that tells the menus from the field.
#pragma once

#include <algorithm>
#include <array>
#include <cstdint>
#include <cstdio>
#include <string>
#include <string_view>

namespace madden25::discord {

// Discord's local connection sends an opcode, a length and JSON, both numbers little endian.
enum Opcode : uint32_t { kHandshake = 0, kFrame = 1, kClose = 2, kPing = 3, kPong = 4 };

constexpr uint32_t kMaxMessage = 65536;

inline uint32_t ReadNumber(const char* data) {
  const auto* b = reinterpret_cast<const unsigned char*>(data);
  return b[0] | b[1] << 8 | b[2] << 16 | static_cast<uint32_t>(b[3]) << 24;
}

inline std::string Message(uint32_t opcode, std::string_view json) {
  std::string out;
  for (const uint32_t number : {opcode, static_cast<uint32_t>(json.size())})
    for (int shift = 0; shift < 32; shift += 8) out += static_cast<char>(number >> shift & 0xFF);
  return out.append(json);
}

inline std::string Quote(std::string_view text) {
  std::string out = "\"";
  for (const char c : text) {
    if (c == '"' || c == '\\') out += '\\';
    if (static_cast<unsigned char>(c) < 0x20) {
      char code[8];
      std::snprintf(code, sizeof(code), "\\u%04x", c);
      out += code;
    } else {
      out += c;
    }
  }
  return out + '"';
}

inline std::string Handshake(std::string_view app_id) {
  return Message(kHandshake, "{\"v\":1,\"client_id\":" + Quote(app_id) + "}");
}

// The two lines under the game's name.
struct Text {
  std::string first;
  std::string second;
  bool operator==(const Text&) const = default;
};

// An empty first line clears the status.
inline std::string Activity(const Text& text, int64_t started, uint32_t process, uint32_t nonce) {
  std::string json = "{\"cmd\":\"SET_ACTIVITY\",\"nonce\":\"" + std::to_string(nonce) +
                     "\",\"args\":{\"pid\":" + std::to_string(process);
  if (!text.first.empty())
    json += ",\"activity\":{\"details\":" + Quote(text.first) +
            (text.second.empty() ? "" : ",\"state\":" + Quote(text.second)) + ",\"timestamps\":{\"start\":" + std::to_string(started) + "}}";
  return Message(kFrame, json + "}}");
}

// What the game says about itself, in the numbers that it was going to send to Xbox Live. Their
// meanings are in the game's own definitions (XSRC in its title data).
struct Game {
  enum Mode : uint32_t {
    kExhibition, kMenus, kOnline, kPractice, kInactive, kUltimateMenus, kUltimateOnline,
    kUltimateGame, kMoments, kFranchiseMenus, kFranchiseGame, kSkillsTrainer, kModes
  };
  uint32_t mode = kMenus;
  uint32_t quarter = 0;
  uint32_t team = 0;  // 0 is unknown.
  uint32_t opponent = 0;
  uint32_t score = 0;
  uint32_t opponent_score = 0;
};

// The names that the game uses, from the 2013 season.
inline constexpr std::array<const char*, 35> kTeams = {
    "", "Bears", "Bengals", "Bills", "Broncos", "Browns", "Buccaneers", "Cardinals", "Chargers",
    "Chiefs", "Colts", "Cowboys", "Dolphins", "Eagles", "Falcons", "49ers", "Giants", "Jaguars",
    "Jets", "Lions", "Packers", "Panthers", "Patriots", "Raiders", "Rams", "Ravens", "Redskins",
    "Saints", "Seahawks", "Steelers", "Titans", "Vikings", "Texans", "NFC", "AFC"};

inline constexpr std::array<const char*, 8> kQuarters = {
    "", "Pre-game", "1st quarter", "2nd quarter", "3rd quarter", "4th quarter", "Overtime", "Final"};

inline Text Describe(const Game& game) {
  const char* place = "";
  switch (game.mode) {
    case Game::kMenus: return {"In the menus", ""};
    case Game::kPractice: return {"Practice", ""};
    case Game::kUltimateMenus: return {"Ultimate Team", "In the menus"};
    case Game::kFranchiseMenus: return {"Connected Franchise", "In the menus"};
    case Game::kSkillsTrainer: return {"Skills Trainer", ""};
    case Game::kExhibition: break;
    case Game::kOnline: place = "Online game"; break;
    case Game::kUltimateOnline:
    case Game::kUltimateGame: place = "Ultimate Team"; break;
    case Game::kMoments: place = "Madden Moments Live"; break;
    case Game::kFranchiseGame: place = "Connected Franchise"; break;
    default: return {"In a game", ""};
  }
  const std::string team = game.team < kTeams.size() ? kTeams[game.team] : "";
  const std::string opponent = game.opponent < kTeams.size() ? kTeams[game.opponent] : "";
  std::string second = place;
  if (game.quarter > 0 && game.quarter < kQuarters.size())
    second += (second.empty() ? "" : ", ") + std::string(kQuarters[game.quarter]);
  // A wrong number must not end up in public.
  if (game.score > 255 || game.opponent_score > 255) return {"In a game", second};
  const bool started = game.quarter > 1;
  const std::string score = std::to_string(game.score) + " - " + std::to_string(game.opponent_score);
  if (opponent.empty()) {
    if (!started) return {"In a game", second};
    return {(team.empty() ? "In a game, " : team + " ") + score, second};
  }
  if (!started) return {team + (team.empty() ? "vs. " : " vs. ") + opponent, second};
  return {team.empty() ? score + " vs. " + opponent : team + " " + score + " " + opponent, second};
}

// Tells the menus from the field by the number of draw calls in a frame, sampled once a second. In the
// recorded runs the menus stay at 1,026 or less, apart from short peaks, and plays have a median of
// about 1,400 to 1,900.
class Scene {
 public:
  bool Add(int64_t draws) {
    samples_[next_++ % samples_.size()] = draws;
    const size_t count = std::min(next_, samples_.size());
    const auto high = static_cast<size_t>(
        std::count_if(samples_.begin(), samples_.begin() + count, [](int64_t d) { return d >= kField; }));
    // Replays, menus in a game and time-outs draw less, so leaving takes longer than entering.
    if (high >= 8) on_field_ = true;
    if (high <= 1 && count == samples_.size()) on_field_ = false;
    return on_field_;
  }

 private:
  static constexpr int64_t kField = 1150;
  std::array<int64_t, 40> samples_{};
  size_t next_ = 0;
  bool on_field_ = false;
};

}  // namespace madden25::discord
