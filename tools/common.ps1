# Shared by the other scripts. Finds the engine and the build tools.
$Root = Split-Path -Parent $PSScriptRoot
$Reports = Join-Path $Root 'reports'
$Sdk = Join-Path $Root 'sdk'
$SdkInstall = Join-Path $Sdk 'out\install\win-amd64'
$Patch = Join-Path $Root 'patches\rexglue-v0.15.0.diff'
# A release can bring the engine ready to use, in .\engine. It counts only when it was made with exactly
# the patches that are here. Otherwise step 2 builds the engine from its source.
$Engine = Join-Path $Root 'engine'
$HasReadyEngine = $false
if (Test-Path -LiteralPath (Join-Path $Engine 'made-from.txt')) {
  $HasReadyEngine = (Get-Content -LiteralPath (Join-Path $Engine 'made-from.txt') -TotalCount 1) -eq (Get-FileHash -LiteralPath $Patch).Hash
}
if ($HasReadyEngine) { $SdkInstall = $Engine }
$SdkTag = 'v0.15.0'
$Python = Join-Path $Root 'toolchain\python\python.exe'
$SdkCommit = '0a5135fadf3befbf7782a7417cef68c730c5b443'
New-Item -ItemType Directory -Force -Path $Reports | Out-Null

# The ISO that the user chose in the launcher, or else the only one in the project folder.
function Get-IsoPath {
  # tools\recomplauncher.ps1 passes the copy that the player picked there.
  if ($env:MADDEN25_ISO) {
    if (Test-Path -LiteralPath $env:MADDEN25_ISO) { return $env:MADDEN25_ISO }
    throw "The ISO is gone: $env:MADDEN25_ISO"
  }
  $settings = Join-Path $Root 'launcher.json'
  if (Test-Path -LiteralPath $settings) {
    try { $chosen = [string]([IO.File]::ReadAllText($settings) | ConvertFrom-Json).iso } catch { $chosen = '' }
    if ($chosen -and (Test-Path -LiteralPath $chosen)) { return $chosen }
  }
  $isos = @(Get-ChildItem -LiteralPath $Root -Filter *.iso -File)
  if ($isos.Count -ne 1) { throw "Choose your ISO in the launcher, or put only that one in $Root. Found $($isos.Count)." }
  return $isos[0].FullName
}

# The names, descriptions and icons of the achievements, read from the player's own copy. The engine
# ignores an achievement that is not in this list, so the game needs it to record any.
$Metadata = Join-Path $Root 'metadata'
# These cannot be earned here, so they are left out and a player can get all of the others.
$Unavailable = @(
  147,                                                              # Kinect
  176, 177, 180, 181,                                               # Madden Share
  188, 198, 202,                                                    # Online ranked games
  203, 205, 206, 207, 208, 213, 214, 215, 224, 228, 229, 230        # Ultimate Team, which needs EA's servers
)
function Remove-UnavailableAchievements([string]$Path) {
  $text = [IO.File]::ReadAllText($Path)
  # The first part is the head of the file, and each other part is one achievement.
  $parts = [regex]::Split($text, '(?m)^(?=\[\[achievements\]\])')
  $kept = @($parts | Where-Object { -not ($_ -match '(?m)^id\s*=\s*(\d+)\s*$' -and $Unavailable -contains [int]$Matches[1]) })
  if ($kept.Count -eq $parts.Count) { return }
  # Written next to it first, so the list is never half there.
  $new = "$Path.new"
  $text = ($kept -join '') -replace '(?m)^# \d+ achievements', "# $($kept.Count - 1) achievements"
  [IO.File]::WriteAllText($new, $text)
  Move-Item -LiteralPath $new -Destination $Path -Force
}

function Update-Achievements {
  $list = Join-Path $Metadata 'achievements.toml'
  if (-not (Test-Path -LiteralPath $list)) { New-Achievements }
  try { if (Test-Path -LiteralPath $list) { Remove-UnavailableAchievements $list } }
  catch { Write-Host "The list of achievements stays as it is: $_" }
}

