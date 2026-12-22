# Builds whatever is out of date: the SDK with our patches, then the game. The launcher runs this.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
$progress = Join-Path $Reports 'update-progress.txt'
function Show-Step([double]$Part, [string]$Text) {
  Set-Content -LiteralPath $progress -Value $Text
  # RecompLauncher reads these lines.
  if ($env:RECOMPLAUNCHER) { [Console]::Out.WriteLine(('progress {0} {1}' -f $Part.ToString([cultureinfo]::InvariantCulture), $Text)) }
}
if (-not (Test-Path $Python)) {
  Show-Step 0.02 'Getting Python for the build...'
  & (Join-Path $PSScriptRoot '0-get-python.ps1')
}
Show-Step 0.05 'Step 1 of 2: building the engine...'
& (Join-Path $PSScriptRoot '2-build-sdk.ps1')
Show-Step 0.5 'Step 2 of 2: building the game...'
& (Join-Path $PSScriptRoot '3-build-game.ps1')
