# SDK patches

All changes to ReXGlue v0.15.0 live in one file, `rexglue-v0.15.0.diff`. `tools\2-build-sdk.ps1`
applies it. `rexglue-v0.15.0-linux.diff` comes on top of it on Linux only, see 21. For each change, this page records the symptom, the evidence, the result and the files.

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
- **Update:** effects stop between scenes, so every new play copied all of them again, about 20 images in
  one frame. At 1440p that froze the game for 0.1 s (run-20261221-204717: 8.1 freezes over 50 ms per
  minute, at 720p 0.8). A range that repeated for 60 frames, or that is resolved 8 times in one frame,
  now stays an effect until it is unused for 3,600 frames. On the recorded list the largest copy in
  play falls from 54 MB to 5 MB. Not yet measured in the game.
- **Update 2:** white dots on the Steelers' helmets in Baltimore. With `full` they are right
  (run-20261222-141745). While a game loads, Madden makes 12 sets of 512x512 images in one place, one set
  per frame, and the copies stopped after 8. Now only images with the shape of the screen stop after 8
  frames. All others are copied until they have repeated for 60 frames, and count as new after 300 frames
  without use. On the recorded list all 12 sets are copied, in 0.9 s in total, and the largest copy in play
  stays at 5 MB. The user confirmed the helmets in the game. The broken crowd is another fault, see 9.
- **Update 3:** at 120 FPS, 11.5 % of the time in play was spent at 59 FPS (run-20261227-213151, 1440p). The game waited for the GPU in
  streaks of 59, 119 or 237 frames, about one for each play. The crowd (2048x256 and three smaller levels) is made every second or fourth
  frame. It was forgotten after 300 frames, which is 2.5 s at 120 FPS, and its number of bytes changes a little between plays, so it
  counted as a new image and was copied 60 times again. Now an image is known by its place and its shape, an effect is remembered for
  3,600 frames, and after that it is copied 8 times and not 60. On the two recorded lists the frames with a copy fall from 976 to 386
  and from 638 to 505, and only the crowd and two images of at most 96x45 are copied less. Not measured in the game yet.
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

## 6. Closing a menu froze the game
- **Symptom:** "Close" in the F1 menu made Windows report that the game does not respond
  (run-20261221-211131).
- **Cause:** a game thread that reads the pad holds the input lock while the SDL driver waits for the UI
  thread to pump events. `InputSystem::ReleaseUIBlock` runs on the UI thread when a menu that blocks
  the game's input closes, and it waited for the same lock.
- **Change:** it no longer takes the lock. The next read of each pad ignores the buttons that were held
  when the menu closed, as before.
- **Result:** reproduced on Linux with a thread that reads the pad: the program hangs without the
  change. With it, 25 menus opened and closed. A new test fails without the change, and all 41 input
  tests pass with it. In the game, the user closed the menu without a freeze (run-20261221-211841).
- **Files:** `src/hid/input_system.cpp`, `tests/unit/hid/input_system_test.cpp`, `input_harness.h`

## 7. Close button on the settings and achievements windows
The windows that F4 and F7 open had no close button, and a player could not find out how to close them.
Both now have one in the title bar. Tested on Linux by clicking it with the pad being read.
Files: `src/ui/overlay/settings_overlay.cpp`, `achievement_overlay.cpp`.

## 8. A program can see and change textures before they are used
`IGraphicsSystem::SetTextureLoadListener` sets an object that is called before a changed 2D texture is read from guest memory, and once at the start of each frame. `src/madden25_keys.cpp` uses it to find
the pictures of the Xbox buttons and to put the player's keyboard keys in their place. Nothing changes while no
listener is set. Tested on Linux with three recordings of the
game, 2,091 textures: it changed 18 single button pictures and the sheet with all buttons of a match, and no
others. Turning the option off gave the original bytes back. The single pictures were found in the game
(run-20261222-005653), and the keys of the sheet showed over the receivers before the snap.
Files: `include/rex/gpu/graphics_system.h`, `src/gpu/graphics_system.h`,
`src/gpu/xenos/pipeline/texture/cache.cpp`, `src/gpu/xenos/shared_memory.h`.

