# SDK patches

All changes to ReXGlue v0.15.0 live in one file, `rexglue-v0.15.0.diff`. `tools\2-build-sdk.ps1`
applies it. For each change, this page records the symptom, the evidence, the result and the files.

## 1. Keep the function after an adjustor thunk

- **Symptom:** the game aborts during its intro.
- **Evidence:** run-20261221-180326 logs `Call to invalid or unregistered function at guest address
  0x82551170`. The generated `sub_82551168` holds `addi r3,r3,-16`, `b 0x82551170`, and then the body
  of the function at 0x82551170, which had no entry of its own.
- **Cause:** discovery followed the thunk's jump to the next word and took the target as part of the
  thunk.
- **Change:** an `addi` on r3 or r4 followed by a jump of 4 bytes, in a function with no known size,
  ends there, and the word after it starts a function.
- **Result:** two new unit tests fail without the change and pass with it. The other recompiler tests
  give the same results with and without it. In the game, the
  abort is gone (run-20261221-181458).
- **Files:** `src/codegen/phase_discover.cpp`, `tests/unit/codegen/gap_fill_test.cpp`

## 2. Mip layout of stacked and 3D textures

- **Symptom:** jersey numbers change with distance. A 5 reads 3 farther away and 1 beyond that.
- **Evidence:** run-20261221-185900 captured the digits, a stack of 10 images of 256x256. The smaller
  copies decode as 0 to 9 only when each level has room for 12 layers. The SDK assumed 10, so level 2
  was off by 2 digits and level 3 by 4. The room between the addresses of 4 captured textures (10, 38
  and 2 layers, and a 3D one of depth 16) matches the new rule and not the old one.
- **Change:** each mip level of a stacked texture takes a multiple of 4 layers, and the depth of a 3D
  texture halves with each level. Cubes are unchanged, since no cube was captured.
- **Result:** 8 checks fail without the change and pass with it. The user confirmed the numbers in the game.
- **Files:** `src/xenos/texture_layout.cpp`, `tests/unit/gpu/texture_layout_test.cpp`
- **Upstream:** the `main` branch still had the old rule on 2026-12-21.

## 3. `gpu.xenos.readback_resolve = auto`

- **Symptom:** drops to 30 fps in plays. `full` waits 7 to 10 ms per frame for the GPU.
- **Evidence:** in run-20261221-185900, 121,613 copies cost 56 s of waiting. Nearly all of it is images
  that the game renders again every frame. The textures that need the copy are made once.
- **Change:** a new mode that copies like `full`, but stops for a memory range after 8 frames in a row
  (gaps of up to 16 frames allowed). Direct3D 12 only. On Vulkan it acts like `full`.
- **Result:** replayed on the recorded list, 2,068 copies and 0.66 s remain. Unit tests cover the rule.
  In run-20261221-190834 the GPU wait is 0 ms, and plays with 1,800 to 1,960 draws hold 60 fps.
- **Files:** `src/gpu/xenos/resolve_recurrence.h`, `command_processor.*`, `xenos_settings.h`,
  `d3d12/command_processor.*`, `tests/unit/gpu/resolve_recurrence_test.cpp`, `tests/unit/CMakeLists.txt`

## 4. Copies to guest memory at a higher draw resolution
With `gpu.resolution_scale_x` or `_y` above 1, `readback_resolve` wrote scrambled pixels to guest
memory. In Madden the field is made from such images, so it was colored noise. Two causes:

- `resolve_downscale.cs.hlsl` expects the host pixels of one guest pixel next to each other. The
  `resolve_full_*_scaled` shaders store strips as wide as a guest run (16 bytes, or 8 pixels of
  8 bits), one strip after the other.
- The copy began at the base of the destination, also when the resolve began further into it.

The Direct3D 12 driver now copies the scaled range and picks the pixels on the CPU with
`DownscaleResolve` in `src/gpu/xenos/scaled_resolve_layout.h`. The shader is no longer used there. A
corrected shader would copy less, but it needs a Windows shader compiler. The Vulkan driver has the
same fault and is not changed. Test: `scaled_resolve_layout_test.cpp`, all scales from 1 to 7.
Only the pixels that the resolve wrote are copied to guest memory.

## 5. Compressed textures in resolved memory at a higher draw resolution
Madden draws the DXT1 blocks of the field as pairs of plain 32 bit pixels, then uses that memory as a
DXT1 texture. With scaling, the SDK loaded such a texture from scaled memory, where the pixels are
repeated and stored in another order, so the two halves of a block did not come from the same block.

- `TextureCache::FindOrCreateTexture` no longer takes compressed textures from scaled memory.
- A scaled resolve marks shared memory as current but does not write it. After a readback,
  `SharedMemory::ReloadRange` makes the next use load the result from guest memory.

This needs `readback_resolve` on. Tests: `scaled_resolve_layout_test.cpp`.
