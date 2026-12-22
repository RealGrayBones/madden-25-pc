// Lists the threads of this program and where each one is. Windows only. Uses no engine code, so that
// it can be tested alone.
#pragma once

#ifdef _WIN32

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
// After windows.h
#include <dbghelp.h>
#include <tlhelp32.h>

#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <map>
#include <string>
#include <utility>
#include <vector>

namespace madden25::freeze {

constexpr size_t kMaxFrames = 48;

struct Stack {
  DWORD thread = 0;
  std::string name;
  uint64_t cpu_ms = 0;
  size_t count = 0;
  DWORD64 frames[kMaxFrames] = {};
};

inline std::string GetThreadName(HANDLE thread) {
  // Not in every Windows 10, so it is looked up.
  using Function = HRESULT(WINAPI*)(HANDLE, PWSTR*);
  static const auto get = reinterpret_cast<Function>(reinterpret_cast<void*>(
      GetProcAddress(GetModuleHandleW(L"kernelbase.dll"), "GetThreadDescription")));
  PWSTR text = nullptr;
  std::string name;
  if (get && SUCCEEDED(get(thread, &text)) && text) {
    char out[256];
    const int length = WideCharToMultiByte(CP_UTF8, 0, text, -1, out, sizeof(out), nullptr, nullptr);
    if (length > 1) name.assign(out, static_cast<size_t>(length) - 1);
    LocalFree(text);
  }
  return name;
}

inline bool IsReadable(DWORD64 address) {
  MEMORY_BASIC_INFORMATION info{};
  return VirtualQuery(reinterpret_cast<const void*>(address), &info, sizeof(info)) == sizeof(info) &&
         info.State == MEM_COMMIT && (info.Protect & (PAGE_READWRITE | PAGE_READONLY | PAGE_EXECUTE_READWRITE)) &&
         !(info.Protect & PAGE_GUARD);
}

// The thread is stopped while this runs. It can hold the lock of the heap, so nothing here may
// allocate memory.
inline void Walk(HANDLE thread, Stack& stack) {
  alignas(16) CONTEXT context{};
  context.ContextFlags = CONTEXT_CONTROL | CONTEXT_INTEGER;
  if (SuspendThread(thread) == static_cast<DWORD>(-1)) return;
  if (GetThreadContext(thread, &context)) {
    while (stack.count < kMaxFrames && context.Rip) {
      stack.frames[stack.count++] = context.Rip;
      if (!IsReadable(context.Rsp)) break;
      DWORD64 base = 0;
      if (PRUNTIME_FUNCTION function = RtlLookupFunctionEntry(context.Rip, &base, nullptr)) {
        PVOID data = nullptr;
        DWORD64 frame = 0;
        RtlVirtualUnwind(UNW_FLAG_NHANDLER, base, context.Rip, function, &context, &data, &frame, nullptr);
      } else {
        // A function that calls nothing has only its return address on the stack.
        context.Rip = *reinterpret_cast<const DWORD64*>(context.Rsp);
        context.Rsp += 8;
      }
    }
  }
  ResumeThread(thread);
}

inline std::vector<Stack> CollectStacks() {
  std::vector<Stack> stacks;
  const HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
  if (snapshot == INVALID_HANDLE_VALUE) return stacks;
  THREADENTRY32 entry{};
  entry.dwSize = sizeof(entry);
  for (BOOL more = Thread32First(snapshot, &entry); more; more = Thread32Next(snapshot, &entry)) {
    if (entry.th32OwnerProcessID != GetCurrentProcessId() || entry.th32ThreadID == GetCurrentThreadId()) continue;
    const HANDLE thread = OpenThread(THREAD_SUSPEND_RESUME | THREAD_GET_CONTEXT | THREAD_QUERY_INFORMATION, FALSE,
                                     entry.th32ThreadID);
    if (!thread) continue;
    Stack& stack = stacks.emplace_back();
    stack.thread = entry.th32ThreadID;
    stack.name = GetThreadName(thread);
    FILETIME created, ended, kernel, user;
    if (GetThreadTimes(thread, &created, &ended, &kernel, &user)) {
      const auto ms = [](const FILETIME& t) { return ((uint64_t{t.dwHighDateTime} << 32) | t.dwLowDateTime) / 10000; };
      stack.cpu_ms = ms(kernel) + ms(user);
    }
    Walk(thread, stack);
    CloseHandle(thread);
  }
  CloseHandle(snapshot);
  return stacks;
}

inline std::string GetModule(DWORD64 address) {
  HMODULE module = nullptr;
  if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                          reinterpret_cast<LPCWSTR>(address), &module))
    return "?";
  char path[MAX_PATH] = {};
  const DWORD length = GetModuleFileNameA(module, path, MAX_PATH);
  std::string name(path, length);
  if (const size_t slash = name.find_last_of("\\/"); slash != std::string::npos) name.erase(0, slash + 1);
  char text[32];
  std::snprintf(text, sizeof(text), "+0x%llx",
                static_cast<unsigned long long>(address - reinterpret_cast<DWORD64>(module)));
  return name + text;
}

