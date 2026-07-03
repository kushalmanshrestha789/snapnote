# install.ps1 — one-shot installer for snapnote on Windows.
# Idempotent: re-running should be a no-op for already-configured steps.
# Run from PowerShell:  powershell -ExecutionPolicy Bypass -File install.ps1

$ErrorActionPreference = 'Stop'

$projectRoot = $PSScriptRoot
$binDir      = Join-Path $env:USERPROFILE ".local\bin"
$configDir   = Join-Path $env:USERPROFILE ".config\snapnote"
$vaultDir    = Join-Path $env:USERPROFILE "Work\personal_notes\snapnotes"
$startupDir  = [Environment]::GetFolderPath("Startup")

Write-Host "=== snapnote Windows installer ===" -ForegroundColor Cyan
Write-Host "User profile: $env:USERPROFILE"
Write-Host ""

# 1. Create directories
foreach ($dir in @($binDir, $configDir, $vaultDir)) {
    if (-not (Test-Path $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        Write-Host "Created $dir" -ForegroundColor Green
    }
}

# 2. Copy scripts to %USERPROFILE%\.local\bin
$scripts = @("snapnote.ps1", "snapclassify.ps1", "snapformat.ps1", "snapnote-watcher.ps1", "hotkey.ahk")
foreach ($s in $scripts) {
    $src = Join-Path $projectRoot $s
    $dst = Join-Path $binDir $s
    if (Test-Path $src) {
        Copy-Item -Path $src -Destination $dst -Force
        Write-Host "Installed $s -> $dst" -ForegroundColor Green
    } else {
        Write-Warning "Source missing: $src"
    }
}

# 3. Copy classifier prompt next to the scripts
$promptSrc = Join-Path $projectRoot "classifier_prompt.txt"
$promptDst = Join-Path $binDir "classifier_prompt.txt"
if (Test-Path $promptSrc) {
    Copy-Item -Path $promptSrc -Destination $promptDst -Force
    Write-Host "Installed classifier_prompt.txt -> $promptDst" -ForegroundColor Green
}

# 4. Set up config.json from example if not present
$configPath = Join-Path $configDir "config.json"
if (-not (Test-Path $configPath)) {
    Copy-Item -Path (Join-Path $projectRoot "config.example.json") -Destination $configPath
    Write-Host "Created $configPath (please add your API keys)" -ForegroundColor Yellow
} else {
    Write-Host "Config already exists at $configPath (left unchanged)" -ForegroundColor DarkGray
}

# 5. Add %USERPROFILE%\.local\bin to user PATH (no admin needed)
$userPath = [Environment]::GetEnvironmentVariable("PATH", "User")
if ($userPath -notlike "*$binDir*") {
    [Environment]::SetEnvironmentVariable("PATH", "$userPath;$binDir", "User")
    $env:PATH = "$env:PATH;$binDir"
    Write-Host "Added $binDir to user PATH" -ForegroundColor Green
} else {
    Write-Host "$binDir already on user PATH" -ForegroundColor DarkGray
}

# 6. Register the watcher with Task Scheduler
$taskName = "SnapnoteWatcher"
$existing = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
$action = New-ScheduledTaskAction -Execute "powershell.exe" `
    -Argument "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$binDir\snapnote-watcher.ps1`""
$trigger = New-ScheduledTaskTrigger -AtLogOn
$principal = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -RestartCount 3 `
    -RestartInterval (New-TimeSpan -Minutes 1)

if ($existing) {
    Set-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings | Out-Null
    Write-Host "Updated Task Scheduler task '$taskName'" -ForegroundColor Green
} else {
    Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description "snapnote AI auto-formatter watcher" | Out-Null
    Write-Host "Registered Task Scheduler task '$taskName'" -ForegroundColor Green
}

# 7. Start the task now (so the user doesn't have to log out/in to see it work)
Start-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue

# 8. AutoHotkey + shell:startup shortcut
#
# Strategy: install.ps1 copies hotkey.ahk into %USERPROFILE%\.local\bin\
# (in step 2 above), alongside snapnote.ps1. The hotkey script then uses
# A_ScriptDir to find its sibling. The startup shortcut points at the
# *copied* hotkey.ahk, not the repo's, so the wiring survives a repo move.
#
# AHK v1 vs v2 detection : hotkey.ahk has `#Requires AutoHotkey v2.0`.
# A v1 install (legacy "AutoHotkey.exe" in the system path) cannot run a
# v2 script — it will throw a syntax error on the `#Requires` line. So
# we check the install location, not just the exe name.

$ahkShortcut = Join-Path $startupDir "snapnote-hotkey.lnk"
$ahkScript   = Join-Path $binDir "hotkey.ahk"   # the copy, not the repo

# Probe well-known v2 install locations first (PATH order is unreliable).
$ahkV2Candidates = @(
    "$env:ProgramFiles\AutoHotkey\v2\AutoHotkey.exe"
    "${env:ProgramFiles(x86)}\AutoHotkey\v2\AutoHotkey.exe"
    "$env:LOCALAPPDATA\Programs\AutoHotkey\v2\AutoHotkey.exe"
)
$ahkExe = $null
foreach ($cand in $ahkV2Candidates) {
    if ($cand -and (Test-Path $cand)) {
        $ahkExe = Get-Item $cand
        break
    }
}
# Fallback: PATH lookup. May resolve to a v1 install (warn then).
if (-not $ahkExe) {
    $pathHit = Get-Command "AutoHotkey.exe" -ErrorAction SilentlyContinue
    if ($pathHit) {
        $ahkExe = Get-Item $pathHit.Source
    }
}

if (-not $ahkExe) {
    Write-Warning "AutoHotkey v2 is not installed."
    Write-Warning "Download from: https://www.autohotkey.com/download/"
    Write-Warning "After install, re-run this script to register the hotkey."
} elseif ($ahkExe.FullName -notmatch '\\v2\\') {
    Write-Warning "Found AutoHotkey at $($ahkExe.FullName)"
    Write-Warning "That looks like a v1 install. snapnote's hotkey.ahk requires v2."
    Write-Warning "Install v2 from https://www.autohotkey.com/download/ (choose 'v2.0')."
    Write-Warning "Then re-run this script to register the hotkey."
} else {
    if (Test-Path $ahkScript) {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($ahkShortcut)
        $shortcut.TargetPath = $ahkExe.FullName
        $shortcut.Arguments = "`"$ahkScript`""
        $shortcut.WorkingDirectory = $binDir
        $shortcut.Description = "snapnote Alt+Y global hotkey"
        $shortcut.Save()
        Write-Host "Installed startup shortcut -> $ahkShortcut" -ForegroundColor Green
        Write-Host "  Hotkey binary:  $($ahkExe.FullName)" -ForegroundColor DarkGray
        Write-Host "  Hotkey script:  $ahkScript"           -ForegroundColor DarkGray
    } else {
        Write-Warning "hotkey.ahk not found at $ahkScript (step 2 should have copied it)"
    }
}

Write-Host ""
Write-Host "=== install complete ===" -ForegroundColor Cyan
Write-Host "Next steps:"
Write-Host "  1. Edit $configPath to add your Ollama Cloud API key."
Write-Host "  2. If AutoHotkey was not found (or was the wrong version), install v2 from"
Write-Host "     https://www.autohotkey.com/download/ and re-run this script."
Write-Host "  3. Press Alt+Y. You should see a brief 'snapnote: capturing…' tooltip near the"
Write-Host "     cursor confirming the hotkey fired, then the folder picker dialog."
Write-Host "  4. If nothing happens at all, see the troubleshooting section in"
Write-Host "     windows/docs/windows-port-notes.md (under 'Hotkey is not firing')."
Write-Host ""
Write-Host "Day-to-day commands:"
Write-Host "  - View watcher status: Get-ScheduledTask -TaskName SnapnoteWatcher"
Write-Host "  - Restart watcher:     Restart-ScheduledTask -TaskName SnapnoteWatcher"
Write-Host "  - Tail watcher log:    Get-EventLog -LogName Application -Source 'PowerShell' -Newest 20"
Write-Host "  - Test hotkey manually:  $ahkScript   (double-click in Explorer, then press Alt+Y)"
