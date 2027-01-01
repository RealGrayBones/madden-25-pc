# Step 4: start the game with logging and per frame timing.
# -Set takes SDK settings for this run only, separated by commas: -Set "name=value,name=value"
# -Record <name> saves the controller input and a copy of the save data to recordings\<name>.
# -Play <name> plays that input on a copy of that save data, then closes the game.
param(
  [ValidateSet('Release', 'RelWithDebInfo', 'Debug')][string]$Config = 'RelWithDebInfo',
  [double]$Seconds = 0,
  [switch]$Trace,
  [string]$Set = '',
  # The launcher passes this. The F1 menu then saves the resolution and display mode in launcher.json.
  [switch]$Launcher,
  # Saves the textures that the game shows as .dds files in mods\saved-textures. They are the game's, so never share them.
  [switch]$SaveTextures,
  [ValidatePattern('^[A-Za-z0-9_-]*$')][string]$Record = '',
  [ValidatePattern('^[A-Za-z0-9_-]*$')][string]$Play = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
$exe = Join-Path $Root "out\build\win-amd64\$Config\madden25.exe"
if (-not (Test-Path $exe)) { throw "Not built yet: $exe" }
$iso = Get-IsoPath

$user = Join-Path $Root 'user'
$recordings = Join-Path $Root 'recordings'
if ($Record -and $Play) { throw 'Use -Record or -Play, not both.' }
if ($Record -and (Test-Path (Join-Path $recordings $Record))) { throw "There is already a recording named $Record. Pick another name." }
if ($Play -and -not (Test-Path (Join-Path $recordings "$Play\input.replay"))) { throw "No recording named $Play." }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$run = Join-Path $Reports "run-$stamp"
New-Item -ItemType Directory -Force -Path $run | Out-Null
# Frame times take about 70 MB an hour, so only the last 10 runs keep theirs. The logs are small and stay.
# Whoever publishes releases has a release folder and keeps everything.
if (-not (Test-Path -LiteralPath (Join-Path $Root 'release'))) {
  Get-ChildItem -LiteralPath $Reports -Directory -Filter 'run-*' | Sort-Object Name -Descending | Select-Object -Skip 10 |
    ForEach-Object { Remove-Item -LiteralPath (Join-Path $_.FullName 'frames.csv') -Force -ErrorAction SilentlyContinue }
}
$replay = @()
if ($Record) {
  $folder = Join-Path $recordings $Record
  New-Item -ItemType Directory -Force -Path $folder | Out-Null
  if (Test-Path $user) { Copy-Item -LiteralPath $user -Destination (Join-Path $folder 'user') -Recurse }
  $replay = @("--replay.record=`"$(Join-Path $folder 'input.replay')`"")
}
if ($Play) {
  # The playback gets its own copy, so it starts like the recording did and never touches real saves.
  $folder = Join-Path $recordings $Play
  $user = Join-Path $run 'user'
  if (Test-Path (Join-Path $folder 'user')) { Copy-Item -LiteralPath (Join-Path $folder 'user') -Destination $user -Recurse }
  $replay = @(
    "--replay.play=`"$(Join-Path $folder 'input.replay')`"",
    "--replay.record=`"$(Join-Path $run 'played.replay')`"",
    '--hid.drivers=replay',
    '--hid.background_input=true'
  )
}
Update-Achievements
# Whether a pack has a picture that is wider than the one in the game, whose width is in the name of the file.
function Test-LargerPictures([string]$Folder) {
  if (-not (Test-Path -LiteralPath $Folder)) { return $false }
  foreach ($file in [IO.Directory]::EnumerateFiles($Folder, '*.dds', 'AllDirectories')) {
    if ([IO.Path]::GetFileName($file) -notmatch '^[0-9a-f]{16}-(\d{1,5})x') { continue }
    $width = [int]$Matches[1]
    $head = New-Object byte[] 20
    try { $stream = [IO.File]::Open($file, 'Open', 'Read', 'ReadWrite') } catch { continue }
    try { $got = $stream.Read($head, 0, 20) } finally { $stream.Dispose() }
    if ($got -eq 20 -and [BitConverter]::ToInt32($head, 16) -gt $width) { return $true }
  }
  return $false
}
# The F1 menu saves its other choices here.
New-Item -ItemType Directory -Force -Path $user | Out-Null
$arguments = @(
  "--title.game_root=`"$iso`"",
  "--app.log_root=`"$run`"",
  "--app.user_root=`"$user`"",
  "--app.config_file=`"$(Join-Path $user 'settings.toml')`"",
  "--status.dump=`"$(Join-Path $run 'status')`"",
  "--freeze.report=`"$(Join-Path $run 'freeze.txt')`"",
  "--perf.counters_csv=`"$(Join-Path $run 'frames.csv')`""
) + $replay
if (Test-Path -LiteralPath (Join-Path $Metadata 'achievements.toml')) { $arguments += "--title.metadata_root=`"$Metadata`"" }
if ($Launcher) { $arguments += "--madden25.launcher_file=`"$(Join-Path $Root 'launcher.json')`"" }
# Texture packs of the player, each in a folder of its own.
if (Test-Path -LiteralPath (Join-Path $Root 'mods\textures')) { $arguments += "--textures.folder=`"$(Join-Path $Root 'mods\textures')`"" }
# Pictures that are larger than the game's own need more room than the engine gives to textures, or it loads them again and again.
if ((Test-LargerPictures (Join-Path $Root 'mods\textures')) -and $Set -notmatch 'texture_cache_memory_limit_(soft|hard)=') {
  $arguments += '--gpu.xenos.texture_cache_memory_limit_soft=3072', '--gpu.xenos.texture_cache_memory_limit_hard=6144'
}
if ($SaveTextures) { $arguments += "--textures.save=`"$(Join-Path $Root 'mods\saved-textures')`"" }
if ($Trace) {
  # Records every kernel, system and file call. Slow, so frame times are not valid.
  foreach ($category in 'kernel', 'system', 'filesystem', 'xam', 'cpu') { $arguments += "--log.categories.$category=trace" }
}
# The field, the crowd and the sideline players are black without readback. "auto" is our addition to
# the SDK: it skips the images that the game renders again every frame. -Set can override it.
if ($Set -notmatch 'gpu\.xenos\.readback_resolve=') { $arguments += '--gpu.xenos.readback_resolve=auto' }
# Wait for a new shader. Otherwise the engine leaves out what needs it, and an image that the game draws
# only once, such as the field, stays black until the next start. This can pause the first game briefly.
if ($Set -notmatch 'gpu\.xenos\.async_shader_compilation=') { $arguments += '--gpu.xenos.async_shader_compilation=false' }
# Above 720p, copy back the middle pixel of each group and not its corner. The corner can belong to the
# pixel beside it, and one wrong pixel ruins compressed images such as the field. No effect at 720p.
if ($Set -notmatch 'readback_resolve_half_pixel_offset=') { $arguments += '--gpu.xenos.readback_resolve_half_pixel_offset=true' }
# gpu.d3d12.bindless stays at the engine's own true. false stops the wrong letters in names that an RTX 5070 Ti sometimes
# shows, but an RTX 4080 draws everything purple and speckled with it. See patches\README.md, 15.
# The engine sends all players and stadium parts to the graphics card again in every frame, 12 MB in 1,000 pieces. It also
# notices each change on its own, so once in 60 frames is enough. The cost was on the thread that is the slowest at 120 FPS.
if ($Set -notmatch 'clear_memory_page_state_frames=') { $arguments += '--gpu.xenos.clear_memory_page_state_frames=60' }
foreach ($pair in ($Set -split ',')) {
  if ($pair.Trim() -eq '') { continue }
  if ($pair.Trim() -notmatch '^[a-z0-9_.]+=[A-Za-z0-9_.\-]*$') { throw "Not a setting: $pair" }
  $arguments += "--$($pair.Trim())"
}
$arguments | Set-Content -LiteralPath (Join-Path $run 'arguments.txt')
if ($Seconds -gt 0) { $arguments += "--perf.exit_after_seconds=$Seconds" }
$process = Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $Root -PassThru
$null = $process.Handle
$process.WaitForExit()
$result = 'Exit code {0} (0x{0:X8})' -f $process.ExitCode
$result | Set-Content -LiteralPath (Join-Path $run 'exit.txt')
Write-Host "$result. Logs: $run"