## 9. The crowd breaks in later games at a higher draw resolution
- **Symptom:** parts of the crowd flicker, turn grey or disappear, mostly from the second or third game of
  a session on, above 720p, when the GPU needs all of its time. With 60 FPS in the F1 menu it stopped.
- **Evidence:** Madden draws its crowd into a 2048x256 image and makes three smaller levels from it with
  one draw and one resolve each. Two runs recorded every level. The image and its first smaller level were
  right in all frames. The second level was grey, empty or a wrong piece, and the third is made from it.
  Shaders, state, textures and constants of the draws were the same in good and bad frames.
- **Cause:** not known. It can be in the SDK or in the graphics driver. Barriers for all resources, setting
  all state or the render targets again, and resolves through the EDRAM buffer did not stop it.
- **Change:** at a scaled resolution, a draw that makes a smaller level of a resolved texture begins a new
  submission. It does not wait for the GPU. Direct3D 12 only. In Madden these are three draws in a frame.
- **Result:** frames with a wrong second level in two broken games: 599 of 1,348 without the change and 0 of
  1,028 with it (run-20261222-171639), then 1,323 of 1,721 and 0 of 1,709 (run-20261222-172718). In the
  second run a frame took 8.57 ms without it and 8.64 ms with it. Measured on an RTX 5070 Ti only, with a
  test build that chose the three draws by the address of the image. The rule in this patch has unit tests. The
  user played with it at 1440p and 120 FPS and saw no broken crowd.
- **Files:** `src/gpu/xenos/mip_draw.h`, `d3d12/command_processor.*`, `pipeline/texture/cache.h`,
  `tests/unit/gpu/mip_draw_test.cpp`

## 10. Draw resolution scale of 3/2, real 1080p
- **Why:** the SDK only has whole scales, so 1080p was drawn at 1440p and cost as much.
- **Change:** `gpu.resolution_scale_three_halves` draws at 1920x1080. Direct3D 12 with host render targets
  only. A `DrawScale` type replaces the whole numbers. Copies to and from scaled memory have shaders of their
  own, because spans of 8 pixels do not fit EDRAM tiles of 120x24 samples. A texture tile of 32x32 pixels is
  stored as 48x48. Sources and how to build the shaders: `src/gpu/xenos/shaders/three_halves`.
- **Tests:** the compiled copy and load shaders gave the right pixels in 1,312 cases on a software GPU (all
  sample counts, formats of 8 to 128 bits, odd offsets, 3D). Whole scales use the same shaders as before.
- **In the game:** one run of three minutes on an RTX 5070 Ti at 120 FPS started, played and closed normally
  (run-20261223-011942). In two stretches with nearly the same number of draws and vertices a frame took the GPU 7.1 ms at 1080p and
  8.0 to 8.6 ms at 1440p (run-20261222-172718, a test build with extra checks). An estimate, not a recorded comparison.
- **Not known:** if every picture is right. Positions of odd guest pixels fall between host
  pixels at this scale.

## 11. Presents that do not wait for the monitor
- **Why:** `gpu.vsync=false` also gives the guest 1,000 vertical blanks per second and ignores
  `gpu.vblank_rate`, which the 90 and 120 FPS modes need.
- **Change:** `gpu.host_vsync=false` only stops the wait for the monitor when presenting. It can change while the game runs.
  Without vsync, paints on the UI thread no longer wait for a DXGI vertical blank. That wait held them to the
  monitor's rate, because the overlay layer always exists. Paints without a new guest frame keep their own limit of 60 per second.
- **Tests:** the setting, the F1 menu and the launcher on Linux, a syntax check for Windows. Not tested on a
  slow monitor with Direct3D 12 yet.
