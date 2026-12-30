# madden25 - ReXGlue Recompiled Project
#
# The SDK package provides rexglue_project and the rexglue_setup_* functions.

cmake_minimum_required(VERSION 3.25)
project(madden25 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

if (REXSDK_DIR)
  add_subdirectory("${REXSDK_DIR}" rexglue-sdk)
else ()
  find_package(rexglue 0.15.0 REQUIRED CONFIG)
endif ()
rexglue_project(madden25 OUTPUT_DIR generated/default)

# Host sources. src/main.cpp stays on the executable.
set(MADDEN25_HOST_SOURCES src/madden25_achievement.cpp src/madden25_crash.cpp src/madden25_discord.cpp src/madden25_firstperson.cpp src/madden25_fps.cpp
    src/madden25_freeze.cpp src/madden25_hooks.cpp src/madden25_keys.cpp src/madden25_menu.cpp src/madden25_recomplauncher.cpp src/madden25_replay.cpp
    src/madden25_status.cpp src/madden25_textures.cpp src/madden25_unlock.cpp)

# OBJECT and never STATIC, an archive drops the REX_EXPORT symbols.
add_library(madden25_common OBJECT ${MADDEN25_HOST_SOURCES})
rexglue_setup_host_library(madden25_common)

if (WIN32)
  add_executable(madden25 WIN32 src/main.cpp)
else ()
  add_executable(madden25 src/main.cpp)
endif ()

rexglue_setup_target(madden25)
target_link_libraries(madden25 PRIVATE madden25_common)
if (WIN32)
  # The icon, made from src/madden25.ico with: 1 ICON "madden25.ico" and llvm-rc /no-preprocess. Ready-made,
  # because the portable build tools cannot be relied on for it.
  target_link_libraries(madden25 PRIVATE dbghelp "${CMAKE_CURRENT_SOURCE_DIR}/src/madden25.res")
endif ()
