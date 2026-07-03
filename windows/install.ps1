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
$scripts = @("snapnote.ps1", "snapclassify.ps1", "snapformat.ps1", "snapnote-watcher.ps1", "snapnote-hotkey.cs")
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
# Two acceptable wiring states, in priority order:
#   A. Pre-built .exe in windows\dist\ or %USERPROFILE%\.local\bin\  -> use it directly
#   B. No pre-built .exe -> compile from C# source using built-in csc.exe
#   C. Neither works -> print a clear error
#
# The pre-built .exe is produced by windows/build-hotkey-exe.ps1 using the
# built-in .NET Framework C# compiler (csc.exe). It requires no runtime
# dependencies beyond .NET Framework 4.x (ships with Windows 10/11).

$hotkeyShortcut = Join-Path $startupDir "snapnote-hotkey.lnk"
$binExe         = Join-Path $binDir "snapnote-hotkey.exe"
$distExe        = Join-Path $projectRoot "dist\snapnote-hotkey.exe"
$csSource       = Join-Path $binDir "snapnote-hotkey.cs"
$compiledExe    = $false

# --- State A: pre-built .exe (from dist/ or already in ~/.local/bin) ---
$prebuilt = $null
if (Test-Path $distExe) { $prebuilt = $distExe }
elseif (Test-Path $binExe) { $prebuilt = $binExe }

if ($prebuilt) {
    Copy-Item -Path $prebuilt -Destination $binExe -Force
    Write-Host "Hotkey binary:  $binExe (pre-built)" -ForegroundColor DarkGray
    $compiledExe = $true
}

# --- State B: compile from C# source using built-in csc.exe ---
if (-not $compiledExe) {
    $csc = "$env:windir\Microsoft.NET\Framework\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) {
        # Try 64-bit framework path
        $csc = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    }

    if (Test-Path $csc) {
        if (Test-Path $csSource) {
            Write-Host "Compiling snapnote-hotkey.exe from source..." -ForegroundColor Cyan
            & $csc /nologo /target:winexe `
                /reference:System.Windows.Forms.dll `
                /reference:System.Drawing.dll `
                /reference:System.dll `
                /out:"$binExe" `
                "$csSource" 2>&1 | Out-Null

            if ($LASTEXITCODE -eq 0 -and (Test-Path $binExe)) {
                Write-Host "Hotkey binary:  $binExe (compiled from source)" -ForegroundColor DarkGray
                $compiledExe = $true
            } else {
                Write-Warning "C# compilation failed."
            }
        } else {
            Write-Warning "C# source not found at $csSource (step 2 should have copied it)"
        }
    }
}

# --- Apply: create startup shortcut or print error ---
if ($compiledExe) {
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($hotkeyShortcut)
    $shortcut.TargetPath = $binExe
    $shortcut.Arguments = ""
    $shortcut.WorkingDirectory = $binDir
    $shortcut.Description = "snapnote Alt+Y global hotkey"
    $shortcut.Save()
    Write-Host "Installed startup shortcut -> $hotkeyShortcut" -ForegroundColor Green
} else {
    Write-Warning ""
    Write-Warning "No hotkey wiring available. To get Alt+Y working:" -ForegroundColor Yellow
    Write-Warning "  Build the .exe from source:" -ForegroundColor Yellow
    Write-Warning "    powershell -ExecutionPolicy Bypass -File windows\build-hotkey-exe.ps1" -ForegroundColor Yellow
    Write-Warning "  Then re-run this installer." -ForegroundColor Yellow
    Write-Warning "  (Requires .NET Framework 4.x, which ships with Windows 10/11.)" -ForegroundColor Yellow
    Write-Warning "" -ForegroundColor Yellow
}

Write-Host ""
Write-Host "=== install complete ===" -ForegroundColor Cyan
Write-Host "Next steps:"
Write-Host "  1. Edit $configPath to add your Ollama Cloud API key."
Write-Host "  2. If the hotkey wiring was skipped, re-run build-hotkey-exe.ps1 first:"
Write-Host "       powershell -ExecutionPolicy Bypass -File windows\build-hotkey-exe.ps1"
Write-Host "  3. Press Alt+Y. You should see a 'snapnote: capturing...' balloon tip"
Write-Host "     near the system tray confirming the hotkey fired, then the folder picker dialog."
Write-Host "  4. If nothing happens, check the system tray for the snapnote icon."
Write-Host ""
Write-Host "Day-to-day commands:"
Write-Host "  - View watcher status: Get-ScheduledTask -TaskName SnapnoteWatcher"
Write-Host "  - Restart watcher:     Restart-ScheduledTask -TaskName SnapnoteWatcher"
Write-Host "  - Tail watcher log:    Get-EventLog -LogName Application -Source 'PowerShell' -Newest 20"
Write-Host "  - Test hotkey manually:  $binExe"
Write-Host "    double-click in Explorer, then press Alt+Y"
