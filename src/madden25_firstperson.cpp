// First person test. Off unless MADDEN25_FIRST_PERSON names a settings file. NOT for a release yet.
//
// The game's own play camera (CAMGAMETYPE_PLAYABLE) runs as always. After its step, its place and direction are
// replaced by the ones of the user's player, and before its next step they are put back, so that the game's own
// smoothing never sees ours. All lengths are yards: x across the field, y along it, z up.
//
// The file is read again twice a second: on up forward fov near pitch log
//   on 0/1, up and forward from the player's place, fov in degrees up and down (0 keeps the game's), near in yards
//   (0 keeps the game's), pitch in degrees (down is negative), log 0/1

#include <algorithm>
#include <array>
#include <bit>
#include <chrono>
#include <cmath>
#include <cstdlib>
#include <fstream>
#include <string>

#include <rex/logging/log_category.h>
#include <rex/ppc/hook.h>
#include <rex/ppc/stack.h>

#include "generated/default/madden25_funcs.h"

REX_EXTERN(__imp__sub_825F8138);
REX_IMPORT(sub_825E5AC8, SetPlace, void(u32, u32));      // camera, vec4*
REX_IMPORT(sub_825E5AD8, SetTurn, void(u32, u32));       // camera, vec4* of angles
REX_IMPORT(sub_83ACB8D0, SetDirection, void(u32, u32));  // camera, vec4* direction
REX_IMPORT(sub_825E5B18, GetPlace, u32(u32));            // returns vec4*
REX_IMPORT(sub_825E5B30, GetTurn, u32(u32));             // returns vec4*
REX_IMPORT(sub_825E5998, SetFov, void(u32, f32));        // camera, radians
REX_IMPORT(sub_837C6470, PlayerPlace, u32(u32));         // returns vec4*

namespace {

using Vec = std::array<f32, 4>;
using Clock = std::chrono::steady_clock;

constexpr u32 kManager = 0x843E99F4;  // GameCamera*, its play camera is at +0xC0
constexpr u32 kGame = 0x84477F00;     // +0x24, then +8: players on each side
constexpr u32 kPlayers = 0x84472D20;  // Pointers, one side after the other
constexpr u32 kNear = 0xB4;           // In the camera

struct Options {
  int on = 0;
  f32 up = 1.85f, forward = 0.25f, fov = 0, near = 0, pitch = -4;
  int log = 0;
};

struct State {
  bool replaced = false;
  Vec place{}, turn{};
  f32 near = 0;
  u32 player = 0;
  Vec last{};
  f32 look_x = 0, look_y = 1;
  Clock::time_point read{}, logged{};
  Options options;
};
State g;

Vec Load(u8* base, u32 at) {
  Vec v;
  for (u32 i = 0; i < 4; ++i) v[i] = std::bit_cast<f32>(static_cast<u32>(REX_LOAD_U32(at + i * 4)));
  return v;
}
void Save(u8* base, u32 at, const Vec& v) {
  for (u32 i = 0; i < 4; ++i) REX_STORE_U32(at + i * 4, std::bit_cast<u32>(v[i]));
}

void ReadOptions() {
  static const char* path = std::getenv("MADDEN25_FIRST_PERSON");
  if (!path || Clock::now() - g.read < std::chrono::milliseconds(500)) return;
  g.read = Clock::now();
  std::ifstream in(path);
  Options o;
  if (in >> o.on >> o.up >> o.forward >> o.fov >> o.near >> o.pitch >> o.log) g.options = o;
}

// A player's input object is at +0x380, and the byte at +0x15 of it is thought to count the controllers on the player.
u32 UsersPlayer(u8* base, bool log) {
  const u32 game = REX_LOAD_U32(kGame);
  const u32 teams = game ? REX_LOAD_U32(game + 0x24) : 0;
  const u32 count = teams ? REX_LOAD_U32(teams + 8) : 0;
  if (count == 0 || count > 11) return 0;
  u32 found = 0;
  for (u32 i = 0; i < count * 2; ++i) {
    const u32 player = REX_LOAD_U32(kPlayers + i * 4);
    if (!player) continue;
    const u32 input = REX_LOAD_U32(player + 0x380);
    const u32 pads = input ? REX_LOAD_U8(input + 0x15) : 0;
    if (pads && !found) found = player;
    if (log) {
      const Vec p = Load(base, player + 0xA0);
      REXLOG_INFO("FP player {} {:08X} pads {} at {:.2f} {:.2f} {:.2f}", i, player, pads, p[0], p[1], p[2]);
    }
  }
  return found;
}

}  // namespace

