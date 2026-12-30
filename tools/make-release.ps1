# For whoever publishes a release. Makes release\Madden25-PC-v<version>-Windows-x64.zip: this project
# and the engine that step 2 built, so that players do not have to build it. It has nothing from the game.
# release\engine-symbols-v<version>.zip stays here, for reading freeze reports.
# -Test also makes "release\test <version>", the same files in a folder, where only the portable build tools are used.
param([switch]$Test)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$built = Join-Path $Sdk 'out\install\win-amd64'
$hash = (Get-FileHash -LiteralPath $Patch).Hash
$applied = Join-Path $Sdk '.git\madden25-applied.diff'
if (-not (Test-Path -LiteralPath $applied) -or (Get-FileHash -LiteralPath $applied).Hash -ne $hash) {
  throw 'The engine in .\sdk was not built with the patches that are here. Build the game first.'
}
$release = Join-Path $Root 'release'
New-Item -ItemType Directory -Force -Path $release | Out-Null

$version = (Get-Content -LiteralPath (Join-Path $Root 'version.txt') -TotalCount 1).Trim()

function Write-Zip([string]$Name, [string]$Prefix, [scriptblock]$Wanted, [hashtable]$Extra) {
  $path = Join-Path $release $Name
  if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
  $zip = [IO.Compression.ZipFile]::Open($path, 'Create')
  try {
    foreach ($file in Get-ChildItem -LiteralPath $built -Recurse -File) {
      $short = $file.FullName.Substring($built.Length + 1).Replace('\', '/')
      if (-not (& $Wanted $short)) { continue }
      [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, "$Prefix$short", 'Optimal')
    }
    $writer = New-Object IO.StreamWriter($zip.CreateEntry("${Prefix}made-from.txt").Open())
    $writer.Write($hash); $writer.Dispose()
    foreach ($key in $Extra.Keys) {
      [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $Extra[$key], $key, 'Optimal')
    }
  } finally { $zip.Dispose() }
  Write-Host ('{0}, {1:N1} MB' -f $path, ((Get-Item -LiteralPath $path).Length / 1MB)) -ForegroundColor Green
}

# The Debug files end in d, and those of RelWithDebInfo in rd. Debug, the symbols and logs stay out.
# rexhid also ends in d, so a name counts only when the one without the d is there too.
$names = @((Get-ChildItem -LiteralPath (Join-Path $built 'bin'), (Join-Path $built 'lib') -File).BaseName | Sort-Object -Unique)
$debug = @{}
foreach ($name in $names) {
  if ($name -match '^(.*[^r])d$' -and $names -contains $Matches[1]) { $debug[$name] = $true }
}

# Only what is named here, so nothing from the game can get in.
$own = @{}
foreach ($name in 'CMakeLists.txt', 'CMakePresets.json', 'LICENSE', 'MODDING.md', 'README.md', 'Setup.cmd', 'WHATS-NEW.md',
         'madden25_manifest.in', 'recomplauncher.json', 'version.txt') { $own[$name] = Join-Path $Root $name }
# Files of old versions that can still be in this folder.
$old = 'src/letter_log.h', 'tools/launcher.ico', 'tools/launcher.ps1', 'tools/install-tools.ps1',
  'launcher/tile-settings.jpg', 'launcher/tile-files.jpg', 'launcher/tile-iso.jpg', 'launcher/tile-discord.jpg', 'launcher/tile-updates.jpg', 'launcher/tile-news.jpg'
foreach ($folder in 'launcher', 'patches', 'src', 'tools') {
  foreach ($file in Get-ChildItem -LiteralPath (Join-Path $Root $folder) -File) {
    if ("$folder/$($file.Name)" -in $old) { continue }
    if ($file.Extension -in '.cs', '.cpp', '.h', '.ps1', '.py', '.cmd', '.md', '.diff', '.txt', '.ico', '.manifest', '.inc', '.wav', '.ttf', '.res', '.jpg', '.png') { $own["$folder/$($file.Name)"] = $file.FullName }
    else { Write-Host "Left out: $folder\$($file.Name)" -ForegroundColor Yellow }
  }
}
# The launcher, made here from the sources that are in the zip. RecompLauncher looks for a program at the top.
$launcher = Join-Path $release 'launcher.exe'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Push-Location $Root
try {
  & $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$launcher" /win32icon:launcher\icon.ico /win32manifest:launcher\app.manifest `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll 'launcher\*.cs'
  if ($LASTEXITCODE -ne 0) { throw 'The launcher did not compile.' }
} finally { Pop-Location }
$own['Madden 25.exe'] = $launcher
$zipName = "Madden25-PC-v$version-Windows-x64.zip"
Write-Zip $zipName 'engine/' {
  param($name)
  if ($name -match '\.pdb$|^bin/logs/|^lib/pkgconfig/|-debug\.cmake$') { return $false }
  if ($name -match '^(bin|lib)/([^/]+)\.(dll|lib)$' -and $debug[$Matches[2]]) { return $false }
  return $true
} $own
Remove-Item -LiteralPath $launcher  # It only works at the top of a complete folder.
Write-Zip "engine-symbols-v$version.zip" '' { param($name) $name -match 'rd\.pdb$' } @{}

if ($Test) {
  $folder = Join-Path $release "test $version"
  if (Test-Path -LiteralPath $folder) { throw "Delete $folder first." }
  [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $release $zipName), $folder)
  $toolchain = Join-Path $folder 'toolchain'
  New-Item -ItemType Directory -Force -Path $toolchain | Out-Null
  Set-Content -LiteralPath (Join-Path $toolchain 'only-portable.txt') -Value 'For a test: Visual Studio and LLVM are not used.'
  $pack = Join-Path $release 'madden25-build-tools-1.tar.xz'
  if (Test-Path -LiteralPath $pack) { Copy-Item -LiteralPath $pack -Destination $toolchain }
  Write-Host "Test folder: $folder" -ForegroundColor Green
}
