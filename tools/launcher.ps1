# The launcher window. "Madden 25.cmd" and the desktop shortcut start it.
# It updates the build when the project files changed, then starts the game with tools\4-boot.ps1.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'common.ps1')
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$PowerShellExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$SettingsFile = Join-Path $Root 'launcher.json'
$GameExe = Join-Path $Root 'out\build\win-amd64\RelWithDebInfo\madden25.exe'
$IconFile = Join-Path $PSScriptRoot 'launcher.ico'
$Resolutions = @(
  @{ Name = '720p (original)'; Scale = 1 },
  @{ Name = '1440p (sharp)'; Scale = 2 },
  @{ Name = '4K (sharpest, needs the most power)'; Scale = 3 }
)
$Displays = @(
  @{ Name = 'Borderless fullscreen'; Id = 'borderless'; Set = 'ui.fullscreen=true,ui.fullscreen_exclusive=false' },
  @{ Name = 'Exclusive fullscreen'; Id = 'exclusive'; Set = 'ui.fullscreen=true,ui.fullscreen_exclusive=true' },
  @{ Name = 'Window'; Id = 'window'; Set = 'ui.fullscreen=false,ui.window_width=1280,ui.window_height=720' }
)
$script:job = $null
$script:jobKind = ''
$script:jobError = $null
$script:jobStart = Get-Date

function Show-Problem([string]$Text) {
  [void][System.Windows.Forms.MessageBox]::Show($form, $Text, 'Madden 25', 'OK', 'Warning')
}

function Test-UpdateNeeded {
  if (-not (Test-Path -LiteralPath $GameExe)) { return $true }
  if (-not (Test-Path -LiteralPath $BuiltFrom)) { return $true }
  return ((Get-Content -LiteralPath $BuiltFrom -TotalCount 1) -ne (Get-SourceHash))
}

function Save-Settings {
  $settings = @{ scale = $Resolutions[$resolution.SelectedIndex].Scale; display = $Displays[$display.SelectedIndex].Id }
  $settings | ConvertTo-Json | Set-Content -LiteralPath $SettingsFile
}

# Runs one of the scripts in tools without a console window. The timer watches it.
function Start-Script([string]$Kind, [string]$Arguments) {
  $info = New-Object System.Diagnostics.ProcessStartInfo
  $info.FileName = $PowerShellExe
  $info.Arguments = "-NoProfile -ExecutionPolicy Bypass -OutputFormat Text $Arguments"
  $info.WorkingDirectory = $Root
  $info.UseShellExecute = $false
  $info.CreateNoWindow = $true
  $info.RedirectStandardError = $true
  $script:job = [System.Diagnostics.Process]::Start($info)
  $script:jobError = $script:job.StandardError.ReadToEndAsync()
  $script:jobKind = $Kind
  $script:jobStart = Get-Date
}

function Start-Update {
  $progressFile = Join-Path $Reports 'update-progress.txt'
  Set-Content -LiteralPath $progressFile -Value 'Starting the update...'
  Start-Script 'update' "-File `"$(Join-Path $PSScriptRoot 'update.ps1')`""
}

function Start-Game {
  $scale = $Resolutions[$resolution.SelectedIndex].Scale
  $set = "gpu.resolution_scale_x=$scale,gpu.resolution_scale_y=$scale,$($Displays[$display.SelectedIndex].Set)"
  Start-Script 'game' "-File `"$(Join-Path $PSScriptRoot '4-boot.ps1')`" -Set `"$set`""
  # Out of the way, so the game's window gets the focus.
  $form.WindowState = 'Minimized'
}

function Update-Window {
  $busy = $null -ne $script:job
  $play.Enabled = -not $busy
  $resolution.Enabled = -not $busy
  $display.Enabled = -not $busy
  $bar.Visible = $busy -and ($script:jobKind -eq 'update')
  if ($busy) { return }
  $isos = @(Get-ChildItem -LiteralPath $Root -Filter *.iso -File)
  if ($isos.Count -ne 1) {
    $play.Enabled = $false
    $play.Text = 'PLAY'
    $status.Text = if ($isos.Count -eq 0) { "Put your game ISO in $Root, then reopen this window." } else { "There is more than one ISO in $Root. Keep only the game." }
  } elseif (Test-UpdateNeeded) {
    $play.Text = 'UPDATE AND PLAY'
    $status.Text = 'An update is ready. It takes a few minutes, then the game starts.'
  } else {
    $play.Text = 'PLAY'
    $status.Text = 'Ready to play.'
  }
}

