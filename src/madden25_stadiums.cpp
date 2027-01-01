// Offers London Stadium and Wembley Stadium in the match setup of Play Now, with the art of the teams that
// play. Both are on the disc, but switched off.
//
// The list: the STAD table of the game's database has a column, SUTf, that says whether a stadium can be
// picked. 0x82764F90 fills the list of the match setup with the rows where it is 1. Other code reads the
// same column, for example to replace a home stadium that is switched off, so the rows are switched on only
// while the list is built and are off again before anything else can read them.
//
// The field: the grass pictures have the end zones of two fixed teams painted in. The game can draw a team's
// end zones over the grass, and does so in the stadiums that a franchise can move to. This turns that on
// for the two stadiums. The painted NFL shield stays at midfield, because a team's logo would not cover it.
//
// The rest: Wembley has Vikings seat covers, and London has a Patriots and Rams banner. When other teams
// play, a plain picture is loaded in place of each.

#include <atomic>
#include <cctype>
#include <cstring>
#include <string>
#include <string_view>

#include <rex/logging/log_category.h>
#include <rex/ppc/hook.h>

#include "generated/default/madden25_funcs.h"

REX_EXTERN(__imp__sub_82764F90);
REX_EXTERN(__imp__sub_83EC97F0);
REX_EXTERN(__imp__sub_83EC6E40);
REX_EXTERN(__imp__sub_83EA0D18);
REX_EXTERN(__imp__sub_8373E7F8);
REX_EXTERN(__imp__sub_8298C388);

namespace {

// Queries of the game.
constexpr u32 kSetSelectable = 0x82047D48;  // update STAD set SUTf = <r7> where STYP = <r8> and SGID = <r9>
constexpr u32 kGetHomeTeam = 0x8203A0D4;    // select GTHG into <r7> from GINF
constexpr u32 kGetAwayTeam = 0x8202A7D4;    // select GTAG into <r7> from GINF
constexpr u32 kGetTeamName = 0x8202B49C;    // select TDNA into <r7> from TEAM where TGID = <r8>

// SGID of each stadium. Both have SUTf 0 and STYP 0 on the disc.
constexpr u32 kStadiums[] = {
    55,  // London Stadium
    66,  // Wembley Stadium
};

// Names of texture parameters in the game's program.
constexpr u32 kCenterLogo = 0x823745AC;
constexpr u32 kLeftEndZone = 0x823745A0;
constexpr u32 kRightEndZone = 0x82374590;

// Of the object that builds a stadium: says that the field gets the end zones of the home team.
constexpr u32 kTeamField = 425;
// Of a texture compositor: the names of the materials that it may change, and how many there are.
constexpr u32 kMaterialNames = 684;
constexpr u32 kMaterialCount = 692;

enum class Stadium { kOther, kLondon, kWembley };

// Of the match that is loading or being played.
std::atomic<Stadium> g_stadium = Stadium::kOther;
std::atomic<bool> g_team_field = false;
std::atomic<bool> g_home_is_vikings = false;
std::atomic<bool> g_away_is_steelers = false;
std::atomic<bool> g_rams_patriots = false;

char* Text(u8* base, u32 address) { return reinterpret_cast<char*>(REX_RAW_ADDR(address)); }

bool Same(std::string_view a, std::string_view b) {
  if (a.size() != b.size()) return false;
  for (size_t i = 0; i < a.size(); ++i) {
    if (std::tolower(static_cast<u8>(a[i])) != std::tolower(static_cast<u8>(b[i]))) return false;
  }
  return true;
}

// The teams that have end zones on the disc. The numbers of the teams don't tell: a match has its own.
bool IsLeagueTeam(std::string_view name) {
  static constexpr std::string_view kTeams[] = {
      "49ers",   "Bears",   "Bengals", "Bills",  "Broncos",  "Browns",   "Buccaneers", "Cardinals",
      "Chargers", "Chiefs", "Colts",   "Cowboys", "Dolphins", "Eagles",   "Falcons",    "Giants",
      "Jaguars", "Jets",    "Lions",   "Packers", "Panthers", "Patriots", "Raiders",    "Rams",
      "Ravens",  "Redskins", "Saints", "Seahawks", "Steelers", "Texans",  "Titans",     "Vikings",
  };
  for (const std::string_view team : kTeams) {
    if (Same(name, team)) return true;
  }
  return false;
}

// Calls functions of the game from a hook. Gives them a stack frame of its own, because they may write into
// the frame of their caller, and puts all registers back at the end.
class Guest {
 public:
  Guest(PPCContext& ctx, u8* base) : ctx_(ctx), base_(base), saved_(ctx) {
    ctx_.r1.u64 = saved_.r1.u32 - 256;
    REX_STORE_U32(ctx_.r1.u32, saved_.r1.u32);
  }
  ~Guest() { ctx_ = saved_; }
  Guest(const Guest&) = delete;
  Guest& operator=(const Guest&) = delete;

