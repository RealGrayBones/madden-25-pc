// madden25 - ReXGlue Recompiled Project

#include <rex/app/title_app.h>

#include "generated/default/madden25_init.h"
#include "madden25_replay.h"

class Madden25App : public rex::app::TitleApp {
 public:
  Madden25App() : TitleApp("madden25", GetRecompiledModule()) {}

 protected:
  rex::Result<void> OnConfigure(rex::SettingsRegistry& settings) override {
    if (auto result = TitleApp::OnConfigure(settings); !result) return result;
    return madden25::RegisterReplaySettings(settings);
  }

  void OnRegisterModules(std::vector<rex::IModule*>& modules) override {
    TitleApp::OnRegisterModules(modules);
    modules.push_back(madden25::GetReplayModule());
  }
};

REX_TITLE_APP(Madden25App)
