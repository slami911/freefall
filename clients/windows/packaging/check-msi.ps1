<#
.SYNOPSIS
  Install the built Freefall MSI, check what a user sees, then remove it.

.DESCRIPTION
  For a throwaway Windows machine (the msi CI job), run as administrator. It
  installs the MSI silently and checks:
  - Apps and features lists Freefall (an uninstall entry named Freefall, with
    its version and the uninstall command);
  - the Start menu entry "Freefall" points at freefall.cmd in the install folder;
  - the installed files are there, and the installed brain imports, with the
    parts of pywin32 that mcp uses;
  - bin\ is on the machine PATH, and freefall-brain.cmd and freefall-windows.exe
    found by name there are the installed ones;
  - removing it takes away the entry, the Start menu entry, the folder and the
    PATH entry.
  Both msiexec logs are written next to the MSI.

.EXAMPLE
  pwsh clients/windows/packaging/check-msi.ps1 -Msi clients/windows/packaging/out/Freefall-0.3.0-x64.msi
#>
param(
  [Parameter(Mandatory = $true)] [string] $Msi,
  # Default: the version in the file name build-msi.ps1 gives it.
  [string] $Version = ""
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$Msi = (Resolve-Path -LiteralPath $Msi).Path
if (-not $Version) {
  if ((Split-Path -Leaf $Msi) -notmatch '^Freefall-(\d+\.\d+\.\d+)-x64\.msi$') { throw "pass -Version: no version in the file name $Msi" }
  $Version = $Matches[1]
}
$Logs = Split-Path -Parent $Msi
$InstallDir = Join-Path $env:ProgramFiles "Freefall"
$Shortcut = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\Freefall.lnk"
$DesktopShortcut = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\Freefall Desktop.lnk"
$UserDesktopFolder = [Environment]::ExpandEnvironmentVariables((Get-ItemPropertyValue -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders" -Name Desktop))
$DesktopLinkCandidates = @(
  (Join-Path $UserDesktopFolder "Freefall.lnk"),
  (Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::CommonDesktopDirectory)) "Freefall.lnk")
)
$UninstallKeys = @(
  "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*",
  "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*"
)

function Get-AppsEntry {
  @(Get-ItemProperty -Path $UninstallKeys -ErrorAction SilentlyContinue |
    Where-Object { $_.PSObject.Properties["DisplayName"] -and $_.DisplayName -ceq "Freefall" })
}

function Invoke-Msiexec([string[]] $Arguments) {
  $p = Start-Process -FilePath "msiexec.exe" -ArgumentList $Arguments -Wait -PassThru
  # 3010: done, a restart is needed to finish; 1641: done, a restart was started.
  if ($p.ExitCode -notin @(0, 3010, 1641)) { throw "msiexec $($Arguments -join ' ') exited with $($p.ExitCode)" }
}

if (Get-AppsEntry) { throw "Freefall is already installed on this machine; this check needs a clean one" }

Write-Host "install"
Invoke-Msiexec @("/i", "`"$Msi`"", "/qn", "/norestart", "/l*v", "`"$(Join-Path $Logs 'install.log')`"")

$Entry = @(Get-AppsEntry)
if ($Entry.Count -ne 1) { throw "Apps and features: expected one Freefall entry, found $($Entry.Count)" }
$Entry = $Entry[0]
if ($Entry.DisplayVersion -ne $Version) { throw "Apps and features: version $($Entry.DisplayVersion), expected $Version" }
if ($Entry.Publisher -ne "Freefall") { throw "Apps and features: publisher '$($Entry.Publisher)'" }
if (-not ($Entry.UninstallString -match "MsiExec\.exe")) { throw "Apps and features: no uninstall command ($($Entry.UninstallString))" }
Write-Host "Apps and features: $($Entry.DisplayName) $($Entry.DisplayVersion)"

foreach ($f in @("freefall.cmd", "freefall-brain.cmd", "bin\freefall-brain.cmd", "bin\freefall-windows.exe", "brain\python\python.exe", "desktop\Freefall.Desktop.exe", "desktop\freefall.ico", "desktop\transcribe.py", "LICENSE.txt")) {
  if (-not (Test-Path -LiteralPath (Join-Path $InstallDir $f))) { throw "missing after install: $f" }
}

# What a user types in a new CMD window finds both commands on PATH (public
# #1105: freefall-brain.cmd was only in the install folder, not on PATH). A new
# terminal reads PATH from the registry; this process still has the old one.
# The installer adds bin\ to the machine PATH (System="yes"), and the
# uninstall takes it away again (public #1131).
function Get-MachinePathEntries {
  @(([Environment]::GetEnvironmentVariable("Path", "Machine") + "") -split ";" |
    Where-Object { $_ } | ForEach-Object { $_.TrimEnd("\") })
}
$BinDir = Join-Path $InstallDir "bin"
if ((Get-MachinePathEntries) -notcontains $BinDir) { throw "machine PATH is missing $BinDir" }
# cmd.exe and where.exe look in the current folder before PATH: run from one
# with no launcher in it, so only the installed copy can answer (public #1131).
Push-Location -LiteralPath $env:TEMP
$OldPath = $env:Path
$env:Path = [Environment]::GetEnvironmentVariable("Path", "Machine") + ";" + [Environment]::GetEnvironmentVariable("Path", "User")
try {
  foreach ($Name in @("freefall-brain.cmd", "freefall-windows.exe")) {
    $Found = @(& where.exe $Name 2>$null)
    if ($LASTEXITCODE -ne 0 -or -not $Found) { throw "$Name is not on PATH after install" }
    $Want = Join-Path $BinDir $Name
    if ($Found[0].Trim() -ne $Want) { throw "$Name resolves to '$($Found[0])', expected '$Want'" }
    Write-Host "on PATH: $Name -> $($Found[0])"
  }
  # By name, through the bin\ launcher, to the brain: it answers --help.
  $Help = & cmd.exe /d /c "freefall-brain.cmd --help" | Out-String
  if ($LASTEXITCODE -ne 0 -or $Help -notmatch "usage") { throw "freefall-brain.cmd --help by name failed: $Help" }
  Write-Host "freefall-brain.cmd by name: starts the brain"
} finally {
  $env:Path = $OldPath
  Pop-Location
}
# The launchers keep CRLF line ends (cmd can miss a goto label in LF-only files).
$Launcher = [IO.File]::ReadAllText((Join-Path $InstallDir "freefall.cmd"))
if ($Launcher -match "[^\r]`n") { throw "freefall.cmd was installed with LF-only line ends" }

if (-not (Test-Path -LiteralPath $Shortcut)) { throw "no Start menu entry at $Shortcut" }
$Link = (New-Object -ComObject WScript.Shell).CreateShortcut($Shortcut)
$Want = Join-Path $InstallDir "freefall.cmd"
if ($Link.TargetPath -ne $Want) { throw "the Start menu entry points at '$($Link.TargetPath)', expected '$Want'" }
Write-Host "Start menu: Freefall -> $($Link.TargetPath)"
if (-not (Test-Path -LiteralPath $DesktopShortcut)) { throw "no desktop Start menu entry at $DesktopShortcut" }
$DesktopLink = (New-Object -ComObject WScript.Shell).CreateShortcut($DesktopShortcut)
$DesktopWant = Join-Path $InstallDir "desktop\Freefall.Desktop.exe"
if ($DesktopLink.TargetPath -ne $DesktopWant) { throw "the desktop Start menu entry points at '$($DesktopLink.TargetPath)', expected '$DesktopWant'" }
Write-Host "Start menu: Freefall Desktop -> $($DesktopLink.TargetPath)"

$DesktopLinkPath = $DesktopLinkCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $DesktopLinkPath) { throw "no Freefall desktop shortcut in user or common desktop: $($DesktopLinkCandidates -join \", \")" }
$DesktopIconLink = (New-Object -ComObject WScript.Shell).CreateShortcut($DesktopLinkPath)
if ($DesktopIconLink.TargetPath -ne $DesktopWant) { throw "the desktop shortcut points at '$($DesktopIconLink.TargetPath)', expected '$DesktopWant'" }
if ([string]::IsNullOrWhiteSpace($DesktopIconLink.IconLocation)) { throw "the desktop shortcut has no icon resource" }
Write-Host "Desktop shortcut: Freefall -> $($DesktopIconLink.TargetPath)"

# Exercise the actual installed GUI executable and its bundled runtime.
$DesktopExe = Join-Path $InstallDir "desktop\Freefall.Desktop.exe"
$DesktopLog = Join-Path $env:LOCALAPPDATA "Freefall\Logs\desktop.log"
if (Test-Path -LiteralPath $DesktopLog) { Remove-Item -LiteralPath $DesktopLog -Force }
$DesktopProcess = Start-Process -FilePath $DesktopExe -ArgumentList "--smoke-test" -WorkingDirectory (Split-Path -Parent $DesktopExe) -PassThru
try {
  if (-not $DesktopProcess.WaitForInputIdle(15000)) {
    $DesktopProcess.Refresh()
    if ($DesktopProcess.HasExited) { throw "Freefall Desktop exited during startup (exit code $($DesktopProcess.ExitCode))" }
  }

  # The app must prove that both the Rust client and bundled Python brain can
  # execute, not merely that the MSI copied their files.
  $RuntimePassed = $false
  $Deadline = (Get-Date).AddSeconds(45)
  do {
    $DesktopProcess.Refresh()
    if ($DesktopProcess.HasExited) {
      if (Test-Path -LiteralPath $DesktopLog) { Get-Content $DesktopLog | ForEach-Object { Write-Host $_ } }
      throw "Freefall Desktop exited during its runtime self-test (exit code $($DesktopProcess.ExitCode))"
    }
    if (Test-Path -LiteralPath $DesktopLog) {
      $LogText = Get-Content -LiteralPath $DesktopLog -Raw
      if ($LogText -match "Runtime self-test completed successfully\.") { $RuntimePassed = $true; break }
      if ($LogText -match "self-test failed") {
        Get-Content -LiteralPath $DesktopLog | ForEach-Object { Write-Host $_ }
        throw "Freefall Desktop runtime self-test failed"
      }
    }
    Start-Sleep -Seconds 1
  } while ((Get-Date) -lt $Deadline)
  if (-not $RuntimePassed) {
    if (Test-Path -LiteralPath $DesktopLog) { Get-Content $DesktopLog | ForEach-Object { Write-Host $_ } }
    throw "Freefall Desktop did not complete its runtime self-test within 45 seconds"
  }

  if ($DesktopProcess.MainWindowHandle -eq [IntPtr]::Zero) { throw "Freefall Desktop is running but did not create its main window" }
  if ($DesktopProcess.MainWindowTitle -cne "Freefall") {
    throw "Freefall Desktop did not reach its main window. Actual window title: '$($DesktopProcess.MainWindowTitle)'"
  }
  $ExeIcon = [System.Drawing.Icon]::ExtractAssociatedIcon($DesktopExe)
  if ($null -eq $ExeIcon) { throw "Freefall Desktop executable has no embedded application icon" }
  $ExeIcon.Dispose()
  Write-Host "Desktop GUI launch and runtime self-test: PASS (main window, icon, Rust client and Python brain)"
} finally {
  if (-not $DesktopProcess.HasExited) {
    [void]$DesktopProcess.CloseMainWindow()
    if (-not $DesktopProcess.WaitForExit(5000)) { $DesktopProcess.Kill() }
  }
}

# Run a real offline task through the installed Rust client and bundled Python
# brain. This exercises capture, local WebSocket startup, the model adapter and
# the safety-gated dry-run path without sending data to a cloud service.
$Client = Join-Path $InstallDir "bin\freefall-windows.exe"
$OldProvider = $env:FREEFALL_PROVIDER
$OldDecider = $env:FREEFALL_DECIDER
$OldStt = $env:FREEFALL_STT
try {
  $env:FREEFALL_PROVIDER = "fake:demo"
  $env:FREEFALL_DECIDER = "local"
  $env:FREEFALL_STT = "off"
  $Listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
  $Listener.Start()
  $BrainPort = $Listener.LocalEndpoint.Port
  $Listener.Stop()
  $BrainUrl = "ws://127.0.0.1:$BrainPort/v1/session"
  $ClientOutput = & $Client --brain $BrainUrl --yes --text "offline Windows installer smoke test" --mode dry-run --seconds 60 2>&1 | Out-String
  $ClientExit = $LASTEXITCODE
  Write-Host $ClientOutput
  if ($ClientExit -ne 0) { throw "the installed Freefall client/brain dry-run failed (exit code $ClientExit)" }
  if ($ClientOutput -notmatch "(?i)dry run finished|dry-run|dry run") { throw "the installed client did not report a completed dry-run" }
  Write-Host "Offline Rust client + Python brain end-to-end smoke test: PASS"
} finally {
  $env:FREEFALL_PROVIDER = $OldProvider
  $env:FREEFALL_DECIDER = $OldDecider
  $env:FREEFALL_STT = $OldStt
}

$Python = Join-Path $InstallDir "brain\python\python.exe"
& $Python -I -B -c "import freefall.cli, pywintypes, win32api, win32con, win32job, mcp.os.win32.utilities; print('installed brain imports')"
if ($LASTEXITCODE -ne 0) { throw "the installed brain does not import" }

Write-Host "uninstall"
Invoke-Msiexec @("/x", "`"$Msi`"", "/qn", "/norestart", "/l*v", "`"$(Join-Path $Logs 'uninstall.log')`"")
if (Get-AppsEntry) { throw "Apps and features still lists Freefall after uninstall" }
if (Test-Path -LiteralPath $Shortcut) { throw "the Start menu entry is still there after uninstall" }
if (Test-Path -LiteralPath $DesktopShortcut) { throw "the desktop Start menu entry is still there after uninstall" }
foreach ($Candidate in $DesktopLinkCandidates) { if (Test-Path -LiteralPath $Candidate) { throw "the Freefall desktop shortcut is still there after uninstall: $Candidate" } }
if (Test-Path -LiteralPath $InstallDir) { throw "$InstallDir is still there after uninstall" }
if ((Get-MachinePathEntries) -contains $BinDir) { throw "machine PATH still has $BinDir after uninstall" }
Write-Host "install check: PASS"