- **Files:** `include/rex/gpu/graphics_system.h`, `src/gpu/xenos/xenos_graphics_driver_base.*`, `src/gpu/xenos/host/presenter.*`

## 12. Other buttons on the controller
- **Why:** players want to choose the buttons, and the SDK can only do that for the keyboard.
- **Change:** `hid.pad_buttons`, such as `PadA=PadB,PadB=PadA`, swaps buttons and triggers of the controllers. The
  keyboard does not follow it. `GetHeldPadInputs` tells a menu which buttons are down on the controller itself. It takes no
  lock, because a game thread can hold the one of the input while it waits for the UI thread.
- **Tests:** three new unit tests. All 115 input tests pass on Linux.
- **Files:** `src/hid/pad_buttons.h` (new), `src/hid/input_system.cpp`, `include/rex/hid/input_system.h`

## 13. New pipelines are made side by side
- **Why:** with `gpu.xenos.async_shader_compilation=false`, which the game needs, the SDK made each pipeline on the graphics
  thread, one after the other. The first match on a new PC stopped for 5.0 and 6.9 s with 121 of them.
- **Change:** the creation threads make them while the graphics thread goes on recording. The end of the submission waits for
  them, so no draw is left out. The log says how much work it was and how long it waited.
- **Tests:** a syntax check for Windows only. Not measured yet.
- **Files:** `src/gpu/xenos/d3d12/pipeline_cache.*`, `src/gpu/xenos/d3d12/command_processor.cpp`

## 14. A check for textures that missed a write
- **Why:** a letter of a player's name is sometimes wrong. The game writes its letters into small linear textures with the processor.
  An old copy on the graphics card was one possible cause.
- **Change:** the texture cache keeps a copy of up to 16 linear 8_8_8_8 textures of at most 256 KB, and compares them with guest memory
  every 16 frames. One that differs without being marked as changed is logged and loaded again.
- **Tests:** a unit test with a write that the watch does not see. The normal path had no old copy in 174,634 loads on Linux, with three
  threads writing. In the game the message never came, so this did not fix the letters.
- **Files:** `src/gpu/xenos/pipeline/texture/cache.*`, `src/gpu/xenos/shared_memory.*`, `tests/unit/gpu/texture_cache_test.cpp`

## 15. Texture numbers are marked as different between draws
- **Symptom:** a letter of a player's name flickers. It shows what another sheet of letters has at the same place.
- **Evidence:** in a clip, the good "V" is at (127, 200) of one sheet and the broken one at (129, 198) of another. In 120 recorded frames the game
  sent every letter with the right sheet, and no command changed after it was read. The engine's steps for it were read and are right.
- **Possible cause:** with bindless resources a shader finds its texture by a number, and the bytecode says that the number is the same for everything
  that runs together. When a GPU runs small draws that follow each other together, one can get the texture of the other.
- **Change:** the texture and sampler numbers have the mark of `NonUniformResourceIndex`. Direct3D 12 only. A unit test checks the bytecode.
- **Result:** not a full fix. The letters were wrong in 41 % of the frames of a clip before, then right in several matches, and wrong again in
  run-20261227-223817, on one PC (RTX 5070 Ti). Whether it helps at all is open. With
  `gpu.d3d12.bindless=false` a whole match was clean (run-20261227-231633), at the same speed or better. 0.3.0-beta.3 set that for everyone.
- **Update:** an RTX 4080 (driver 32.0.16.1714) shows every match purple and speckled with `bindless=false`, also after a restart, and right
  colors with only that setting back at true. The settings are the same as on the RTX 5070 Ti (driver 32.0.16.2147), which has no purple. The cause is
  not known: card, driver or engine. `tools/4-boot.ps1` leaves it at true again, so this patch works in the game again and wrong letters
  can come back.
