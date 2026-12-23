# What RecompLauncher (recomplauncher.com) runs, through recomplauncher.cmd. See recomplauncher.json.
#   build <iso>                                  builds the game when it is not up to date
#   play <iso> [-Resolution ...] [-Display ...]  starts it and waits until it closes
param(
  [Parameter(Mandatory)][ValidateSet('build', 'play')][string]$Action,
  [Parameter(Mandatory)][string]$Iso,
  [ValidateSet('720p', '1080p', '1440p', '4K')][string]$Resolution = '1440p',
  [ValidateSet('borderless', 'exclusive', 'window')][string]$Display = 'borderless'
)
$ErrorActionPreference = 'Stop'
$env:MADDEN25_ISO = $Iso
. (Join-Path $PSScriptRoot 'common.ps1')

if ($Action -eq 'build') {
  $exe = Join-Path $Root 'out\build\win-amd64\RelWithDebInfo\madden25.exe'
  if ((Test-Path -LiteralPath $exe) -and (Test-Path -LiteralPath $BuiltFrom) -and
      ((Get-Content -LiteralPath $BuiltFrom -TotalCount 1) -eq (Get-SourceHash))) {
    Write-Output 'progress 1 Already built'
    exit 0
  }
  try {
    & (Join-Path $PSScriptRoot 'update.ps1')
    Update-Achievements
  } catch {
    # Players see the last lines.
    Write-Output "$_"
    Write-Output 'Building needs Git, Visual Studio with "Desktop development with C++", and LLVM 22 or newer.'
    Write-Output 'Install what is missing, then press Set Up again.'
    exit 1
  }
  Write-Output 'progress 1 Done'
  exit 0
}

# The same settings as Settings.ToGameSettings in launcher\Core.cs.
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
& (Join-Path $PSScriptRoot '4-boot.ps1') -Set $set