function Complete-Job {
  $kind = $script:jobKind
  $code = $script:job.ExitCode
  # A build helper can stay alive and keep the error stream open, so do not wait for its end forever.
  $problem = ''
  if ($script:jobError.Wait(2000)) { $problem = ([string]$script:jobError.Result).Trim() }
  $started = $script:jobStart
  $script:job.Dispose()
  $script:job = $null
  if ($problem.Length -gt 700) { $problem = $problem.Substring(0, 700) + '...' }

  if ($kind -eq 'update') {
    if ($code -eq 0) { Start-Game; Update-Window; $status.Text = 'Starting the game...'; return }
    Update-Window
    $status.Text = 'The update failed.'
    Show-Problem "The update failed. Send this to Claude:`n`n$problem"
    return
  }
  Update-Window
  $form.WindowState = 'Normal'
  if ($code -ne 0) { Show-Problem "The game could not start. Send this to Claude:`n`n$problem"; return }
  $run = Get-ChildItem -LiteralPath $Reports -Directory -Filter 'run-*' | Sort-Object Name | Select-Object -Last 1
  if (-not $run -or $run.CreationTime -lt $started.AddSeconds(-5)) { return }
  $exitFile = Join-Path $run.FullName 'exit.txt'
  if ((Test-Path -LiteralPath $exitFile) -and ((Get-Content -LiteralPath $exitFile -TotalCount 1) -notmatch '^Exit code 0 ')) {
    $status.Text = "The game crashed. Log: $($run.Name)"
    Show-Problem "The game closed unexpectedly. The log is saved in reports\$($run.Name). Tell Claude what was happening."
  }
}

