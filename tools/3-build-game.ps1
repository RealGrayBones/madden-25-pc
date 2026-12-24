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
  # Codegen on its own first, so analysis errors get their own log.
  # Codegen skips its work when the SDK version is unchanged, and a patch does not change the version.
  $tool = Join-Path $SdkInstall 'bin\rexglue.exe'
  $marker = Join-Path $Reports 'codegen-tool.txt'
  $hash = (Get-FileHash -LiteralPath $tool).Hash
  $last = if (Test-Path $marker) { (Get-Content -LiteralPath $marker -TotalCount 1) } else { '' }
  $flags = if ($hash -ne $last) { ' --ignore-stamp' } else { '' }
  Invoke-Logged 'game-codegen' "`"$tool`" codegen madden25_manifest.toml --log-level info$flags"
  Set-Content -LiteralPath $marker -Value $hash
  # CMake remembers the paths of the tools and of this folder, so it starts over when one of them changed.
  $place = "$ToolsUsed $Root $SdkInstall"
  $placeFile = Join-Path $Root 'out\configured-for.txt'
  $known = if (Test-Path -LiteralPath $placeFile) { (Get-Content -LiteralPath $placeFile -TotalCount 1) -eq $place }
           else { $ToolsUsed -eq 'installed' -and -not $HasReadyEngine }  # Builds from before this file was written.
  $fresh = if ($known -and -not (Test-ConfiguredElsewhere $Root)) { '' } else { ' --fresh' }
  # An engine from a release has no Debug files.
  $only = if ($HasReadyEngine) { ' -DCMAKE_CONFIGURATION_TYPES=RelWithDebInfo -DCMAKE_DEFAULT_BUILD_TYPE=RelWithDebInfo' } else { '' }
  Invoke-Logged 'game-configure' "cmake --preset win-amd64$fresh$only"
  Set-Content -LiteralPath $placeFile -Value $place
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
