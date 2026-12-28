# Puts a portable copy of Python 3.13.17 in .\toolchain\python. The SDK build needs Python 3
# to generate one header. Nothing is installed in Windows: no PATH or registry changes.
# To undo, delete .\toolchain.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$Root = Split-Path -Parent $PSScriptRoot
$Folder = Join-Path $Root 'toolchain\python'
$Exe = Join-Path $Folder 'python.exe'
$Url = 'https://www.python.org/ftp/python/3.13.17/python-3.13.17-embed-amd64.zip'
$Size = 11441267

if (-not (Test-Path $Exe)) {
  New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Folder) | Out-Null
  $zip = Join-Path $Root 'toolchain\python.zip'
  [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
  Write-Host "Downloading $Url (11 MB)"
  Invoke-WebRequest -Uri $Url -OutFile $zip -UseBasicParsing
  $got = (Get-Item -LiteralPath $zip).Length
  if ($got -ne $Size) { throw "The download is $got bytes, expected $Size. Nothing was unpacked." }
  # Next to it first, so that a build that was stopped never leaves half of it.
  $new = "$Folder.new"
  foreach ($path in $new, $Folder) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force } }
  Expand-Archive -LiteralPath $zip -DestinationPath $new
  Move-Item -LiteralPath $new -Destination $Folder
}
# Check the publisher's signature before running it.
$signature = Get-AuthenticodeSignature -LiteralPath $Exe
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Python Software Foundation') {
  throw "python.exe is not validly signed by the Python Software Foundation (status: $($signature.Status)). It was not run."
}
$version = & $Exe --version
if ($LASTEXITCODE -ne 0) { throw 'python.exe did not run.' }
Write-Host "$version is ready in $Folder" -ForegroundColor Green
