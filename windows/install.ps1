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

# 8. Global hotkey wiring
#
# Three acceptable wiring states, in priority order:
#   A. Pre-built .exe present  -> use it, no AHK runtime needed
#   B. AHK v2 runtime present  -> use it + hotkey.ahk
#   C. Neither present         -> print a clear error and stop
#
# State A is the recommended path for end users. To produce the .exe, run
# windows/build-hotkey-exe.ps1 once on a dev box that has AHK v2 installed,
# then commit windows/dist/snapnote-hotkey.exe to the repo. install.ps1 on
# every other machine then runs the .exe with no AHK install dependency.

$ahkShortcut = Join-Path $startupDir "snapnote-hotkey.lnk"
$distExe     = Join-Path (Join-Path $projectRoot "dist") "snapnote-hotkey.exe"
$binExe      = Join-Path $binDir "snapnote-hotkey.exe"
$binScript   = Join-Path $binDir "hotkey.ahk"

# --- State A: pre-built .exe ---
$useExe = $false
if (Test-Path $distExe) {
    # Copy the .exe to ~/.local/bin so the shortcut doesn't depend on
    # the repo location (same rationale as the .ahk copy in step 2).
    Copy-Item -Path $distExe -Destination $binExe -Force
    Write-Host "Installed snapnote-hotkey.exe -> $binExe (pre-built, no AHK v2 needed)" -ForegroundColor Green

    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($ahkShortcut)
    $shortcut.TargetPath = $binExe
    $shortcut.Arguments = ""
    $shortcut.WorkingDirectory = $binDir
    $shortcut.Description = "snapnote Alt+Y global hotkey"
    $shortcut.Save()
    Write-Host "Installed startup shortcut -> $ahkShortcut" -ForegroundColor Green
    $useExe = $true
}

# --- State B: AHK v2 runtime + .ahk ---
if (-not $useExe) {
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
    if (-not $ahkExe) {
        $pathHit = Get-Command "AutoHotkey.exe" -ErrorAction SilentlyContinue
        if ($pathHit) { $ahkExe = Get-Item $pathHit.Source }
    }

    if (-not $ahkExe) {
        Write-Warning ""
        Write-Warning "Neither windows/dist/snapnote-hotkey.exe nor AutoHotkey v2 was found." -ForegroundColor Yellow
        Write-Warning "To get the Alt+Y hotkey working, do one of:" -ForegroundColor Yellow
        Write-Warning "  1. Get windows/dist/snapnote-hotkey.exe from the snapnote repo and place it in $projectRoot\dist\" -ForegroundColor Yellow
        Write-Warning "     (or download a release that includes it). Re-run this script." -ForegroundColor Yellow
        Write-Warning "  2. Install AutoHotkey v2 from https://www.autohotkey.com/download/ and re-run this script." -ForegroundColor Yellow
        Write-Warning "" -ForegroundColor Yellow
    } elseif ($ahkExe.FullName -notmatch '\\v2\\') {
        Write-Warning ""
        Write-Warning "Found AutoHotkey at $($ahkExe.FullName) but that looks like a v1 install." -ForegroundColor Yellow
        Write-Warning "snapnote's hotkey.ahk requires v2. Install v2 from https://www.autohotkey.com/download/" -ForegroundColor Yellow
        Write-Warning "(choose 'v2.0') and re-run this script. Or get windows/dist/snapnote-hotkey.exe instead." -ForegroundColor Yellow
        Write-Warning "" -ForegroundColor Yellow
    } else {
        if (Test-Path $binScript) {
            $shell = New-Object -ComObject WScript.Shell
            $shortcut = $shell.CreateShortcut($ahkShortcut)
            $shortcut.TargetPath = $ahkExe.FullName
            $shortcut.Arguments = "`"$binScript`""
            $shortcut.WorkingDirectory = $binDir
            $shortcut.Description = "snapnote Alt+Y global hotkey"
            $shortcut.Save()
            Write-Host "Installed startup shortcut -> $ahkShortcut" -ForegroundColor Green
            Write-Host "  Hotkey binary:  $($ahkExe.FullName)" -ForegroundColor DarkGray
            Write-Host "  Hotkey script:  $binScript"           -ForegroundColor DarkGray
        } else {
            Write-Warning "hotkey.ahk not found at $binScript (step 2 should have copied it)"
        }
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
Write-Host "  - Test hotkey manually:  $binExe   (or $binScript)"
Write-Host "    double-click in Explorer, then press Alt+Y"
