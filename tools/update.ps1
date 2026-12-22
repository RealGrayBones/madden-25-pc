# Builds whatever is out of date: the SDK with our patches, then the game. The launcher runs this.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
$progress = Join-Path $Reports 'update-progress.txt'
if (-not (Test-Path $Python)) {
  Set-Content -LiteralPath $progress -Value 'Getting Python for the build...'
  & (Join-Path $PSScriptRoot '0-get-python.ps1')
}
Set-Content -LiteralPath $progress -Value 'Step 1 of 2: building the engine...'
& (Join-Path $PSScriptRoot '2-build-sdk.ps1')
Set-Content -LiteralPath $progress -Value 'Step 2 of 2: building the game...'
& (Join-Path $PSScriptRoot '3-build-game.ps1')