function New-Achievements {
  $tool = Join-Path $SdkInstall 'bin\rexglue.exe'
  if (-not (Test-Path -LiteralPath $tool)) { return }
  Push-Location $Root
  try { Invoke-Logged 'achievements' "`"$tool`" init achievements" }
  catch { Write-Host "No achievements this time: $_" }  # The game runs without them.
  finally { Pop-Location }
}

# The files that a build is made from. After a build, step 3 saves this value in $BuiltFrom, so the
# launcher can tell when they changed.
$BuiltFrom = Join-Path $Root 'out\built-from.txt'
function Get-SourceHash {
  $files = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -File | Sort-Object Name | ForEach-Object { $_.FullName })
  foreach ($name in 'patches\rexglue-v0.15.0.diff', 'CMakeLists.txt', 'CMakePresets.json', 'madden25_manifest.in') {
    $files += Join-Path $Root $name
  }
  $hashes = foreach ($file in $files) { (Get-FileHash -LiteralPath $file).Hash }
  return ($hashes -join '-')
}

# Decoding the game takes most of a small build, and its result only depends on the game, on the manifest and on
# the parts of the engine that decode. Patches in these folders cannot change it. Any other folder counts.
$NotDecoding = 'src/gpu/', 'include/rex/gpu/', 'src/hid/', 'include/rex/hid/', 'src/ui/', 'include/rex/ui/',
  'src/apu/', 'include/rex/apu/', 'src/xenos/texture_layout.cpp', 'tests/'
$DecodedFrom = Join-Path $Root 'out\decoded-from.txt'
function Get-TextHash([string]$Text) {
  $sha = [Security.Cryptography.SHA256]::Create()
  try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text))).Replace('-', '') } finally { $sha.Dispose() }
}
function Get-DecodeHash([string]$ManifestText) {
  $parts = [regex]::Split([IO.File]::ReadAllText($Patch), '(?m)^(?=diff --git )')
  $kept = foreach ($part in $parts) {
    $file = if ($part -match '^diff --git a/(\S+) b/') { $Matches[1] } else { '' }
    if (-not ($NotDecoding | Where-Object { $file.StartsWith($_, [StringComparison]::Ordinal) })) { $part }
  }
  $iso = Get-Item -LiteralPath (Get-IsoPath)
  return Get-TextHash (@($SdkCommit, $ManifestText, $iso.Length, $iso.LastWriteTimeUtc.Ticks) + @($kept) -join "`n")
}
# Whether the decoded game is complete and was made from exactly what is here now.
function Test-Decoded([string]$Hash) {
  $folder = Join-Path $Root 'generated\default'
  $stamp = Join-Path $folder 'codegen.stamp'
  foreach ($file in $DecodedFrom, $stamp, (Join-Path $folder 'codegen.build.stamp'), (Join-Path $folder 'sources.cmake')) {
    if (-not [IO.File]::Exists($file)) { return $false }
  }
  if ((Get-Content -LiteralPath $DecodedFrom -TotalCount 1) -ne $Hash) { return $false }
  try { $files = @(([IO.File]::ReadAllText($stamp) | ConvertFrom-Json).outputs) } catch { return $false }
  if ($files.Count -eq 0) { return $false }
  foreach ($file in $files) { if (-not [IO.File]::Exists((Join-Path $folder $file))) { return $false } }
  return $true
}

# The build tools come from Visual Studio and LLVM when they are installed. Otherwise from
# .\toolchain\build, where tools\get-tools.py puts them without installing anything.
$PortableTools = Join-Path $Root 'toolchain\build'
function Initialize-Toolchain {
  $script:ToolsUsed = 'installed'
  $portable = Test-Path -LiteralPath (Join-Path $PortableTools 'ready.json')
  # tools\make-release.ps1 -Test makes this file.
  if (-not (Test-Path -LiteralPath (Join-Path $Root 'toolchain\only-portable.txt'))) {
    try { Initialize-InstalledTools; return } catch { if (-not $portable) { throw } }
  }
  if (-not $portable) { throw 'The build tools are not in toolchain\build. Run tools\get-tools.py.' }
  Initialize-PortableTools
}

function Initialize-PortableTools {
  $script:ToolsUsed = 'portable'
  $tools = [IO.File]::ReadAllText((Join-Path $PortableTools 'ready.json')) | ConvertFrom-Json
  $join = { param($list) (@($list) | ForEach-Object { Join-Path $PortableTools $_.Replace('/', '\') }) -join ';' }
  $env:PATH = "$(& $join $tools.path);$env:PATH"
  $env:INCLUDE = & $join $tools.include
  $env:LIB = & $join $tools.lib
  $env:VCToolsInstallDir = (Join-Path $PortableTools "ms\VC\Tools\MSVC\$($tools.msvc)") + '\'
  $env:VCToolsVersion = $tools.msvc
  $env:WindowsSdkDir = (Join-Path $PortableTools 'ms\Windows Kits\10') + '\'
  $env:WindowsSDKVersion = "$($tools.sdk)\"
  $env:UniversalCRTSdkDir = $env:WindowsSdkDir
  $env:UCRTVersion = $tools.sdk
  # Clang asks cl.exe for this version, and that program is not here.
  $env:CXXFLAGS = '-fms-compatibility-version=19.44'
  # This PC may not have the C++ runtime of Microsoft either, and the engine's tool needs it.
  $script:Runtime = Join-Path $PortableTools $tools.runtime.Replace('/', '\')
  Copy-Item -Path (Join-Path $Runtime '*.dll') -Destination (Join-Path $SdkInstall 'bin') -Force
  Write-Host "Using $PortableTools"
}

function Initialize-InstalledTools {
  $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
  if (-not (Test-Path $vswhere)) { throw 'Visual Studio with C++ is not installed. Run tools\1-check.ps1.' }
  $vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
  if (-not $vs) { throw 'Visual Studio has no C++ tools. Run tools\1-check.ps1.' }
  $vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
  foreach ($line in (cmd /c "`"$vcvars`" >nul 2>&1 && set")) {
    if ($line -match '^([^=]+)=(.*)$') { Set-Item -Path "env:$($Matches[1])" -Value $Matches[2] }
  }
  $candidates = @((Join-Path $env:ProgramFiles 'LLVM\bin'), (Join-Path $vs 'VC\Tools\Llvm\x64\bin'))
  $chosen = $null
  foreach ($dir in $candidates) {
    $clang = Join-Path $dir 'clang.exe'
    if (-not (Test-Path $clang)) { continue }
    # Fails for the ARM version of LLVM on a normal PC.
    try { $version = & $clang --version | Select-Object -First 1 } catch { $version = '' }
    if (($version -match 'version (\d+)') -and ([int]$Matches[1] -ge 22)) {
      $chosen = $dir; break
    }
  }
  if (-not $chosen) { throw 'Clang 22 or newer for x64 was not found. Get the LLVM file that ends in win64.exe, not woa64.exe.' }
  # Visual Studio brings its own CMake and Ninja. Copies already on PATH are the fallback.
  $vsCMake = Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake'
  $env:PATH = "$chosen;$vsCMake\CMake\bin;$vsCMake\Ninja;$env:PATH"
  $needed = if ($HasReadyEngine) { 'cmake', 'ninja' } else { 'git', 'cmake', 'ninja' }
  foreach ($tool in $needed) {
    if (-not (Get-Command $tool -CommandType Application -ErrorAction SilentlyContinue)) { throw "$tool was not found." }
  }
  Write-Host "Using $chosen"
}

# CMake stops when its folder was moved, because it remembers the full path. It has to start over then.
function Test-ConfiguredElsewhere([string]$Folder) {
  $cache = Join-Path $Folder 'out\build\win-amd64\CMakeCache.txt'
  if (-not (Test-Path -LiteralPath $cache)) { return $false }
  $line = Select-String -LiteralPath $cache -Pattern '^CMAKE_HOME_DIRECTORY:INTERNAL=(.*)$' | Select-Object -First 1
  return $line -and $line.Matches[0].Groups[1].Value.Trim() -ne $Folder.Replace('\', '/').TrimEnd('/')
}

# For the launcher: what happens now, and on the second line the part of the work and how much of it is done.
# The launcher counts the files of the build itself, in game-build.log.
function Show-Phase([string]$Phase, [string]$Text, [double]$Part = 0) {
  $line = '{0} {1}' -f $Phase, $Part.ToString([cultureinfo]::InvariantCulture)
  try { Set-Content -LiteralPath (Join-Path $Reports 'update-progress.txt') -Value $Text, $line } catch { }  # The launcher can be reading it.
}

function Invoke-Logged([string]$Name, [string]$Command) {
  $log = Join-Path $Reports "$Name.log"
  Write-Host "[$Name] running, log: $log"
  $clock = [Diagnostics.Stopwatch]::StartNew()
  cmd /c "$Command > `"$log`" 2>&1"
  $code = $LASTEXITCODE
  $summary = "[$Name] exit code $code after $([math]::Round($clock.Elapsed.TotalSeconds)) s"
  Add-Content -LiteralPath (Join-Path $Reports 'summary.txt') -Value "$(Get-Date -Format s) $summary"
  Write-Host $summary
  if ($code -ne 0) {
    Get-Content -LiteralPath $log -Tail 25 | Write-Host
    throw "$Name failed. The full log is in $log"
  }
}