- **Files:** `src/gpu/xenos/format/dxbc.h`, `src/gpu/xenos/pipeline/shader/dxbc_translator_fetch.cpp`, `tests/unit/gpu/dxbc_operand_test.cpp`

## 16. Unchanged vertices are not sent to the graphics card in every frame
- **Symptom:** at 1440p and 120 FPS, 16 to 25 % of the frames in play are late (run-20261228-003138, -003648, -004248), and the thread that
  records the draws is never idle.
- **Evidence:** a frame uploads about 12 MB in 900 to 1,000 pieces, but only 6 or 7 writes of the game are seen in it, which can
  invalidate at most 256 KB each. `clear_memory_page_state` marks everything that the processor wrote as old at the end of each frame.
- **Change:** `gpu.xenos.clear_memory_page_state_frames` spreads that over a number of frames, 60 in `tools/4-boot.ps1`. A write that the
  engine sees is still uploaded at once. One that it missed would show for at most about half a second at 120 FPS.
  The default of the engine stays 1, every frame.
- **Tests:** four unit tests with a stand-in for the graphics card. In a match at 1440p (run-20261228-013230) a frame uploads 0.7 MB in 51
  pieces, 119.5 FPS instead of 101.5, 1.7 % of the frames late instead of 25.7 %. The picture looked right.
- **Files:** `src/gpu/xenos/shared_memory.*`, `xenos_settings.h`, `d3d12/command_processor.cpp`, `vulkan/command_processor.cpp`,
  `tests/unit/gpu/shared_memory_refresh_test.cpp`

## 17. A late frame does not wait for a whole blank
- **Symptom:** the frames of 120 FPS take 8.3, 12.5, 16.7 or 20.8 ms and nearly never anything between.
- **Cause:** the game shows a picture at a vertical blank, and the launcher and the F1 menu asked for 240 of them per second. A picture that
  was a little late waited 4.2 ms for the next one. They now ask for 960 at 120 FPS, the most that is a multiple of the frame rate.
  At 60 FPS the launcher and the menu left the 60 blanks of the game, so there a late picture would wait 16.7 ms. They ask for 960 there
  too now, and for 990 at 30. In the menu at 60 FPS the game used 1.17 processor cores before (sixty-120630-N1) and 0.31 now
  (sixty-120721-N2), at the same speed.
  With a graphics card that is 4 % too slow (menu at scale 7, 80 FPS wanted), one blank per picture shows 4 to 5 % of the pictures twice
  as long, and 960 blanks none (eighty-125022-O1 to eighty-125243-O2). The average is the same, 76 to 77 FPS.
- **Change:** in the engine, the wait for the blank looked at its value at most once per millisecond. The blank wakes it now.
  The new counter `cp_wait_us` in `frames.csv` is the time in these waits, so it shows how much of a frame is work.
- **Tests:** in the same match `cp_wait_us` is practically 0, so the gain comes from the 960 blanks, not from the wake.
- **Files:** `src/gpu/xenos/command_processor.*`, `xenos_counters.h`, `xenos_graphics_driver_base.cpp`, and here `src/madden25_menu.cpp`,
  `launcher/Core.cs`

## 18. Timers for the thread that records the draws
- **Symptom:** in the scene before a match a frame often takes 13 or 21 ms, and no counter covers the time (run-20261228-013230).
- **Change:** new counters in `frames.csv`. `cp_cpu_us` is the time that the thread really ran. `cp_interrupt_us` is in the game's own
  interrupt code, `cp_record_us` in writing the command list, `cp_submit_us` in handing it to Windows, `cp_present_us` in handing over the
  finished picture. `ui_present_us` is the window thread in Present.
- **Files:** `src/gpu/xenos/xenos_counters.h`, `command_processor.cpp`, `d3d12/command_processor.cpp`, `host/presenter.cpp`,
  `host/d3d12/d3d12_presenter.cpp`

