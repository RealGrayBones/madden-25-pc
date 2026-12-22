# Step 4: start the game with logging and per frame timing.
# -Set takes SDK settings for this run only, separated by commas: -Set "name=value,name=value"
# -Record <name> saves the controller input and a copy of the save data to recordings\<name>.
# -Play <name> plays that input on a copy of that save data, then closes the game.
param(
  [ValidateSet('Release', 'RelWithDebInfo', 'Debug')][string]$Config = 'RelWithDebInfo',
  [double]$Seconds = 0,
  [switch]$Trace,
  [string]$Set = '',
  [ValidatePattern('^[A-Za-z0-9_-]*$')][string]$Record = '',
  [ValidatePattern('^[A-Za-z0-9_-]*$')][string]$Play = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
$exe = Join-Path $Root "out\build\win-amd64\$Config\madden25.exe"
if (-not (Test-Path $exe)) { throw "Not built yet: $exe" }
$isos = @(Get-ChildItem -LiteralPath $Root -Filter *.iso -File)
if ($isos.Count -ne 1) { throw "Expected one ISO in $Root, found $($isos.Count)." }

$user = Join-Path $Root 'user'
$recordings = Join-Path $Root 'recordings'
if ($Record -and $Play) { throw 'Use -Record or -Play, not both.' }
if ($Record -and (Test-Path (Join-Path $recordings $Record))) { throw "There is already a recording named $Record. Pick another name." }
if ($Play -and -not (Test-Path (Join-Path $recordings "$Play\input.replay"))) { throw "No recording named $Play." }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$run = Join-Path $Reports "run-$stamp"
New-Item -ItemType Directory -Force -Path $run | Out-Null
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
$arguments = @(
  "--title.game_root=`"$($isos[0].FullName)`"",
  "--app.log_root=`"$run`"",
  "--app.user_root=`"$user`"",
  "--perf.counters_csv=`"$(Join-Path $run 'frames.csv')`""
) + $replay
if ($Trace) {
  # Records every kernel, system and file call. Slow, so frame times are not valid.
  foreach ($category in 'kernel', 'system', 'filesystem', 'xam', 'cpu') { $arguments += "--log.categories.$category=trace" }
}
# The field, the crowd and the sideline players are black without readback. "auto" is our addition to
# the SDK: it skips the images that the game renders again every frame. -Set can override it.
if ($Set -notmatch 'gpu\.xenos\.readback_resolve=') { $arguments += '--gpu.xenos.readback_resolve=auto' }
# Above 720p, copy back the middle pixel of each group and not its corner. The corner can belong to the
# pixel beside it, and one wrong pixel ruins compressed images such as the field. No effect at 720p.
if ($Set -notmatch 'readback_resolve_half_pixel_offset=') { $arguments += '--gpu.xenos.readback_resolve_half_pixel_offset=true' }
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
