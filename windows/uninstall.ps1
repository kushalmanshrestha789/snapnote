# uninstall.ps1 — reverse of install.ps1.
# Removes the Task Scheduler task, the startup shortcut, and the user PATH entry.
# Does NOT remove the user's vault, config, or notes.

$ErrorActionPreference = 'SilentlyContinue'

$binDir     = Join-Path $env:USERPROFILE ".local\bin"
$startupDir = [Environment]::GetFolderPath("Startup")
$ahkShortcut = Join-Path $startupDir "snapnote-hotkey.lnk"
$taskName   = "SnapnoteWatcher"

Write-Host "=== snapnote uninstaller ===" -ForegroundColor Cyan

# 1. Stop and remove the Task Scheduler task
$task = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
if ($task) {
    Stop-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName $taskName -Confirm:$false
    Write-Host "Removed Task Scheduler task '$taskName'" -ForegroundColor Green
} else {
    Write-Host "Task Scheduler task '$taskName' not present" -ForegroundColor DarkGray
}

# 2. Remove the shell:startup shortcut
if (Test-Path $ahkShortcut) {
    Remove-Item $ahkShortcut -Force
    Write-Host "Removed startup shortcut" -ForegroundColor Green
} else {
    Write-Host "Startup shortcut not present" -ForegroundColor DarkGray
}

# 3. Remove %USERPROFILE%\.local\bin from user PATH
$userPath = [Environment]::GetEnvironmentVariable("PATH", "User")
$newPath = ($userPath -split ';' | Where-Object { $_ -ne $binDir }) -join ';'
if ($newPath -ne $userPath) {
    [Environment]::SetEnvironmentVariable("PATH", $newPath, "User")
    $env:PATH = ($env:PATH -split ';' | Where-Object { $_ -ne $binDir }) -join ';'
    Write-Host "Removed $binDir from user PATH" -ForegroundColor Green
} else {
    Write-Host "$binDir not on user PATH" -ForegroundColor DarkGray
}

# 4. Optionally remove the scripts (but keep config + vault)
$remove = Read-Host "Remove installed scripts from $binDir? (y/N)"
if ($remove -eq "y" -or $remove -eq "Y") {
    $scripts = @("snapnote.ps1", "snapclassify.ps1", "snapformat.ps1", "snapnote-watcher.ps1", "snapnote-cards.ps1", "snapnote-cards-ui.ps1", "snapnote-quiz.ps1", "snapnote-voice.ps1", "snaplink", "hotkey.ahk", "snapnote-hotkey.exe", "classifier_prompt.txt", "cards_preview_template.html", "snapnote-dashboard", "snapnote-dashboard.ps1")
    foreach ($s in $scripts) {
        $p = Join-Path $binDir $s
        if (Test-Path $p) {
            Remove-Item $p -Force
            Write-Host "Removed $p" -ForegroundColor Green
        }
    }
} else {
    Write-Host "Skipped script removal" -ForegroundColor DarkGray
}

Write-Host ""
Write-Host "=== uninstall complete ===" -ForegroundColor Cyan
Write-Host "Note: vault, config, and notes were NOT removed."
Write-Host "  Vault:   $env:USERPROFILE\Work\personal_notes\snapnotes"
Write-Host "  Config:  $env:USERPROFILE\.config\snapnote\config.json"
