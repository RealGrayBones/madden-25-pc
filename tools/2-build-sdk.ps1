# Step 2: download ReXGlue v0.15.0 into .\sdk, apply our patches, build and install it.
# "Install" copies files into .\sdk\out\install and registers that folder for your
# user in HKCU\Software\Kitware\CMake\Packages\rexglue. It needs no administrator rights.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
if ($HasReadyEngine) { Write-Host 'This release has the engine ready to use.'; return }
if (-not (Test-Path $Python)) { throw 'Run tools\0-get-python.ps1 first.' }
Initialize-Toolchain

if (-not (Test-Path (Join-Path $Sdk '.git'))) {
  Invoke-Logged 'sdk-clone' "git -c core.longpaths=true -c core.autocrlf=false clone --branch $SdkTag --recurse-submodules https://github.com/rexglue/rexglue-sdk `"$Sdk`""
}
$head = (& git -C $Sdk rev-parse HEAD).Trim()
if ($head -ne $SdkCommit) { throw "The SDK is at $head, expected $SdkCommit ($SdkTag)." }

# Our SDK changes are one diff. The copy that is applied now is kept in sdk\.git, so a newer diff
# can first take back exactly the old one.
$applied = Join-Path $Sdk '.git\madden25-applied.diff'
$gitApply = "git -C `"$Sdk`" -c core.autocrlf=false apply --whitespace=nowarn"
$same = (Test-Path $patch) -and (Test-Path $applied) -and
  ((Get-FileHash -LiteralPath $patch).Hash -eq (Get-FileHash -LiteralPath $applied).Hash)
if (-not $same) {
  if (Test-Path $applied) {
    Invoke-Logged 'sdk-unpatch' "$gitApply --reverse `"$applied`""
    Remove-Item -LiteralPath $applied
  }
  if (Test-Path $patch) {
    Invoke-Logged 'sdk-patch' "$gitApply `"$patch`""
    Copy-Item -LiteralPath $patch -Destination $applied
  }
}

Push-Location $Sdk
try {
  $pythonPath = $Python.Replace('\', '/')
  $fresh = if (Test-ConfiguredElsewhere $Sdk) { ' --fresh' } else { '' }
  Invoke-Logged 'sdk-configure' "cmake --preset win-amd64$fresh -DREXGLUE_BUILD_TESTS=OFF `"-DPYTHON_EXECUTABLE=$pythonPath`""
  Invoke-Logged 'sdk-build' 'cmake --build out/build/win-amd64 --target install'
} finally { Pop-Location }
Invoke-Logged 'sdk-version' "`"$SdkInstall\bin\rexglue.exe`" --version"
Get-Content -LiteralPath (Join-Path $Reports 'sdk-version.log')
Write-Host 'SDK built and installed.' -ForegroundColor Green
