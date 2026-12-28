// madden25 - ReXGlue Recompiled Project

#include <rex/app/title_app.h>

#include "generated/default/madden25_init.h"
#include "madden25_achievement.h"
#include "madden25_discord.h"
#include "madden25_fps.h"
#include "madden25_freeze.h"
#include "madden25_keys.h"
#include "madden25_menu.h"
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
    if (auto result = madden25::RegisterFreezeSettings(settings); !result) return result;
    if (auto result = madden25::RegisterFpsSettings(settings); !result) return result;
    if (auto result = madden25::RegisterTextureSettings(settings); !result) return result;
    return madden25::RegisterReplaySettings(settings);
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
    if (settings_) madden25::StartAchievementSound(title, *settings_);
    madden25::StartFreezeReport();
    return TitleApp::OnTitleLaunch(title);
  }

  void OnTitleUnload(rex::kernel::TitleRuntime& title) override {
    madden25::StopAchievementSound();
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
