# Installs the build tools that are missing, with winget, the installer that is part of Windows. The
# launcher starts this as administrator, so Windows asks once. Running it accepts the licenses of the
# tools. The launcher checks afterwards what is really there, so this only reports what it did.
#   install-tools.ps1 -Tools git,studio,llvm
param([Parameter(Mandatory)][ValidatePattern('^(git|studio|llvm)(,(git|studio|llvm))*$')][string]$Tools)
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Reports = Join-Path $Root 'reports'
New-Item -ItemType Directory -Force -Path $Reports | Out-Null
$progress = Join-Path $Reports 'tools-progress.txt'
$log = Join-Path $Reports 'install-tools.log'

$packages = @{
  git    = @('Git', @('--id', 'Git.Git', '--silent'))
  # The build is made with the 2022 version. Its own window shows how far it is.
  studio = @('the Microsoft C++ tools', @('--id', 'Microsoft.VisualStudio.2022.BuildTools', '--force', '--override',
    '"--passive --wait --norestart --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"'))
  # --force also replaces the version for ARM PCs.
  llvm   = @('LLVM', @('--id', 'LLVM.LLVM', '--version', '22.1.8', '--architecture', 'x64', '--silent', '--force'))
}

"Started $(Get-Date -Format s) for $Tools" | Set-Content -LiteralPath $log
$list = @($Tools -split ',' | Select-Object -Unique)
$failed = 0
for ($i = 0; $i -lt $list.Count; $i++) {
  $name, $options = $packages[$list[$i]]
  "Installing $name, $($i + 1) of $($list.Count)..." | Set-Content -LiteralPath $progress
  $arguments = @('install', '--exact', '--source', 'winget', '--accept-package-agreements', '--accept-source-agreements') + $options
  $out = Join-Path $Reports "install-$($list[$i]).txt"
  try {
    $process = Start-Process -FilePath 'winget' -ArgumentList $arguments -NoNewWindow -PassThru -RedirectStandardOutput $out
    $null = $process.Handle  # Without this, the exit code is lost.
    $process.WaitForExit()
    $code = $process.ExitCode
  } catch {
    $code = "$_"
  }
  "$name`: $code" | Add-Content -LiteralPath $log
  if ($code -ne 0) { $failed++ }
}
'Checking...' | Set-Content -LiteralPath $progress
exit $failed
