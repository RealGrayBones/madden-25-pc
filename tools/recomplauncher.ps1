# What RecompLauncher (recomplauncher.com) runs, through recomplauncher.cmd. See recomplauncher.json.
#   build <iso> [-AcceptLicense]  builds the game when it is not up to date. Gets missing build tools
#                                 when the player accepted the license terms of Microsoft
#   play <iso>                    starts it and waits. The settings are in launcher.json, which
#                                 RecompLauncher, our own launcher and the F1 menu all change
#   play <iso> -ShowLauncher      opens our own launcher and waits. The player starts the game there
param(
  [Parameter(Mandatory)][ValidateSet('build', 'play')][string]$Action,
  [Parameter(Mandatory)][string]$Iso,
  [switch]$AcceptLicense,
  [switch]$ShowLauncher
)
$ErrorActionPreference = 'Stop'
$env:MADDEN25_ISO = $Iso
. (Join-Path $PSScriptRoot 'common.ps1')

if ($Action -eq 'build') {
  # RecompLauncher has a button that opens it.
  New-Item -ItemType Directory -Force -Path (Join-Path $Root 'mods\textures') | Out-Null
  $exe = Join-Path $Root 'out\build\win-amd64\RelWithDebInfo\madden25.exe'
  if ((Test-Path -LiteralPath $exe) -and (Test-Path -LiteralPath $BuiltFrom) -and
      ((Get-Content -LiteralPath $BuiltFrom -TotalCount 1) -eq (Get-SourceHash))) {
    Write-Output 'progress 1 Already built'
    exit 0
  }
  try {
    & (Join-Path $PSScriptRoot 'update.ps1') -AcceptLicense:$AcceptLicense
    Update-Achievements
  } catch {
    # Players see the last lines.
    Write-Output "$_"
    if (-not $AcceptLicense -and "$_" -match 'Visual Studio|Clang|build tools|was not found') {
      Write-Output 'The build needs C++ tools. Turn on the option for them in the setup, then press Set Up again.'
    }
    exit 1
  }
  Write-Output 'progress 1 Done'
  exit 0
}

if ($ShowLauncher) {
  # Our launcher reads the ISO from its own file, so that "Change ISO" works there too.
  $file = Join-Path $Root 'launcher.json'
  try { $saved = [IO.File]::ReadAllText($file) | ConvertFrom-Json } catch { $saved = $null }
  if ($saved -isnot [Management.Automation.PSCustomObject]) { $saved = New-Object PSObject }
  $saved | Add-Member -NotePropertyName 'iso' -NotePropertyValue $Iso -Force
  [IO.File]::WriteAllText($file, (ConvertTo-Json $saved -Compress))
  Remove-Item -LiteralPath 'env:MADDEN25_ISO'
  # With /built it does not make itself again, which would start another process that nothing here waits for.
  $process = Start-Process -FilePath (Join-Path $Root 'Madden 25.exe') -ArgumentList '/built' -WorkingDirectory $Root -PassThru
  $null = $process.Handle
  $process.WaitForExit()
  exit 0
}

# The same settings as Settings.ToGameSettings in launcher\Core.cs.
function Get-GameSettings {
  try { $saved = [IO.File]::ReadAllText((Join-Path $Root 'launcher.json')) | ConvertFrom-Json } catch { $saved = $null }
  $pick = { param($name, $choices, $default) if ($saved -and [string]$saved.$name -cin $choices) { [string]$saved.$name } else { $default } }
  $Resolution = & $pick 'resolution' @('720p', '1080p', '1440p', '4K') '1080p'
  $Display = & $pick 'display' @('borderless', 'exclusive', 'window') 'borderless'
  # Any number from 30 to 240, as in Settings.IsFrameRate.
  $FrameRate = if ($saved -and [string]$saved.frame_rate -cmatch '^[1-9][0-9]{1,2}\z' -and [int]$saved.frame_rate -ge 30 -and [int]$saved.frame_rate -le 240) { [int]$saved.frame_rate } else { 60 }
  $VSync = & $pick 'vsync' @('on', 'off') 'on'
  $scale = @{ '720p' = 1; '1080p' = 1; '1440p' = 2; '4K' = 3 }[$Resolution]
  $real = if ($Resolution -eq '1080p') { 'true' } else { 'false' }  # 1.5 times 720p has a setting of its own
  $set = "gpu.resolution_scale_x=$scale,gpu.resolution_scale_y=$scale,gpu.resolution_scale_three_halves=$real"
  if ($Display -eq 'window') {
    $size = if ($Resolution -eq '720p') { 1280, 720 } else { 1920, 1080 }
    $set += ",ui.fullscreen=false,ui.window_width=$($size[0]),ui.window_height=$($size[1])"
  } elseif ($Display -eq 'exclusive') {
    $set += ',ui.fullscreen=true,ui.fullscreen_exclusive=true'
    if ($Resolution -eq '1080p') { $set += ',ui.resolution=1920x1080,ui.video_mode_width=1280,ui.video_mode_height=720' }
  } else { $set += ',ui.fullscreen=true,ui.fullscreen_exclusive=false' }
  $set += if ($FrameRate -lt 60) { ",fps.rate=$FrameRate,fps.steps=0,gpu.vblank_rate=0" }
          elseif ($FrameRate -gt 60) { ",fps.rate=$FrameRate,fps.steps=$FrameRate,gpu.vblank_rate=$($FrameRate * 2)" }
          else { ',fps.rate=0,fps.steps=0,gpu.vblank_rate=0' }
  $set += if ($VSync -eq 'off') { ',gpu.host_vsync=false' } else { ',gpu.host_vsync=true' }
  return $set
}

# "Restart now" in the F1 menu ends the game with this code, see src\madden25_menu.h.
do {
  & (Join-Path $PSScriptRoot '4-boot.ps1') -Launcher -Set (Get-GameSettings)
  $run = Get-ChildItem -LiteralPath $Reports -Directory -Filter 'run-*' | Sort-Object Name | Select-Object -Last 1
  $ended = Join-Path $run.FullName 'exit.txt'
} while ((Test-Path -LiteralPath $ended) -and (Get-Content -LiteralPath $ended -TotalCount 1) -like 'Exit code 75 *')
# RecompLauncher shows a crash, with the log, only when it gets the game's own code.
if ((Test-Path -LiteralPath $ended) -and (Get-Content -LiteralPath $ended -TotalCount 1) -match '^Exit code (-?\d+) ') { exit [int]$Matches[1] }
