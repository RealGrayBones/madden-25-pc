# Step 3: recompile the game's code and build madden25.exe. Does not start the game.
param([ValidateSet('Release', 'RelWithDebInfo', 'Debug')][string]$Config = 'RelWithDebInfo')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
Initialize-Toolchain
$source = Get-SourceHash

# Written only when it changes, because codegen runs again for a changed manifest.
$manifest = Join-Path $Root 'madden25_manifest.toml'
$text = [IO.File]::ReadAllText((Join-Path $Root 'madden25_manifest.in')).Replace('@ISO@', (Get-IsoPath).Replace('\', '/'))
if (-not (Test-Path -LiteralPath $manifest) -or ([IO.File]::ReadAllText($manifest) -cne $text)) {
  [IO.File]::WriteAllText($manifest, $text)
}
$env:CMAKE_PREFIX_PATH = $SdkInstall

Push-Location $Root
try {
  # On its own first, so problems with it get their own log. The path is the same as in CMake's own step, because
  # the engine sorts its inputs by path, and with another spelling each step would undo the mark of the other.
  $hash = Get-DecodeHash $text
  if (-not (Test-Decoded $hash)) {
    if (Test-Path -LiteralPath $DecodedFrom) { Remove-Item -LiteralPath $DecodedFrom }
    $tool = Join-Path $SdkInstall 'bin\rexglue.exe'
    Show-Phase 'code' "Reading the game's code..."
    Invoke-Logged 'game-codegen' "`"$tool`" codegen `"$($manifest.Replace('\', '/'))`" --log-level info --ignore-stamp"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $DecodedFrom) | Out-Null
    Set-Content -LiteralPath $DecodedFrom -Value $hash
  }
  # CMake remembers the paths of the tools and of this folder, so it starts over when one of them changed.
  $place = "$ToolsUsed $Root $SdkInstall"
  $placeFile = Join-Path $Root 'out\configured-for.txt'
  $known = if (Test-Path -LiteralPath $placeFile) { (Get-Content -LiteralPath $placeFile -TotalCount 1) -eq $place }
           else { $ToolsUsed -eq 'installed' -and -not $HasReadyEngine }  # Builds from before this file was written.
  $fresh = if ($known -and -not (Test-ConfiguredElsewhere $Root)) { '' } else { ' --fresh' }
  # The engine has no Debug files.
  $only = if ($Config -eq 'RelWithDebInfo') { ' -DCMAKE_CONFIGURATION_TYPES=RelWithDebInfo -DCMAKE_DEFAULT_BUILD_TYPE=RelWithDebInfo' } else { '' }
  Invoke-Logged 'game-configure' "cmake --preset win-amd64$fresh$only"
  Set-Content -LiteralPath $placeFile -Value $place
  # The launcher must not count the lines of an older build.
  $log = Join-Path $Reports 'game-build.log'
  if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log }
  Show-Phase 'build' 'Building the game...'
  Invoke-Logged 'game-build' "cmake --build out/build/win-amd64 --config $Config"
} finally { Pop-Location }
if ($ToolsUsed -eq 'portable') {
  Copy-Item -Path (Join-Path $Runtime '*.dll') -Destination (Join-Path $Root "out\build\win-amd64\$Config") -Force
}
# Only when the engine was built with the patches of this project too.
$applied = Join-Path $Sdk '.git\madden25-applied.diff'
if ($HasReadyEngine -or ((Test-Path $applied) -and ((Get-FileHash -LiteralPath $Patch).Hash -eq (Get-FileHash -LiteralPath $applied).Hash))) {
  Set-Content -LiteralPath $BuiltFrom -Value $source
}
Write-Host 'Built. Start it with tools\4-boot.ps1' -ForegroundColor Green