function New-Shortcut {
  $path = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Madden 25.lnk'
  $shell = New-Object -ComObject WScript.Shell
  $link = $shell.CreateShortcut($path)
  $link.TargetPath = $PowerShellExe
  $link.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$(Join-Path $PSScriptRoot 'launcher.ps1')`""
  $link.WorkingDirectory = $Root
  $link.IconLocation = "$IconFile,0"
  $link.WindowStyle = 7
  $link.Save()
  $status.Text = 'The shortcut is on your desktop.'
}

# The window
$back = [System.Drawing.Color]::FromArgb(20, 24, 32)
$field = [System.Drawing.Color]::FromArgb(38, 45, 58)
$light = [System.Drawing.Color]::FromArgb(235, 238, 243)
$dim = [System.Drawing.Color]::FromArgb(160, 170, 185)
$green = [System.Drawing.Color]::FromArgb(46, 160, 67)

$form = New-Object System.Windows.Forms.Form
$form.Text = 'Madden 25'
$form.ClientSize = New-Object System.Drawing.Size(440, 420)
$form.StartPosition = 'CenterScreen'
$form.FormBorderStyle = 'FixedSingle'
$form.MaximizeBox = $false
$form.BackColor = $back
$form.ForeColor = $light
$form.Font = New-Object System.Drawing.Font('Segoe UI', 10)
try { $form.Icon = New-Object System.Drawing.Icon($IconFile) } catch { }

$title = New-Object System.Windows.Forms.Label
$title.Text = 'Madden 25'
$title.Font = New-Object System.Drawing.Font('Segoe UI', 24, [System.Drawing.FontStyle]::Bold)
$title.SetBounds(24, 18, 392, 50)

$resolutionLabel = New-Object System.Windows.Forms.Label
$resolutionLabel.Text = 'Resolution'
$resolutionLabel.ForeColor = $dim
$resolutionLabel.SetBounds(28, 84, 384, 22)

$resolution = New-Object System.Windows.Forms.ComboBox
$resolution.DropDownStyle = 'DropDownList'
$resolution.FlatStyle = 'Flat'
$resolution.BackColor = $field
$resolution.ForeColor = $light
$resolution.SetBounds(28, 108, 384, 30)
foreach ($item in $Resolutions) { [void]$resolution.Items.Add($item.Name) }

$displayLabel = New-Object System.Windows.Forms.Label
$displayLabel.Text = 'Display'
$displayLabel.ForeColor = $dim
$displayLabel.SetBounds(28, 146, 384, 22)

$display = New-Object System.Windows.Forms.ComboBox
$display.DropDownStyle = 'DropDownList'
$display.FlatStyle = 'Flat'
$display.BackColor = $field
$display.ForeColor = $light
$display.SetBounds(28, 170, 384, 30)
foreach ($item in $Displays) { [void]$display.Items.Add($item.Name) }

$play = New-Object System.Windows.Forms.Button
$play.Text = 'PLAY'
$play.FlatStyle = 'Flat'
$play.FlatAppearance.BorderSize = 0
$play.BackColor = $green
$play.ForeColor = [System.Drawing.Color]::White
$play.Font = New-Object System.Drawing.Font('Segoe UI', 16, [System.Drawing.FontStyle]::Bold)
$play.SetBounds(28, 224, 384, 64)

$bar = New-Object System.Windows.Forms.ProgressBar
$bar.Style = 'Marquee'
$bar.SetBounds(28, 298, 384, 8)
$bar.Visible = $false

$status = New-Object System.Windows.Forms.Label
$status.ForeColor = $dim
$status.SetBounds(28, 314, 384, 48)

$shortcut = New-Object System.Windows.Forms.LinkLabel
$shortcut.Text = 'Add desktop shortcut'
$shortcut.LinkColor = $light
$shortcut.SetBounds(28, 380, 190, 24)

$logs = New-Object System.Windows.Forms.LinkLabel
$logs.Text = 'Open logs folder'
$logs.LinkColor = $light
$logs.TextAlign = 'TopRight'
$logs.SetBounds(222, 380, 190, 24)

$form.Controls.AddRange(@($title, $resolutionLabel, $resolution, $displayLabel, $display, $play, $bar, $status, $shortcut, $logs))

# Saved choices
$scale = 2
$displayId = 'borderless'
if (Test-Path -LiteralPath $SettingsFile) {
  try {
    $saved = Get-Content -LiteralPath $SettingsFile -Raw | ConvertFrom-Json
    $scale = [int]$saved.scale
    if ($saved.display) { $displayId = [string]$saved.display }
  } catch { $scale = 2 }
}
$resolution.SelectedIndex = 1
for ($i = 0; $i -lt $Resolutions.Count; $i++) {
  if ($Resolutions[$i].Scale -eq $scale) { $resolution.SelectedIndex = $i }
}
$display.SelectedIndex = 0
for ($i = 0; $i -lt $Displays.Count; $i++) {
  if ($Displays[$i].Id -eq $displayId) { $display.SelectedIndex = $i }
}

$play.Add_Click({
  try {
    if (Get-Process -Name 'madden25' -ErrorAction SilentlyContinue) { Show-Problem 'The game is already running.'; return }
    Save-Settings
    if (Test-UpdateNeeded) { Start-Update } else { Start-Game; $status.Text = 'Starting the game...' }
    Update-Window
  } catch { Show-Problem "$_" }
})
$shortcut.Add_LinkClicked({ try { New-Shortcut } catch { Show-Problem "$_" } })
$logs.Add_LinkClicked({ try { Start-Process -FilePath 'explorer.exe' -ArgumentList "`"$Reports`"" } catch { Show-Problem "$_" } })

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 500
$timer.Add_Tick({
  if ($null -eq $script:job) { return }
  try {
    if ($script:job.HasExited) { Complete-Job; return }
    $elapsed = (Get-Date) - $script:jobStart
    if ($script:jobKind -eq 'update') {
      $step = Get-Content -LiteralPath (Join-Path $Reports 'update-progress.txt') -TotalCount 1 -ErrorAction SilentlyContinue
      $status.Text = '{0} ({1}:{2:00})' -f $step, [math]::Floor($elapsed.TotalMinutes), $elapsed.Seconds
    } elseif ($elapsed.TotalSeconds -gt 5) {
      $status.Text = 'The game is running.'
    }
  } catch { $script:job = $null; Update-Window; Show-Problem "$_" }
})
$form.Add_FormClosing({
  param($window, $closing)
  if (($null -ne $script:job) -and ($script:jobKind -eq 'update')) {
    $closing.Cancel = $true
    Show-Problem 'The update is still running. You can close this window when it is done.'
  }
})

Update-Window
$timer.Start()
[void]$form.ShowDialog()
$timer.Stop()
