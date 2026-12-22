// The launcher's settings file, shared with the launcher (launcher\Core.cs). No SDK types.
#pragma once

#include <filesystem>
#include <fstream>
#include <iterator>
#include <regex>
#include <string>

namespace madden25::launcher_file {

inline std::string Read(const std::filesystem::path& path) {
  std::ifstream in(path, std::ios::binary);
  return {std::istreambuf_iterator<char>(in), std::istreambuf_iterator<char>()};
}

// Returns a text value, or an empty text. Only for values that need no escapes.
inline std::string Get(const std::string& json, const std::string& name) {
  std::smatch match;
  return std::regex_search(json, match, std::regex("\"" + name + "\"\\s*:\\s*\"([^\"\\\\]*)\""))
             ? match[1].str()
             : std::string();
}

// Changes one text value and leaves the rest of the file as it is.
inline std::string Set(const std::string& json, const std::string& name, const std::string& value) {
  std::smatch match;
  const std::string entry = "\"" + name + "\":\"" + value + "\"";
  if (std::regex_search(json, match, std::regex("\"" + name + "\"\\s*:\\s*\"[^\"\\\\]*\"")))
    return match.prefix().str() + entry + match.suffix().str();
  const size_t open = json.find('{');
  if (open == std::string::npos) return "{" + entry + "}";
  const size_t next = json.find_first_not_of(" \t\r\n", open + 1);
  const bool empty = next == std::string::npos || json[next] == '}';
  return json.substr(0, open + 1) + entry + (empty ? "" : ",") + json.substr(open + 1);
}

inline bool Write(const std::filesystem::path& path, const std::string& json) {
  std::filesystem::path next = path;
  next += ".new";
  {
    std::ofstream out(next, std::ios::binary);
    out << json;
    if (!out.flush()) return false;
  }
  std::error_code error;
  std::filesystem::rename(next, path, error);
  return !error;
}

}  // namespace madden25::launcher_file
