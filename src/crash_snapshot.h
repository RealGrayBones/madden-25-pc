// Saves a small snapshot of this program's memory after a crash. Windows only. Uses no engine code, so that
// it can be tested alone.
//
// The program starts itself a second time to write the snapshot, because a program that has crashed cannot be
// relied on to read its own memory. It holds the stacks of all threads, and of the game's memory only what the
// crash was working with: the registers, the stack, and what they point to.
#pragma once

#ifdef _WIN32

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
// After windows.h
#include <dbghelp.h>

#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cwchar>
#include <iterator>
#include <map>
#include <string>
#include <vector>

namespace madden25::crash {

constexpr wchar_t kHelperSwitch[] = L" --crash-snapshot ";
constexpr uint32_t kVersion = 1;
constexpr DWORD kMostMilliseconds = 30'000;

// The crashed program fills this in, and the helper reads it from there.
struct Request {
  uint32_t version = kVersion;
  DWORD thread = 0;
  EXCEPTION_POINTERS* exception = nullptr;
  // The game's registers of the crashed thread and its memory. Zero when the thread runs none of the game's code.
  uint64_t registers = 0;
  uint32_t registers_size = 0;
  uint32_t stack = 0;
  uint64_t base = 0;
  // Never followed, because these addresses hold the game's code and tables, which are in the disc image.
  uint32_t skip_from = 0;
  uint32_t skip_to = 0;
  wchar_t path[1024] = {};
};

// The parts of the game's memory that go into the snapshot. Its numbers have the high byte first.
class GameMemory {
 public:
  static constexpr uint32_t kBlock = 1024;
  static constexpr size_t kMostBlocks = 6 * 1024;
  static constexpr uint32_t kStackSize = 64 * 1024;

  struct Range {
    uint64_t address;
    uint32_t size;
  };

  GameMemory(HANDLE process, const Request& request) : process_(process), request_(request) {}

  // The nearest memory comes first, so a full snapshot leaves out what is farthest from the crash.
  std::vector<Range> Collect() {
    if (!request_.base) return {};
    for (uint32_t at = 0; at < kStackSize; at += kBlock) Add(request_.stack + at);
    std::vector<uint8_t> registers(std::min<uint32_t>(request_.registers_size, 64 * 1024));
    if (Read(request_.registers, registers.data(), registers.size()))
      for (size_t i = 0; i + 4 <= registers.size(); i += 4) {
        uint32_t value;
        std::copy_n(&registers[i], 4, reinterpret_cast<uint8_t*>(&value));
        Follow(value);
      }
    CONTEXT context{};
    EXCEPTION_POINTERS pointers{};
    if (Read(reinterpret_cast<uint64_t>(request_.exception), &pointers, sizeof(pointers)) &&
        Read(reinterpret_cast<uint64_t>(pointers.ContextRecord), &context, sizeof(context)))
      for (const DWORD64* value = &context.Rax; value <= &context.R15; ++value) {
        if (*value >> 32 == 0) Follow(static_cast<uint32_t>(*value));
        if (*value >= request_.base && *value - request_.base <= UINT32_MAX)
          Follow(static_cast<uint32_t>(*value - request_.base));
      }
    for (size_t next = 0; next < order_.size() && order_.size() < kMostBlocks; ++next) {
      uint8_t data[kBlock];
      if (!Read(request_.base + order_[next], data, sizeof(data))) continue;
      for (uint32_t i = 0; i < kBlock; i += 4)
        Follow(uint32_t{data[i]} << 24 | uint32_t{data[i + 1]} << 16 | uint32_t{data[i + 2]} << 8 | data[i + 3]);
    }
    std::vector<Range> ranges;
    for (const auto& [block, readable] : blocks_) {
      if (!readable) continue;
      const uint64_t address = request_.base + block;
      if (!ranges.empty() && ranges.back().address + ranges.back().size == address)
        ranges.back().size += kBlock;
      else
        ranges.push_back({address, kBlock});
    }
    return ranges;
  }

 private:
  bool Read(uint64_t address, void* out, size_t size) const {
    SIZE_T got = 0;
    return size && ReadProcessMemory(process_, reinterpret_cast<const void*>(address), out, size, &got) && got == size;
  }

  // What is just before an address matters too, because a list or a block keeps its header there.
  void Follow(uint32_t address) {
    if (address < 0x10000 || (address >= request_.skip_from && address < request_.skip_to)) return;
    Add(address);
    if (address % kBlock < 64) Add(address - 64);
  }

  void Add(uint32_t address) {
    if (order_.size() >= kMostBlocks) return;
    const uint32_t block = address & ~(kBlock - 1);
    const auto [entry, added] = blocks_.try_emplace(block, false);
    if (!added || !IsReadable(request_.base + block)) return;
    entry->second = true;
    order_.push_back(block);
  }

  bool IsReadable(uint64_t address) {
    if (address < region_from_ || address >= region_to_) {
      MEMORY_BASIC_INFORMATION info{};
      if (VirtualQueryEx(process_, reinterpret_cast<const void*>(address), &info, sizeof(info)) != sizeof(info))
        return false;
      constexpr DWORD kReadable = PAGE_READONLY | PAGE_READWRITE | PAGE_WRITECOPY | PAGE_EXECUTE_READ |
                                  PAGE_EXECUTE_READWRITE | PAGE_EXECUTE_WRITECOPY;
      region_from_ = reinterpret_cast<uint64_t>(info.BaseAddress);
      region_to_ = region_from_ + info.RegionSize;
      region_readable_ = info.State == MEM_COMMIT && (info.Protect & kReadable) && !(info.Protect & PAGE_GUARD);
    }
    return region_readable_;
  }