## 19. Showing a picture does not hold up the drawing
- **Symptom:** a menu with 171 draws runs at 87 FPS for a while and then at 120 with nothing changed (scene-020310-A). It depends on what
  Windows does with the window, not on the game.
- **Evidence:** in the slow part the thread that records the draws works 0.6 ms per frame and spends 10.8 ms in `ExecuteCommandLists`. At
  the same time the window thread spends 11.2 ms in `Present`. Both use the same queue.
- **Change:** the window thread waits on the swap chain's frame latency object before it starts a picture, so `Present` has nothing left to
  wait for. V-Sync stays as it was. `ui_latency_wait_us` in `frames.csv` is that wait.
- **Tests:** the slow state came back in the menu for 14 s (scene-021013-A). The game stayed at 120.3 FPS, 0.1 % late instead of 57 %.
  The screen still got only 83 pictures per second, and only while another program was in front. Direct3D 12 only.
- **Files:** `src/gpu/xenos/host/d3d12/d3d12_presenter.*`, `src/gpu/xenos/xenos_counters.h`

## 20. The frame log is written by its own thread
- **Symptom:** single frames of 0.1 to 1 s, in menus and in play, in which the thread that records the draws does nothing and no counter
  covers the time. The game's own threads go on.
- **Change:** that thread also wrote `frames.csv`, so a busy disk stopped it. A thread of its own writes the rows now, twice a second. A
  crash loses the last half second. New counters: `cp_swap_us` for the whole hand-over, `cp_frame_end_us` for the end of the frame.
- **Tests:** the unit tests of the frame log. In 6.2 minutes of the menu no frame took more than 100 ms, where 0.9 per minute were usual.
  The disk is a hard disk, and slow writes to it still happened in that time without a late frame. Not measured in a match yet.
- **Files:** `src/base/perf/counter.cpp`, `src/gpu/xenos/command_processor.cpp`, `xenos_counters.h`

## 21. Linux: copies to guest memory with Vulkan
This one is in `rexglue-v0.15.0-linux.diff`, which `tools/linux.py` applies after the other file. The engine for Windows stays the same, so
nobody there has to build it again.

- **Why:** the Direct3D 12 parts of 3, 4 and 5 were missing in the Vulkan driver. `readback_resolve=auto` waited for the graphics card like
  `full`, and above 720p the field would be colored noise.
- **Change:** the Vulkan driver uses the same rule for `auto`, and copies the scaled range and picks the pixels on the CPU with
  `DownscaleResolveRegion`. `resolution_scale_three_halves` draws at 2x2, because its shaders exist for Direct3D 12 only.
- **Also:** images with 10 bits for each color (`k_2_10_10_10`) were kept with 8, unlike in Direct3D 12. That loses the low bits when the game reads
  the same memory in another format. Found by reading the code, not by a fault in the picture.
- **Purple matches:** the first tester (RTX 4060) and an RTX 5070 Ti with `--gpu.driver=vulkan` on Windows showed matches in violet with dots.
  The tone mapping shader reads a 3D color table with explicit gradients, and one pixel of every 2x2 block came back with two color channels at 0.
  It looks like a fault in the NVIDIA driver, which is not proven. For 3D images, the shader now calculates the mip level from the same gradients
  and reads with that level. On the RTX 5070 Ti, blocks with a bad pixel went from 92.3 % to 0.6 % (Direct3D 12: 0.4 %, from edges in the picture).
- **Not in Vulkan:** 9, 13, 15, 18 and 19.
- **Tests:** it builds on Ubuntu 24.04 with Clang 20. The purple fix is checked with Vulkan on Windows, not on Linux yet.
  The pixels above 720p are not checked.
- **Files:** `src/gpu/xenos/vulkan/command_processor.*`, `texture_cache.cpp`, `render_target_cache.cpp`,
  `src/gpu/xenos/pipeline/shader/spirv_translator_fetch.cpp`