// r3 = the play camera, f1 = seconds
REX_HOOK_RAW(sub_825F8138) {
  const u32 camera = ctx.r3.u32;
  ReadOptions();
  {
    rex::ppc::StackFrame stack(ctx, base);
    const auto vec = stack.Push<std::array<rex::be_u32, 8>>();
    const u32 at = (vec.GetGuestAddress() + 15) & ~15u;
    if (g.replaced) {
      const f64 time = ctx.f1.f64;
      Save(base, at, g.place);
      SetPlace(ctx, base, camera, at);
      Save(base, at, g.turn);
      SetTurn(ctx, base, camera, at);
      REX_STORE_U32(camera + kNear, std::bit_cast<u32>(g.near));
      ctx.f1.f64 = time;
      ctx.r3.u64 = camera;
      g.replaced = false;
    }
  }
  __imp__sub_825F8138(ctx, base);

  const u32 manager = REX_LOAD_U32(kManager);
  if (!manager || REX_LOAD_U32(manager + 0xC0) != camera) return;
  const bool log = g.options.log && Clock::now() - g.logged > std::chrono::seconds(2);
  if (log) g.logged = Clock::now();
  const u32 player = UsersPlayer(base, log);
  const Vec place = Load(base, GetPlace(ctx, base, camera));
  const Vec turn = Load(base, GetTurn(ctx, base, camera));
  if (log) {
    REXLOG_INFO("FP camera mode {} state {} place {:.2f} {:.2f} {:.2f} turn {:.3f} {:.3f} {:.3f} heading {:.3f} user {:08X}",
                REX_LOAD_U32(camera + 0xC), REX_LOAD_U32(camera + 0x20), place[0], place[1], place[2], turn[0], turn[1],
                turn[2], Load(base, manager + 0x28)[0], player);
    for (u32 o = 0; player && o < 0x140; o += 16) {
      const Vec v = Load(base, player + o);
      REXLOG_INFO("FP +{:03X} {:.3f} {:.3f} {:.3f} {:.3f}", o, v[0], v[1], v[2], v[3]);
    }
  }
  if (!g.options.on || !player) return;

  const Vec feet = Load(base, PlayerPlace(ctx, base, player));
  if (player != g.player) {
    // A new player: look the way that the game's camera looks at them.
    const f32 x = feet[0] - place[0], y = feet[1] - place[1], length = std::hypot(x, y);
    if (length > 0.1f) g.look_x = x / length, g.look_y = y / length;
    g.player = player;
    g.last = feet;
  }
  const f32 x = feet[0] - g.last[0], y = feet[1] - g.last[1], moved = std::hypot(x, y);
  g.last = feet;
  if (moved > 0.02f && moved < 1.0f) {
    g.look_x += (x / moved - g.look_x) * 0.12f;
    g.look_y += (y / moved - g.look_y) * 0.12f;
  }
  const f32 length = std::max(0.001f, std::hypot(g.look_x, g.look_y));
  const f32 lx = g.look_x / length, ly = g.look_y / length;

  rex::ppc::StackFrame stack(ctx, base);
  const auto vec = stack.Push<std::array<rex::be_u32, 8>>();
  const u32 at = (vec.GetGuestAddress() + 15) & ~15u;
  g.place = place;
  g.turn = turn;
  g.near = std::bit_cast<f32>(static_cast<u32>(REX_LOAD_U32(camera + kNear)));
  g.replaced = true;
  Save(base, at, {feet[0] + lx * g.options.forward, feet[1] + ly * g.options.forward, feet[2] + g.options.up, 0});
  SetPlace(ctx, base, camera, at);
  Save(base, at, {lx, ly, std::tan(g.options.pitch * 0.0174533f), 0});
  SetDirection(ctx, base, camera, at);
  if (g.options.fov > 0) SetFov(ctx, base, camera, g.options.fov * 0.0174533f);
  if (g.options.near > 0) REX_STORE_U32(camera + kNear, std::bit_cast<u32>(g.options.near));
}
