// madden25 - ReXGlue Recompiled Project

#include <array>
#include <atomic>
#include <thread>

#include <rex/filesystem/file_system.h>
#include <rex/filesystem/file_system_error.h>
#include <rex/kernel/thread_state.h>
#include <rex/kernel/title_runtime.h>
#include <rex/logging/log_category.h>
#include <rex/ppc/hook.h>

#include "generated/default/madden25_funcs.h"

// Cache drive.
//
// The game mounts "cache:" with XMountUtilityDrive (0x83411E78). Its copy of that routine serves
// the drive through a filesystem driver inside the executable. The SDK resolves file paths on the
// host and never calls that driver, so every open under "cache:" failed with "no mount covers
// 'cache:'". The SDK already keeps an empty, writable, in-memory cache partition, so point the
// drive letter at that one instead.
namespace {

constexpr u32 kErrorSuccess = 0;
constexpr u32 kErrorGenFailure = 31;

u32 MountUtilityDrive(u32 format_clean, u32 bytes_per_cluster, u32 cache_size) {
  namespace fs = rex::filesystem;
  auto linked =
      rex::kernel::GetCurrent().GetFileSystem().Link("cache:", "\\Device\\Harddisk0\\Cache0");
  if (!linked && fs::CodeOf(linked.error()) != fs::FileSystemError::kExists) {
    REXLOG_ERROR("Cache drive: link failed, {}", linked.error().message);
    return kErrorGenFailure;
  }
  REXLOG_INFO("Cache drive: mounted (format {}, cluster {:#x}, cache {:#x})", format_clean,
              bytes_per_cluster, cache_size);
  return kErrorSuccess;
}

// XFlushUtilityDrive. The original signals the mount task, which no longer runs. The partition is
// in memory, so there is nothing to flush.
u32 FlushUtilityDrive() {
  return kErrorSuccess;
}

}  // namespace

REX_HOOK(sub_83411E78, MountUtilityDrive)
REX_HOOK(sub_834116A0, FlushUtilityDrive)

// Lock free lists of the job system.
//
// 0x8250F960 takes the first entry of a list and 0x8250F240 puts one back. Both rely on the console:
// a store conditional fails when any other thread wrote the list head in between, even when the head
// has its old value again. The SDK translates the pair to a compare and swap, which succeeds in that
// case. Two threads could then get the same entry, and the game called a job callback that the other
// thread had already cleared (a call to address 0). Run each operation under a lock instead.
namespace {

struct alignas(64) ListFlag {
  std::atomic<bool> value{false};
};

std::array<ListFlag, 64> g_list_flags;

class ListLock {
 public:
  explicit ListLock(u32 head) : flag_(g_list_flags[(head >> 7) % g_list_flags.size()].value) {
    constexpr u32 kSpinsBeforeYield = 64;
    while (flag_.exchange(true, std::memory_order_acquire)) {
      for (u32 spins = 0; flag_.load(std::memory_order_relaxed);) {
        if (++spins >= kSpinsBeforeYield) {
          std::this_thread::yield();
          spins = 0;
        }
      }
    }
  }
  ~ListLock() { flag_.store(false, std::memory_order_release); }
  ListLock(const ListLock&) = delete;
  ListLock& operator=(const ListLock&) = delete;

 private:
  std::atomic<bool>& flag_;
};

}  // namespace

// r3 = list head, r4 = offset of the link in an entry. Returns the entry, or 0 when empty.
REX_HOOK_RAW(sub_8250F960) {
  const u32 link_offset = ctx.r4.u32;
  auto* head = reinterpret_cast<std::atomic<u32>*>(REX_RAW_ADDR(ctx.r3.u32));
  u32 entry = 0;
  {
    const ListLock lock(ctx.r3.u32);
    u32 raw = head->load(std::memory_order_acquire);
    do {
      entry = __builtin_bswap32(raw);
      if (entry == 0)
        break;
    } while (!head->compare_exchange_weak(
        raw, __builtin_bswap32(REX_LOAD_U32(link_offset + entry)), std::memory_order_acq_rel,
        std::memory_order_acquire));
  }
  if (entry != 0)
    REX_STORE_U32(link_offset + entry, 0);
  ctx.r3.u64 = entry;
}

// r3 = list head, r4 = entry, r5 = offset of the link in an entry.
REX_HOOK_RAW(sub_8250F240) {
  const u32 entry = ctx.r4.u32;
  const u32 link_offset = ctx.r5.u32;
  auto* head = reinterpret_cast<std::atomic<u32>*>(REX_RAW_ADDR(ctx.r3.u32));
  const ListLock lock(ctx.r3.u32);
  u32 raw = head->load(std::memory_order_acquire);
  do {
    REX_STORE_U32(link_offset + entry, __builtin_bswap32(raw));
  } while (!head->compare_exchange_weak(raw, __builtin_bswap32(entry), std::memory_order_acq_rel,
                                        std::memory_order_acquire));
}
