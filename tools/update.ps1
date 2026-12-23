# Builds whatever is out of date: the SDK with our patches, then the game. The launcher runs this.
# -AcceptLicense gets the build tools when they are missing. It says that the player accepts the license
# terms of Microsoft for them. Nothing is installed in Windows.
param([switch]$AcceptLicense)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
$progress = Join-Path $Reports 'update-progress.txt'
function Show-Step([double]$Part, [string]$Text) {
  Set-Content -LiteralPath $progress -Value $Text
  # RecompLauncher reads these lines.
  if ($env:RECOMPLAUNCHER) { [Console]::Out.WriteLine(('progress {0} {1}' -f $Part.ToString([cultureinfo]::InvariantCulture), $Text)) }
}
function Test-Tools {
  # In a function of its own, so that a failed try leaves no settings behind.
  $before = @{}
  Get-ChildItem env: | ForEach-Object { $before[$_.Name] = $_.Value }
  try { Initialize-Toolchain | Out-Null; return $true } catch { return $false }
  finally {
    Get-ChildItem env: | Where-Object { -not $before.ContainsKey($_.Name) } | ForEach-Object { Remove-Item -LiteralPath "env:$($_.Name)" }
    foreach ($name in $before.Keys) { Set-Item -LiteralPath "env:$name" -Value $before[$name] }
  }
}

# The release has the engine ready to use. Someone who got only the source code does not have it yet.
# Whoever builds the engine in .\sdk keeps doing that.
function Get-ReadyEngine {
  $version = (Get-Content -LiteralPath (Join-Path $Root 'version.txt') -TotalCount 1).Trim()
  $url = "https://github.com/RealGrayBones/madden-25-pc/releases/download/v$version/Madden25-PC-v$version-Windows-x64.zip"
  $file = Join-Path $Root 'toolchain\engine.zip'
  $new = Join-Path $Root 'engine.new'
  try {
    New-Item -ItemType Directory -Force -Path (Join-Path $Root 'toolchain') | Out-Null
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -Uri $url -OutFile $file -UseBasicParsing
    if (Test-Path -LiteralPath $new) { Remove-Item -LiteralPath $new -Recurse -Force }
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($file, $new)
    $made = Get-Content -LiteralPath (Join-Path $new 'engine\made-from.txt') -TotalCount 1
    if ($made -ne (Get-FileHash -LiteralPath $Patch).Hash) { throw 'It was made with other patches.' }
    if (Test-Path -LiteralPath $Engine) { Remove-Item -LiteralPath $Engine -Recurse -Force }
    Move-Item -LiteralPath (Join-Path $new 'engine') -Destination $Engine
    return ''
  } catch { return "$_" }
  finally {
    foreach ($path in $file, $new) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force } }
  }
}
if (-not $HasReadyEngine -and -not (Test-Path -LiteralPath (Join-Path $Sdk '.git'))) {
  Show-Step 0.01 'Getting the engine...'
  $problem = Get-ReadyEngine
  . (Join-Path $PSScriptRoot 'common.ps1')
  if (-not $HasReadyEngine -and -not (Get-Command git -CommandType Application -ErrorAction SilentlyContinue)) {
    throw "The engine was not downloaded: $problem`nCheck your internet connection and try again, or download the file that ends in Windows-x64.zip from the project's releases on GitHub."
  }
}

$getTools = $AcceptLicense -and -not (Test-Tools)
if (($getTools -or -not $HasReadyEngine) -and -not (Test-Path $Python)) {
  Show-Step 0.01 'Getting Python for the build...'
  & (Join-Path $PSScriptRoot '0-get-python.ps1')
}
if ($getTools) {
  $said = @()
  $arguments = @((Join-Path $PSScriptRoot 'get-tools.py'), $PortableTools, '--accept-license')
  # A copy of the pack that is already here saves the download.
  $pack = Join-Path $Root 'toolchain\madden25-build-tools-1.tar.xz'
  if (Test-Path -LiteralPath $pack) { $arguments += '--pack', $pack }
  & $Python $arguments | ForEach-Object {
    if ($_ -match '^progress ([0-9.]+) (.*)$') { Show-Step (0.02 + 0.45 * [double]::Parse($Matches[1], [cultureinfo]::InvariantCulture)) $Matches[2] }
    else { $said += $_ }
  }
  if ($LASTEXITCODE -ne 0) { throw ($said -join "`n") }
}
if (-not $HasReadyEngine) {
  Show-Step 0.05 'Step 1 of 2: building the engine...'
  & (Join-Path $PSScriptRoot '2-build-sdk.ps1')
}
Show-Step 0.5 $(if ($HasReadyEngine) { 'Building the game...' } else { 'Step 2 of 2: building the game...' })
& (Join-Path $PSScriptRoot '3-build-game.ps1')
