// Saves the game's textures as .dds files, and shows the player's own in their place.
#pragma once

#include <rex/gpu/graphics_system.h>
#include <rex/result.h>
#include <rex/settings_registry.h>

namespace madden25 {

rex::Result<void> RegisterTextureSettings(rex::SettingsRegistry& settings);

// Reads the names of the player's textures. Before the game draws.
void StartTextures();

// For each texture before the graphics card gets it, on the graphics thread. It can change the game's memory.
void SeeTexture(const rex::gpu::TextureLoad& load, rex::IPhysicalMemory& memory, rex::gpu::LargerTexture* larger);

}  // namespace madden25
