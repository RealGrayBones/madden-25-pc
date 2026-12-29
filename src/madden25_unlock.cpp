// Unlocks the Connected Franchise legends that came with a pre-order.
//
// 17 legends on the disc carry the id of a store's bonus. 0x82867150 builds the list of legends and locks
// these unless EA's server has said that the player owns the bonus. The server is gone, so nobody can own
// one any more. The game has a switch of its own that leaves every legend open, and nothing turns it on.
// Turn it on while the list is built.

#include <rex/ppc/hook.h>

#include "generated/default/madden25_funcs.h"

REX_EXTERN(__imp__sub_82867150);

namespace {

// Holds the address of the game's GameConfig object.
constexpr u32 kGameConfig = 0x843E99FC;
constexpr u32 kUnlockAll = 140;

}  // namespace

REX_HOOK_RAW(sub_82867150) {
  const u32 config = REX_LOAD_U32(kGameConfig);
  if (config == 0) {
    __imp__sub_82867150(ctx, base);
    return;
  }
  const u8 before = REX_LOAD_U8(config + kUnlockAll);
  REX_STORE_U8(config + kUnlockAll, 1);
  __imp__sub_82867150(ctx, base);
  REX_STORE_U8(config + kUnlockAll, before);
}
