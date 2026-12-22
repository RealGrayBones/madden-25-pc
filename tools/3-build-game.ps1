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
  Invoke-Logged 'game-configure' 'cmake --preset win-amd64'
  Invoke-Logged 'game-build' "cmake --build out/build/win-amd64 --config $Config"
} finally { Pop-Location }
# Only when the SDK was built with the patches of this project too.
$patch = Join-Path $Root 'patches\rexglue-v0.15.0.diff'
$applied = Join-Path $Sdk '.git\madden25-applied.diff'
if ((Test-Path $applied) -and ((Get-FileHash -LiteralPath $patch).Hash -eq (Get-FileHash -LiteralPath $applied).Hash)) {
  Set-Content -LiteralPath $BuiltFrom -Value $source
}
Write-Host 'Built. Start it with tools\4-boot.ps1' -ForegroundColor Green