  // 128 bytes that the called functions can read and write.
  u32 room() const { return ctx_.r1.u32 + 112; }

  void Query(u32 query, u32 r7, u32 r8 = 0, u32 r9 = 0) {
    ctx_.r3.u64 = 0;
    ctx_.r4.u64 = 0;
    ctx_.r5.u64 = 0;
    ctx_.r6.u64 = query;
    ctx_.r7.u64 = r7;
    ctx_.r8.u64 = r8;
    ctx_.r9.u64 = r9;
    ctx_.r10.u64 = 0;
    sub_837626E0(ctx_, base_);
  }

  u32 Number(u32 query) {
    u8* base = base_;
    REX_STORE_U32(room(), 1023);
    Query(query, room());
    return REX_LOAD_U32(room());
  }

  // Without spaces, as in the names of the team's textures.
  std::string TeamName(u32 team) {
    std::memset(Text(base_, room()), 0, 128);
    Query(kGetTeamName, room(), team);
    const char* text = Text(base_, room());
    std::string name(text, strnlen(text, 32));
    std::erase(name, ' ');
    return name;
  }

  // Names the texture that a compositor uses for a parameter. The third function of 0x83EA0D18.
  void SetTexture(u32 parameters, u32 parameter, std::string_view texture) {
    u8* base = base_;
    PPCContext& ctx = ctx_;
    char* text = Text(base, room());
    std::memset(text, 0, 128);
    std::memcpy(text, texture.data(), texture.size() < 127 ? texture.size() : 127);
    ctx.r3.u64 = REX_LOAD_U32(parameters);
    ctx.r4.u64 = parameter;
    ctx.r5.u64 = room();
    ctx.r6.u64 = 0;
    ctx.ctr.u64 = REX_LOAD_U32(REX_LOAD_U32(ctx.r3.u32) + 28);
    REX_CALL_INDIRECT_FUNC(ctx.ctr.u32);
  }

 private:
  PPCContext& ctx_;
  u8* base_;
  const PPCContext saved_;
};

void SetSelectable(PPCContext& ctx, u8* base, u32 selectable) {
  Guest guest(ctx, base);
  for (const u32 id : kStadiums) guest.Query(kSetSelectable, selectable, 0, id);
}

// The plain picture to load in place of one with the art of a team that does not play, or null.
const char* PlainPicture(std::string_view name) {
  switch (g_stadium.load()) {
    case Stadium::kLondon:
      if (!g_rams_patriots && Same(name, "endzonefinal_cmod")) return "white_COL";
      break;
    case Stadium::kWembley:
      if (!g_home_is_vikings) {
        if (Same(name, "vikings_tarps_col") || Same(name, "vikings_flag_col")) return "white_COL";
        if (Same(name, "vikings_jumbotron_col")) return "vido_col";
        if (Same(name, "vikings_tunneldecal_col")) return "conc_col";
      }
      if (!g_away_is_steelers && Same(name, "steelers_flag_col")) return "white_COL";
      break;
    case Stadium::kOther:
      break;
  }
  return nullptr;
}

}  // namespace

// Fills the list of stadiums. r3 = match setup, r4 = the list to fill, r5 = id of the home team.
REX_HOOK_RAW(sub_82764F90) {
  SetSelectable(ctx, base, 1);
  __imp__sub_82764F90(ctx, base);
  SetSelectable(ctx, base, 0);
}