  HANDLE process_;
  const Request& request_;
  std::map<uint32_t, bool> blocks_;
  std::vector<uint32_t> order_;
  uint64_t region_from_ = 0, region_to_ = 0;
  bool region_readable_ = false;
};

struct Ranges {
  std::vector<GameMemory::Range> list;
  size_t next = 0;
};

inline BOOL CALLBACK OnDump(void* parameter, PMINIDUMP_CALLBACK_INPUT input, PMINIDUMP_CALLBACK_OUTPUT output) {
  switch (input->CallbackType) {
    case IncludeModuleCallback:
    case IncludeThreadCallback:
    case ModuleCallback:
    case ThreadCallback:
    case ThreadExCallback:
      return TRUE;  // Leave nothing out.
    case MemoryCallback: {
      auto& ranges = *static_cast<Ranges*>(parameter);
      if (ranges.next == ranges.list.size()) return FALSE;
      output->MemoryBase = ranges.list[ranges.next].address;
      output->MemorySize = ranges.list[ranges.next++].size;
      return TRUE;
    }
    default:
      return FALSE;
  }
}

inline bool WriteSnapshot(HANDLE process, DWORD id, const Request& request) {
  Ranges ranges{GameMemory(process, request).Collect()};
  if (request.registers_size) ranges.list.push_back({request.registers, request.registers_size});
  MINIDUMP_EXCEPTION_INFORMATION exception{request.thread, request.exception, TRUE};
  char note[256];
  const int length = std::snprintf(note, sizeof(note), "Game memory at 0x%llx, registers at 0x%llx, stack 0x%08x, %zu parts",
                                   static_cast<unsigned long long>(request.base),
                                   static_cast<unsigned long long>(request.registers), request.stack,
                                   ranges.list.size());
  MINIDUMP_USER_STREAM stream{CommentStreamA, static_cast<ULONG>(length + 1), note};
  MINIDUMP_USER_STREAM_INFORMATION streams{1, &stream};
  MINIDUMP_CALLBACK_INFORMATION callback{OnDump, &ranges};
  const std::wstring unfinished = std::wstring(request.path) + L".new";
  // The first that works and is small enough to attach to a report. MiniDumpWithIndirectlyReferencedMemory must not
  // be in it: it takes the environment variables along, which can hold passwords.
  constexpr int kPlain = MiniDumpNormal | MiniDumpWithThreadInfo | MiniDumpIgnoreInaccessibleMemory;
  constexpr long long kMostBytes = 32ll << 20;
  for (const int kind : {kPlain, int{MiniDumpNormal}}) {
    const HANDLE file = CreateFileW(unfinished.c_str(), GENERIC_READ | GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                                    FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE) return false;
    ranges.next = 0;
    const bool written = MiniDumpWriteDump(process, id, file, static_cast<MINIDUMP_TYPE>(kind), &exception, &streams,
                                           kind == MiniDumpNormal ? nullptr : &callback);
    LARGE_INTEGER size{};
    const bool fits = GetFileSizeEx(file, &size) && size.QuadPart > 0 && size.QuadPart <= kMostBytes;
    CloseHandle(file);
    if (written && fits) return MoveFileExW(unfinished.c_str(), request.path, MOVEFILE_REPLACE_EXISTING);
  }
  DeleteFileW(unfinished.c_str());
  return false;
}

// Call before anything else in the program. Returns when this is a normal start.
inline void RunHelper() {
  const wchar_t* text = std::wcsstr(GetCommandLineW(), kHelperSwitch);
  if (!text) return;
  wchar_t* rest = nullptr;
  const DWORD id = std::wcstoul(text + std::size(kHelperSwitch) - 1, &rest, 10);
  const uint64_t address = std::wcstoull(rest, nullptr, 16);
  bool done = false;
  if (const HANDLE process = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION | PROCESS_DUP_HANDLE |
                                         PROCESS_SUSPEND_RESUME, FALSE, id)) {
    static Request request;
    SIZE_T got = 0;
    done = ReadProcessMemory(process, reinterpret_cast<const void*>(address), &request, sizeof(request), &got) &&
           got == sizeof(request) && request.version == kVersion && WriteSnapshot(process, id, request);
  }
  // Skips the end of the engine, which has not started.
  TerminateProcess(GetCurrentProcess(), done ? 0 : 1);
}

// Runs in the crashed program, maybe with little stack left, so the large things are static. Call it only once.
inline bool Save(const Request& request) {
  static wchar_t exe[1024], command[1200];
  const DWORD length = GetModuleFileNameW(nullptr, exe, static_cast<DWORD>(std::size(exe)));
  if (!length || length == std::size(exe) || !request.path[0]) return false;
  std::swprintf(command, std::size(command), L"\"%ls\"%ls%lu %llx", exe, kHelperSwitch, GetCurrentProcessId(),
                static_cast<unsigned long long>(reinterpret_cast<uintptr_t>(&request)));
  static STARTUPINFOW startup;
  startup.cb = sizeof(startup);
  PROCESS_INFORMATION helper{};
  if (!CreateProcessW(exe, command, nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &startup, &helper))
    return false;
  DWORD code = 1;
  if (WaitForSingleObject(helper.hProcess, kMostMilliseconds) == WAIT_OBJECT_0) {
    GetExitCodeProcess(helper.hProcess, &code);
  } else {
    TerminateProcess(helper.hProcess, 1);
    WaitForSingleObject(helper.hProcess, 1000);
  }
  CloseHandle(helper.hThread);
  CloseHandle(helper.hProcess);
  return code == 0;
}

}  // namespace madden25::crash

#endif  // _WIN32
