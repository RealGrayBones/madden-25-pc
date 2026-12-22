#include "madden25_replay.h"

#include <array>
#include <chrono>
#include <memory>
#include <mutex>
#include <optional>
#include <string>

#include <rex/app/app.h>
#include <rex/driver_context.h>
#include <rex/driver_module.h>
#include <rex/driver_registration.h>
#include <rex/gpu/graphics_system.h>
#include <rex/hid/input_driver.h>
#include <rex/hid/input_system.h>
#include <rex/kernel/types/status.h>
#include <rex/logging/log_category.h>
#include <rex/ppc/hook.h>
#include <rex/xam/input.h>

#include "madden25_keys.h"
#include "madden25_status.h"
#include "replay_core.h"

namespace madden25 {
namespace {

using rex::hid::PadState;

class ReplaySettings final : public rex::SettingOwner {
 public:
  ReplaySettings() : SettingOwner("replay") {}
  REX_SETTING(std::filesystem::path, record, "", "Write controller 0 to this file",
              rex::kInitOnly);
  REX_SETTING(std::filesystem::path, play, "",
              "Play this recording. Needs hid.drivers=replay and hid.background_input=true",
              rex::kInitOnly);
  REX_SETTING(bool, exit_at_end, true, "Close the game when the recording ends", rex::kInitOnly);
};

ReplaySettings& Settings() {
  static ReplaySettings settings;
  return settings;
}

// The position in the recording, shared by the game's input call and the driver. The input system
// calls the driver under its own lock, so never call the input system with this mutex held.
struct Session {
  std::mutex mutex;
  bool started = false;
  bool ended = false;
  uint64_t reads = 0;
  std::chrono::steady_clock::time_point start;
  replay::Writer writer;
  std::optional<replay::Player> player;
};

Session& GetSession() {
  static Session session;
  return session;
}

uint64_t GetFrame() {
  rex::gpu::IGraphicsSystem* graphics = REX_GRAPHICS();
  return graphics ? graphics->GetFrameStats().frame_count : 0;
}

uint64_t GetMilliseconds(const Session& session) {
  return static_cast<uint64_t>(std::chrono::duration_cast<std::chrono::milliseconds>(
                                   std::chrono::steady_clock::now() - session.start)
                                   .count());
}

// Counts one read of controller 0 by the game and moves the playback to it.
replay::Entry BeginRead() {
  Session& session = GetSession();
  replay::Entry now;
  now.frame = GetFrame();
  bool exit = false;
  {
    std::lock_guard lock(session.mutex);
    if (!session.started) {
      session.started = true;
      session.start = std::chrono::steady_clock::now();
      if (const std::filesystem::path path = Settings().record.Get(); !path.empty()) {
        if (session.writer.Open(path)) {
          REXLOG_INFO("Replay: recording controller 0");
        } else {
          REXLOG_ERROR("Replay: cannot create the recording");
        }
      }
    }
    now.read = session.reads++;
    now.ms = GetMilliseconds(session);
    if (session.player && !session.ended) {
      if (const replay::Entry* then = session.player->Advance(now.read);
          then && then->read % replay::kKeepAliveReads < 60) {
        REXLOG_INFO("Replay: read {} frame {} (recorded {}) ms {} (recorded {})", now.read,
                    now.frame, then->frame, now.ms, then->ms);
      }
      if (session.player->IsDone()) {
        session.ended = true;
        exit = Settings().exit_at_end.Get();
        REXLOG_INFO("Replay: end of the recording at read {} frame {}", now.read, now.frame);
      }
    }
  }
  if (exit) rex::app::RequestShutdown(0);
  return now;
}

void EndRead(replay::Entry now, const PadState& pad) {
  now.pad = {pad.buttons,  pad.left_trigger, pad.right_trigger, pad.thumb_lx,
             pad.thumb_ly, pad.thumb_rx,     pad.thumb_ry};
  Session& session = GetSession();
  std::lock_guard lock(session.mutex);
  session.writer.Add(now);
}

// XamInputGetState of the SDK (src/xam/xam_input.cpp) with the read of controller 0 counted.
u32 GetInputState(u32 user_index, u32 flags, GuestPtrT<rex::xam::X_INPUT_STATE> out) {
  if ((flags & 0xFF) && (flags & rex::xam::kXInputFlagGamepad) == 0) {
    return rex::kernel::X_ERROR_DEVICE_NOT_CONNECTED;
  }
  const bool first = (user_index & 0xFF) == 0xFF || (flags & rex::xam::kXInputFlagAnyUser);
  const u32 user = first ? 0 : user_index;
  rex::hid::IInputSystem* input = REX_INPUT();
  if (!input || user >= rex::hid::IInputSystem::kMaxUsers) {
    return rex::kernel::X_ERROR_DEVICE_NOT_CONNECTED;
  }
  replay::Entry now;
  if (user == 0) now = BeginRead();
  const auto reading = input->GetState(user);
  if (!reading) {
    return reading.error().category == rex::ErrorCategory::kNotFound
               ? rex::kernel::X_ERROR_DEVICE_NOT_CONNECTED
               : rex::kernel::X_ERROR_FUNCTION_FAILED;
  }
  const PadState& pad = reading->state;
  if (user == 0) {
    EndRead(now, pad);
    PollGameStatus();
    NoteInput(*input, pad);
  }
  if (out) {
    rex::xam::X_INPUT_STATE* state = out;
    state->packet_number = reading->packet;
    state->gamepad.buttons = pad.buttons;
    state->gamepad.left_trigger = pad.left_trigger;
    state->gamepad.right_trigger = pad.right_trigger;
    state->gamepad.thumb_lx = pad.thumb_lx;
    state->gamepad.thumb_ly = pad.thumb_ly;
    state->gamepad.thumb_rx = pad.thumb_rx;
    state->gamepad.thumb_ry = pad.thumb_ry;
  }
  return rex::kernel::X_ERROR_SUCCESS;
}

// One pad that holds what the recording held. The SDK makes the menu keystrokes from it.
class ReplayDriver final : public rex::hid::IInputDriver {
 public:
  std::string_view GetName() const override { return "replay"; }