// Builds the stadium of a match. r5 = name of its files, such as "wembley" or "ravens_day".
REX_HOOK_RAW(sub_83EC97F0) {
  const char* text = Text(base, ctx.r5.u32);
  std::string_view name(text, strnlen(text, 50));
  name = name.substr(0, name.find('_'));
  const Stadium stadium = Same(name, "exhibition1") ? Stadium::kLondon
                          : Same(name, "wembley")   ? Stadium::kWembley
                                                    : Stadium::kOther;
  if (stadium != Stadium::kOther) {
    Guest guest(ctx, base);
    const u32 home = guest.Number(kGetHomeTeam);
    const u32 away = guest.Number(kGetAwayTeam);
    const std::string home_name = guest.TeamName(home);
    const std::string away_name = guest.TeamName(away);
    g_team_field = IsLeagueTeam(home_name) && IsLeagueTeam(away_name);
    g_home_is_vikings = Same(home_name, "Vikings");
    g_away_is_steelers = Same(away_name, "Steelers");
    g_rams_patriots = Same(home_name, "Rams") && Same(away_name, "Patriots");
    REXLOG_INFO("Stadiums: {} with {} at {}", name, away_name, home_name);
  }
  g_stadium = stadium;
  __imp__sub_83EC97F0(ctx, base);
}

// Builds the field. r3 = the object that builds the stadium.
REX_HOOK_RAW(sub_83EC6E40) {
  if (g_stadium != Stadium::kOther && g_team_field) REX_STORE_U8(ctx.r3.u32 + kTeamField, 1);
  __imp__sub_83EC6E40(ctx, base);
}

// Names the textures that go over the grass. r4 = address of the compositor's parameters. The game's own
// function gives the home team's end zone to both ends and its logo to the middle, and a parameter keeps the
// first name that it gets. In the grass pictures of the two stadiums, the left end is the away team's.
REX_HOOK_RAW(sub_83EA0D18) {
  if (g_stadium == Stadium::kOther) {
    __imp__sub_83EA0D18(ctx, base);
    return;
  }
  const u32 parameters = ctx.r4.u32;
  Guest guest(ctx, base);
  const std::string home = guest.TeamName(guest.Number(kGetHomeTeam));
  const std::string away = guest.TeamName(guest.Number(kGetAwayTeam));
  guest.SetTexture(parameters, kCenterLogo, "invisible");
  guest.SetTexture(parameters, kLeftEndZone, away + "_endzone_SB_COL");
  guest.SetTexture(parameters, kRightEndZone, home + "_endzone_SB_COL");
}

// Gives the finished textures of a compositor to the materials of a model, which it finds by name. The field
// of London calls its material Field_SG, and the compositor asks for Field_mat, as in the league's stadiums.
REX_HOOK_RAW(sub_8373E7F8) {
  if (g_stadium != Stadium::kLondon || !g_team_field) {
    __imp__sub_8373E7F8(ctx, base);
    return;
  }
  const u32 names = REX_LOAD_U32(ctx.r3.u32 + kMaterialNames);
  const u32 count = REX_LOAD_U32(ctx.r3.u32 + kMaterialCount);
  u32 entry = 0;
  for (u32 i = 0; names != 0 && i < count && i < 64; ++i) {
    const u32 name = REX_LOAD_U32(names + 4 * i);
    if (name != 0 && std::strcmp(Text(base, name), "Field_mat") == 0) entry = names + 4 * i;
  }
  if (entry == 0) {
    __imp__sub_8373E7F8(ctx, base);
    return;
  }
  const u32 before = REX_LOAD_U32(entry);
  Guest guest(ctx, base);
  std::strcpy(Text(base, guest.room()), "Field_SG");
  REX_STORE_U32(entry, guest.room());
  __imp__sub_8373E7F8(ctx, base);
  REX_STORE_U32(entry, before);
}

// Takes the name of a texture or shader out of the path in a model file. r3 = the name, r4 = its room,
// r5 = the path.
REX_HOOK_RAW(sub_8298C388) {
  const u32 name = ctx.r3.u32;
  const u32 room = ctx.r4.u32;
  __imp__sub_8298C388(ctx, base);
  if (g_stadium == Stadium::kOther) return;
  char* text = Text(base, name);
  const char* plain = PlainPicture({text, strnlen(text, room)});
  if (plain && std::strlen(plain) < room) std::strcpy(text, plain);
}
