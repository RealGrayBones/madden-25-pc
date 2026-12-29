// madden25 - ReXGlue Recompiled Project

#include <utility>

#include <rex/app/title_app.h>
#include <rex/platform/process.h>

#include "generated/default/madden25_init.h"
#include "madden25_achievement.h"
#include "madden25_crash.h"
#include "madden25_discord.h"
#include "madden25_fps.h"
#include "madden25_freeze.h"
#include "madden25_keys.h"
#include "madden25_menu.h"
#include "madden25_recomplauncher.h"
#include "madden25_replay.h"
#include "madden25_status.h"
#include "madden25_textures.h"

class Madden25App : public rex::app::TitleApp {
 public:
  Madden25App() : TitleApp("madden25", GetRecompiledModule()) {}

 protected:
  rex::Result<void> OnConfigure(rex::SettingsRegistry& settings) override {
    settings_ = &settings;
    if (auto result = TitleApp::OnConfigure(settings); !result) return result;
    if (auto result = madden25::RegisterMenuSettings(settings); !result) return result;
    if (auto result = madden25::RegisterDiscordSettings(settings); !result) return result;
    if (auto result = madden25::RegisterStatusSettings(settings); !result) return result;
    if (auto result = madden25::RegisterCrashSettings(settings); !result) return result;
    if (auto result = madden25::RegisterFreezeSettings(settings); !result) return result;
    if (auto result = madden25::RegisterFpsSettings(settings); !result) return result;
    if (auto result = madden25::RegisterTextureSettings(settings); !result) return result;
    return madden25::RegisterReplaySettings(settings);
  }

  // The engine asks for this right before it installs its crash report, and only takes over the options when that is
  // installed already. So ours goes on top of it now, before the first driver loads, which can crash too.
  rex::platform::CrashReporterOptions GetCrashOptions() override {
    rex::platform::CrashReporterOptions options = TitleApp::GetCrashOptions();
    const bool show_message = std::exchange(options.show_dialog, false);
    options.app_name = "madden25";
    if (rex::platform::InstallCrashReporter(options)) madden25::InstallCrashHelp(show_message);
    return options;
  }

  rex::Result<void> OnInit() override {
    if (auto result = TitleApp::OnInit(); !result) return result;
    madden25::StartDiscord();
    return madden25::AddMenu(GetUI());
  }

  rex::Result<void> OnTitleLaunch(rex::kernel::TitleRuntime& title) override {
    madden25::DumpStatusTexts(title);
    // Before the key icons, which begin to look at the textures.
    madden25::StartTextures();
    if (settings_) madden25::StartKeyIcons(*settings_);
    madden25::RemoveUnavailableAchievements(title);
    if (settings_) madden25::StartAchievementSound(title, *settings_);
    madden25::StartRecompLauncher(title);
    madden25::StartFreezeReport();
    return TitleApp::OnTitleLaunch(title);
  }

  void OnTitleUnload(rex::kernel::TitleRuntime& title) override {
    madden25::StopAchievementSound();
    madden25::StopRecompLauncher();
    TitleApp::OnTitleUnload(title);
  }

  void OnShutdown() override {
    madden25::StopFreezeReport();
    madden25::StopKeyIcons();
    madden25::StopDiscord();
    TitleApp::OnShutdown();
  }

  void OnRegisterModules(std::vector<rex::IModule*>& modules) override {
    TitleApp::OnRegisterModules(modules);
    modules.push_back(madden25::GetReplayModule());
  }

 private:
  rex::SettingsRegistry* settings_ = nullptr;
};

REX_TITLE_APP(Madden25App)
