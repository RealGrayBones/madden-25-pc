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

#include <cstdint>
#include <cstdio>
#include <string>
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
        if (names) {
          alignas(SYMBOL_INFO) char buffer[sizeof(SYMBOL_INFO) + 512] = {};
          auto* symbol = reinterpret_cast<SYMBOL_INFO*>(buffer);
          symbol->SizeOfStruct = sizeof(SYMBOL_INFO);
          symbol->MaxNameLen = 512;
          DWORD64 offset = 0;
          // The address after a call can belong to the next function.
          if (SymFromAddr(GetCurrentProcess(), stack.frames[f] - (f ? 1 : 0), &offset, symbol))
            std::fprintf(file, "  %s+0x%llx", symbol->Name, static_cast<unsigned long long>(offset + (f ? 1 : 0)));
        }
        std::fputc('\n', file);
      }
    }
    std::fflush(file);
  };
  std::fputs("\n==== Places ====\n", file);
  print(false);
  SymSetOptions(SYMOPT_UNDNAME | SYMOPT_DEFERRED_LOADS | SYMOPT_FAIL_CRITICAL_ERRORS);
  if (SymInitialize(GetCurrentProcess(), nullptr, TRUE)) {
    std::fputs("\n==== The same with names ====\n", file);
    print(true);
    SymCleanup(GetCurrentProcess());
  }
}

}  // namespace madden25::freeze

#endif  // _WIN32
