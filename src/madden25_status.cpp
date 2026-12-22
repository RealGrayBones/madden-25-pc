#include "madden25_status.h"

#include <algorithm>
#include <atomic>
#include <chrono>
#include <format>
#include <fstream>
#include <mutex>
#include <string>

#include <rex/filesystem/xdbf.h>
#include <rex/logging/log_category.h>
#include <rex/ppc/hook.h>
#include <rex/ppc/stack.h>
#include <rex/settings_registry.h>

#include "generated/default/madden25_funcs.h"

namespace madden25 {
namespace {

class StatusSettings final : public rex::SettingOwner {
 public:
  StatusSettings() : SettingOwner("status") {}
  REX_SETTING(std::filesystem::path, dump, "", "Save the game's Xbox Live status texts here",
              rex::kInitOnly);
};

StatusSettings& Settings() {
  static StatusSettings settings;
  return settings;
}

}  // namespace

rex::Result<void> RegisterStatusSettings(rex::SettingsRegistry& settings) {
  return settings.Register(Settings());
}

void DumpStatusTexts(rex::kernel::TitleRuntime& title) {
  const std::filesystem::path folder = Settings().dump.Get();
  if (folder.empty()) return;
  const auto data = title.GetTitleXDBF();
  if (!data || !data->IsValid()) return;
  std::error_code error;
  std::filesystem::create_directories(folder, error);
  const auto save = [&](rex::filesystem::XDBFSection section, u64 id, const std::string& name) {
    const auto block = data->GetEntry(section, id);
    if (!block) return;
    std::ofstream(folder / (name + ".bin"), std::ios::binary)
        .write(reinterpret_cast<const char*>(block.buffer), static_cast<std::streamsize>(block.size));
  };
  for (const char* name : {"XCXT", "XPRP", "XRPT", "XSRC", "XSTC"}) {
    u64 id = 0;
    for (int i = 0; i < 4; ++i) id = id << 8 | static_cast<u8>(name[i]);
    save(rex::filesystem::XDBFSection::kMetadata, id, name);
  }
  save(rex::filesystem::XDBFSection::kStringTable, 1, "english");
}

}  // namespace madden25

// The game writes its status for Xbox Live in 0x83DEF0E0, and leaves out a player who is not signed in
// to it. The functions that it asks for the values read the running game and work offline. Each takes
// the player's number, 0 to 3, in its second parameter.
REX_IMPORT(sub_83DE9C18, ReadMode, u32(u32, u32));
REX_IMPORT(sub_83DDC6B0, ReadScores, void(u32, u32, u32, u32));
REX_IMPORT(sub_83DDC860, ReadOpponent, u32(u32, u32));
REX_IMPORT(sub_83DDC7E0, ReadQuarter, u32(u32));
REX_IMPORT(sub_83EA5638, ReadTeam, u32(u32, u32));
REX_EXTERN(__imp__sub_83EA5638);
REX_EXTERN(__imp__sub_83DEF0E0);

namespace madden25 {
namespace {

using Clock = std::chrono::steady_clock;

struct Latest {
  std::mutex mutex;
  std::optional<discord::Game> game;
  Clock::time_point time;
};

Latest& GetLatest() {
  static Latest latest;
  return latest;
}

// The tables that turn the game's numbers into the ones for Xbox Live, in its program.
constexpr u32 kTeamTable = 0x82351940;
constexpr u32 kQuarterTable = 0x823519CC;
constexpr u32 kModeTable = 0x82351A00;

u32 Read(u8* base, u32 address) { return *rex::memory::GuestPtr<rex::be_u32*>(base, address); }

u32 Convert(u8* base, u32 table, u32 index, u32 count) {
  return index < count ? Read(base, table + index * 4) : ~0u;
}

struct TeamCall {
  bool seen = false;
  u32 teams = 0;
  u32 side = 0;
};

thread_local TeamCall* t_team_call = nullptr;

// Runs on a thread of the game.
void ReadGame(PPCContext& ctx, u8* base, const char* from) {
  // At most once a second.
  static std::atomic<Clock::rep> next{0};
  const Clock::time_point now = Clock::now();
  Clock::rep due = next.load();
  const Clock::rep after = (now + std::chrono::seconds(1)).time_since_epoch().count();
  if (now.time_since_epoch().count() < due || !next.compare_exchange_strong(due, after)) return;

  using discord::Game;
  Game game;
  game.mode = Game::kInactive;
  u32 player = 0;
  for (; player < 4; ++player) {
    game.mode = Convert(base, kModeTable, ReadMode(ctx, base, 0, player), Game::kModes);
    if (game.mode != Game::kInactive) break;
  }
  switch (game.mode) {
    case Game::kExhibition:
    case Game::kOnline:
    case Game::kUltimateOnline:
    case Game::kUltimateGame:
    case Game::kMoments:
    case Game::kFranchiseGame: {
      game.quarter = Convert(base, kQuarterTable, ReadQuarter(ctx, base, 0), discord::kQuarters.size());
      {
        rex::ppc::StackFrame stack(ctx, base);
        const auto score = stack.Push<rex::be_u32>();
        const auto opponent_score = stack.Push<rex::be_u32>();
        ReadScores(ctx, base, 0, player, score.GetGuestAddress(), opponent_score.GetGuestAddress());
        game.score = *score;
        game.opponent_score = *opponent_score;
      }
      TeamCall call;
      t_team_call = &call;
      game.opponent = Convert(base, kTeamTable, ReadOpponent(ctx, base, 0, player), discord::kTeams.size());
      t_team_call = nullptr;
      // The opponent is on side 0 or 1, and the player on the other one.
      if (call.seen && call.side < 2)
        game.team = Convert(base, kTeamTable, ReadTeam(ctx, base, call.teams, 1 - call.side), discord::kTeams.size());
      break;
    }
    default:
      break;
  }
  const std::string text =
      std::format("mode {} player {} quarter {} team {} opponent {} score {} - {}, from {}", game.mode, player,
                  game.quarter, game.team, game.opponent, game.score, game.opponent_score, from);
  Latest& latest = GetLatest();
  std::lock_guard lock(latest.mutex);
  latest.game = game;
  latest.time = now;
  static std::string logged;
  if (logged != text) REXLOG_INFO("Status: {}", text);
  logged = text;
}

std::atomic<Clock::rep> g_game_update{0};

}  // namespace

std::optional<discord::Game> GetGameStatus() {
  Latest& latest = GetLatest();
  std::lock_guard lock(latest.mutex);
  if (Clock::now() - latest.time > std::chrono::seconds(20)) return {};
  return latest.game;
}

void PollGameStatus() {
  static const Clock::rep start = Clock::now().time_since_epoch().count();
  const Clock::rep last = std::max(start, g_game_update.load());
  const Clock::rep silent = Clock::now().time_since_epoch().count() - last;
  if (silent < Clock::duration(std::chrono::seconds(15)).count()) return;
  const auto bound = rex::ppc::GetBoundThread();
  if (bound.ctx) ReadGame(*bound.ctx, bound.base, "input");
}

}  // namespace madden25

// The game's own update of the status.
REX_HOOK_RAW(sub_83DEF0E0) {
  __imp__sub_83DEF0E0(ctx, base);
  madden25::g_game_update = madden25::Clock::now().time_since_epoch().count();
  madden25::ReadGame(ctx, base, "update");
}

// r3 = teams, r4 = side. Returns the team of a side.
REX_HOOK_RAW(sub_83EA5638) {
  if (madden25::t_team_call) *madden25::t_team_call = {true, ctx.r3.u32, ctx.r4.u32};
  __imp__sub_83EA5638(ctx, base);
}