inline std::string GetName(DWORD64 address, bool after_call) {
  alignas(SYMBOL_INFO) char buffer[sizeof(SYMBOL_INFO) + 512] = {};
  auto* symbol = reinterpret_cast<SYMBOL_INFO*>(buffer);
  symbol->SizeOfStruct = sizeof(SYMBOL_INFO);
  symbol->MaxNameLen = 512;
  DWORD64 offset = 0;
  // The address after a call can belong to the next function.
  if (!SymFromAddr(GetCurrentProcess(), address - (after_call ? 1 : 0), &offset, symbol)) return {};
  char text[32];
  std::snprintf(text, sizeof(text), "+0x%llx", static_cast<unsigned long long>(offset + (after_call ? 1 : 0)));
  return symbol->Name + std::string(text);
}

// Counts where the threads are, many times in a row. The places that come up most are where the time goes.
class Profile {
 public:
  ~Profile() { Close(); }

  // Looks for the threads that are there now, and starts to count anew.
  void Begin() {
    Close();
    threads_.clear();
    samples_ = 0;
    const HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPTHREAD, 0);
    if (snapshot == INVALID_HANDLE_VALUE) return;
    THREADENTRY32 entry{};
    entry.dwSize = sizeof(entry);
    for (BOOL more = Thread32First(snapshot, &entry); more; more = Thread32Next(snapshot, &entry)) {
      if (entry.th32OwnerProcessID != GetCurrentProcessId() || entry.th32ThreadID == GetCurrentThreadId()) continue;
      const HANDLE handle = OpenThread(THREAD_SUSPEND_RESUME | THREAD_GET_CONTEXT | THREAD_QUERY_INFORMATION,
                                       FALSE, entry.th32ThreadID);
      if (handle) threads_.push_back({handle, entry.th32ThreadID, GetThreadName(handle), GetCpu(handle), {}});
    }
    CloseHandle(snapshot);
    start_ = GetTickCount64();
  }

  void Sample() {
    ++samples_;
    for (Thread& thread : threads_) {
      Stack stack;
      Walk(thread.handle, stack);
      if (stack.count) ++thread.places[std::vector<DWORD64>(stack.frames, stack.frames + stack.count)];
    }
  }

  // The names need SymInitialize.
  void Write(std::FILE* file) const {
    const uint64_t ms = std::max<uint64_t>(GetTickCount64() - start_, 1);
    std::fprintf(file, "\n######## %llu ms, %u samples\n", static_cast<unsigned long long>(ms), samples_);
    for (const Thread& thread : threads_) {
      const uint64_t cpu = GetCpu(thread.handle) - thread.cpu;
      std::fprintf(file, "\n==== thread %lu '%s', %llu%% of a core\n", thread.id, thread.name.c_str(),
                   static_cast<unsigned long long>(cpu * 100 / ms));
      std::vector<std::pair<unsigned, const std::vector<DWORD64>*>> order;
      for (const auto& [frames, count] : thread.places) order.emplace_back(count, &frames);
      std::sort(order.begin(), order.end(), [](const auto& a, const auto& b) { return a.first > b.first; });
      // A thread that hardly works shows only its main place.
      const size_t most = cpu * 100 / ms < 2 ? 1 : 12;
      for (size_t i = 0; i < std::min(order.size(), most); ++i) {
        std::fprintf(file, "%5.1f%%", 100.0 * order[i].first / samples_);
        for (size_t f = 0; f < order[i].second->size(); ++f) {
          const DWORD64 address = (*order[i].second)[f];
          const std::string name = GetName(address, f != 0);
          std::fprintf(file, " < %s", name.empty() ? GetModule(address).c_str() : name.c_str());
        }
        std::fputc('\n', file);
      }
      if (most == 1) continue;
      // The same samples by function: where the thread was, and which functions it was in on the way there.
      std::map<std::string, std::pair<unsigned, unsigned>> functions;
      for (const auto& [frames, count] : thread.places) {
        std::map<std::string, bool> seen;
        for (size_t f = 0; f < frames.size(); ++f) {
          std::string name = GetName(frames[f], f != 0);
          name = name.empty() ? GetModule(frames[f]) : name.substr(0, name.rfind("+0x"));
          if (f == 0) functions[name].first += count;
          if (!std::exchange(seen[name], true)) functions[name].second += count;
        }
      }
      for (const bool inside : {true, false}) {
        std::vector<std::pair<unsigned, std::string>> list;
        for (const auto& [name, counts] : functions) list.emplace_back(inside ? counts.first : counts.second, name);
        std::sort(list.rbegin(), list.rend());
        std::fputs(inside ? "in it:" : "in it or what it calls:", file);
        for (size_t i = 0; i < std::min<size_t>(list.size(), 25) && list[i].first; ++i)
          std::fprintf(file, " %s %.1f%%,", list[i].second.c_str(), 100.0 * list[i].first / samples_);
        std::fputc('\n', file);
      }
    }
    std::fflush(file);
  }

 private:
  struct Thread {
    HANDLE handle;
    DWORD id;
    std::string name;
    uint64_t cpu;
    std::map<std::vector<DWORD64>, unsigned> places;
  };

  static uint64_t GetCpu(HANDLE thread) {
    FILETIME created, ended, kernel, user;
    if (!GetThreadTimes(thread, &created, &ended, &kernel, &user)) return 0;
    const auto ms = [](const FILETIME& t) { return ((uint64_t{t.dwHighDateTime} << 32) | t.dwLowDateTime) / 10000; };
    return ms(kernel) + ms(user);
  }

  void Close() {
    for (Thread& thread : threads_) CloseHandle(thread.handle);
  }

  std::vector<Thread> threads_;
  unsigned samples_ = 0;
  uint64_t start_ = 0;
};