  rex::Result<void> Initialize(rex::IDriverContext&) override {
    std::string error = "replay.play is not set";
    const std::filesystem::path path = Settings().play.Get();
    auto entries = path.empty() ? std::nullopt : replay::Load(path, error);
    if (!entries) {
      return rex::Err<void>(rex::ErrorCategory::kConfig, "replay: " + error);
    }
    REXLOG_INFO("Replay: playing {} changes, {} reads", entries->size(), entries->back().read);
    Session& session = GetSession();
    std::lock_guard lock(session.mutex);
    session.player.emplace(std::move(*entries));
    return rex::Ok();
  }

  void Shutdown() override {}
  rex::u64 GetDeviceRevision() const override { return 1; }

  void EnumerateDevices(std::vector<rex::hid::PadDevice>& out) override {
    out.clear();
    rex::hid::PadDevice pad;
    pad.id = kPad;
    pad.name = "Replay";
    pad.info.type = rex::hid::PadType::kX360;
    out.push_back(std::move(pad));
  }

  rex::Result<PadState> GetDeviceState(rex::hid::PadDeviceID id) override {
    if (id != kPad) return rex::Err<PadState>(rex::ErrorCategory::kNotFound, "no such pad");
    Session& session = GetSession();
    std::lock_guard lock(session.mutex);
    PadState out;
    if (session.player) {
      const replay::Pad& p = session.player->Current();
      out = {p.buttons, p.lt, p.rt, p.lx, p.ly, p.rx, p.ry};
    }
    return out;
  }

  rex::Result<rex::hid::PadCapabilities> GetDeviceCapabilities(rex::hid::PadDeviceID id) override {
    if (id != kPad) {
      return rex::Err<rex::hid::PadCapabilities>(rex::ErrorCategory::kNotFound, "no such pad");
    }
    rex::hid::PadCapabilities caps;
    caps.supported = {0xF3FF, 0xFF, 0xFF, 0x7FFF, 0x7FFF, 0x7FFF, 0x7FFF};
    caps.motors = {0xFFFF, 0xFFFF};
    return caps;
  }

  rex::Result<void> SetDeviceVibration(rex::hid::PadDeviceID,
                                       const rex::hid::PadVibration&) override {
    return rex::Ok();
  }

 private:
  static constexpr rex::hid::PadDeviceID kPad{1};
};

std::unique_ptr<rex::IDriver> CreateReplayDriver() { return std::make_unique<ReplayDriver>(); }

constexpr std::array<rex::DriverRegistration, 1> kDrivers = {
    rex::DriverRegistration{rex::DriverType::kInput, "replay", {}, &CreateReplayDriver}};

class ReplayModule final : public rex::Module, public rex::IDriverModule {
 public:
  REX_MODULE_NAME("madden25-replay")
  REX_SERVES(::rex::IDriverModule)
  std::span<const rex::DriverRegistration> GetDrivers() const override { return kDrivers; }
};

}  // namespace

rex::Result<void> RegisterReplaySettings(rex::SettingsRegistry& settings) {
  return settings.Register(Settings());
}

rex::IModule* GetReplayModule() {
  static ReplayModule module;
  return &module;
}

}  // namespace madden25

REX_EXPORT(__imp__XamInputGetState, madden25::GetInputState)
