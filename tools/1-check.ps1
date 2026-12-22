# Step 1: READ-ONLY check of this PC and the game ISO.
# Installs nothing and changes nothing except writing reports\check.txt.
$ErrorActionPreference = 'Continue'
$Root = Split-Path -Parent $PSScriptRoot
$Reports = Join-Path $Root 'reports'
New-Item -ItemType Directory -Force -Path $Reports | Out-Null
$Out = Join-Path $Reports 'check.txt'
$Lines = New-Object System.Collections.Generic.List[string]
function Say([string]$Text) { $script:Lines.Add($Text); Write-Host $Text }

Say "Checked: $(Get-Date -Format s)"
$os = Get-CimInstance Win32_OperatingSystem
Say "Windows: $($os.Caption) build $($os.BuildNumber)"
Say "RAM GB: $([math]::Round($os.TotalVisibleMemorySize / 1MB, 1))"
Get-CimInstance Win32_Processor | ForEach-Object { Say "CPU: $($_.Name), $($_.NumberOfLogicalProcessors) threads" }
Get-CimInstance Win32_VideoController | ForEach-Object {
  Say "GPU: $($_.Name), driver $($_.DriverVersion), $($_.CurrentRefreshRate) Hz"
}
$drive = Get-PSDrive -Name ($Root.Substring(0, 1))
Say "Free GB on $($drive.Name): $([math]::Round($drive.Free / 1GB, 1))"

Say ''
Say '--- Build tools ---'
foreach ($tool in 'git', 'cmake', 'ninja', 'clang', 'clang++', 'lld-link') {
  $found = Get-Command $tool -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($found) {
    $version = (& $found.Source --version | Select-Object -First 1)
    Say "$tool : $version [$($found.Source)]"
  } else { Say "$tool : not on PATH" }
}
$llvm = Join-Path $env:ProgramFiles 'LLVM\bin\clang.exe'
if (Test-Path $llvm) { Say "LLVM folder: $(& $llvm --version | Select-Object -First 1)" }
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (Test-Path $vswhere) {
  $installs = @(& $vswhere -all -products * -property installationPath)
  if ($installs.Count -eq 0) { Say 'Visual Studio: none found' }
  foreach ($vs in $installs) {
    Say "Visual Studio: $vs"
    $msvc = Join-Path $vs 'VC\Tools\MSVC'
    if (Test-Path $msvc) { Say "  C++ tools: $((Get-ChildItem $msvc -Directory | ForEach-Object Name) -join ', ')" }
    else { Say '  C++ tools: missing' }
    $vsClang = Join-Path $vs 'VC\Tools\Llvm\x64\bin\clang.exe'
    if (Test-Path $vsClang) { Say "  Clang: $(& $vsClang --version | Select-Object -First 1)" }
    else { Say '  Clang: missing' }
  }
} else { Say 'Visual Studio: installer not found' }
$sdkInclude = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\Include'
if (Test-Path $sdkInclude) { Say "Windows SDK: $((Get-ChildItem $sdkInclude -Directory | ForEach-Object Name) -join ', ')" }
else { Say 'Windows SDK: missing' }

Say ''
Say '--- ISO ---'
$isos = @(Get-ChildItem -LiteralPath $Root -Filter *.iso -File)
Say "ISO files found: $($isos.Count)"
foreach ($iso in $isos) {
  Say "$($iso.Name), $($iso.Length) bytes"
  $fs = [IO.File]::Open($iso.FullName, 'Open', 'Read', 'Read')
  try {
    function ReadAt([long]$Offset, [int]$Count) {
      $buffer = New-Object byte[] $Count
      $null = $fs.Seek($Offset, 'Begin')
      $got = 0
      while ($got -lt $Count) {
        $n = $fs.Read($buffer, $got, $Count - $got)
        if ($n -le 0) { break }
        $got += $n
      }
      return ,$buffer
    }
    $base = $null
    # The same partition offsets that the SDK v0.15.0 tries.
    foreach ($offset in 0L, 64288L, 132608L, 34078720L, 265879552L) {
      $magic = [Text.Encoding]::ASCII.GetString((ReadAt ($offset + 65536) 20))
      if ($magic -eq 'MICROSOFT*XBOX*MEDIA') { $base = $offset; break }
    }
    if ($null -eq $base) { Say '  NOT recognised as an Xbox 360 disc image'; continue }
    Say "  Xbox 360 disc image, game partition at $base"
    $header = ReadAt ($base + 65536) 28
    $sector = [BitConverter]::ToUInt32($header, 20)
    $size = [BitConverter]::ToUInt32($header, 24)
    if ($size -lt 14 -or $size -gt 33554432) { Say "  Bad root folder size $size"; continue }
    $table = ReadAt ($base + [long]$sector * 2048) ([int]$size)
    # Walk the folder's binary tree of entries.
    $stack = New-Object System.Collections.Generic.Stack[int]
    $seen = @{}
    $stack.Push(0)
    while ($stack.Count -gt 0) {
      $p = $stack.Pop()
      if ($seen.ContainsKey($p) -or ($p + 14) -gt $table.Length) { continue }
      $seen[$p] = $true
      $left = [BitConverter]::ToUInt16($table, $p) * 4
      $right = [BitConverter]::ToUInt16($table, $p + 2) * 4
      $length = [BitConverter]::ToUInt32($table, $p + 8)
      $isDir = ($table[$p + 12] -band 16) -ne 0
      $nameLength = $table[$p + 13]
      if (($p + 14 + $nameLength) -le $table.Length) {
        $name = [Text.Encoding]::ASCII.GetString($table, $p + 14, $nameLength)
        if ($isDir) { Say "  [folder] $name" } else { Say "  $name  $length" }
      }
      if ($left) { $stack.Push($left) }
      if ($right) { $stack.Push($right) }
    }
  } finally { $fs.Dispose() }
}

$Lines | Set-Content -LiteralPath $Out -Encoding UTF8
Write-Host ''
Write-Host "Saved to $Out. Nothing was installed." -ForegroundColor Green