inline bool StartNames() {
  SymSetOptions(SYMOPT_UNDNAME | SYMOPT_DEFERRED_LOADS | SYMOPT_FAIL_CRITICAL_ERRORS);
  return SymInitialize(GetCurrentProcess(), nullptr, TRUE);
}

// Writes the addresses first, because looking up the names can take long or fail.
inline void WriteStacks(std::FILE* file, const std::vector<Stack>& now, const std::vector<Stack>& later) {
  const auto print = [file, &now, &later](bool names) {
    for (size_t i = 0; i < now.size(); ++i) {
      const Stack& stack = now[i];
      const Stack* second = nullptr;
      for (const Stack& other : later)
        if (other.thread == stack.thread) second = &other;
      std::fprintf(file, "\nthread %lu '%s'", stack.thread, stack.name.c_str());
      if (second)
        std::fprintf(file, ", worked %llu ms in the last second",
                     static_cast<unsigned long long>(second->cpu_ms - stack.cpu_ms));
      std::fputc('\n', file);
      for (size_t f = 0; f < stack.count; ++f) {
        std::fprintf(file, "  %s", GetModule(stack.frames[f]).c_str());
        if (names) std::fprintf(file, "  %s", GetName(stack.frames[f], f != 0).c_str());
        std::fputc('\n', file);
      }
    }
    std::fflush(file);
  };
  std::fputs("\n==== Places ====\n", file);
  print(false);
  if (StartNames()) {
    std::fputs("\n==== The same with names ====\n", file);
    print(true);
    SymCleanup(GetCurrentProcess());
  }
}

}  // namespace madden25::freeze

#endif  // _WIN32
