# snapnote-watcher.ps1 — watches the snapnotes/ vault recursively for raw
# notes and reformat them in place via snapformat.ps1.
# This is the Windows equivalent of the Linux snapnote-daemon.
# Direct port of the FileSystemWatcher pattern documented at:
#   https://learn.microsoft.com/en-us/dotnet/api/system.io.filesystemwatcher

$ErrorActionPreference = 'Stop'

$vault = Join-Path $env:USERPROFILE "Work\personal_notes\snapnotes"
$snapformat = Join-Path $PSScriptRoot "snapformat.ps1"

if (-not (Test-Path $vault)) {
    Write-Host "Vault not found at $vault — creating it."
    New-Item -ItemType Directory -Path $vault -Force | Out-Null
}

Write-Host "Snapnote Watcher started. Watching $vault..."

# Per-path debounce to handle duplicate events from a single save.
$script:lastFired = @{}
$debounceMs = 400

# Closure variables for the event handlers (set BEFORE the handlers are defined
# so that the lexical capture sees the right values).
$script:snapformatScript = $snapformat
$script:watchedVault = $vault

# Wait-for-file-ready: handles the case where Created fires before the file
# is fully written.
function Wait-FileReady {
    param([string]$Path, [int]$TimeoutSec = 30)
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        try {
            $s = [IO.File]::Open($Path, 'Open', 'Read', 'None')
            $s.Close()
            return $true
        } catch {
            Start-Sleep -Milliseconds 200
        }
    }
    return $false
}

$handler = {
    $fp = $Event.SourceEventArgs.FullPath
    if ([string]::IsNullOrEmpty($fp)) { return }

    # Only .md files
    if (-not ($fp -like '*.md')) { return }

    # Debounce per path
    $now = Get-Date
    if ($script:lastFired[$fp]) {
        $delta = ($now - $script:lastFired[$fp]).TotalMilliseconds
        if ($delta -lt $debounceMs) { return }
    }
    $script:lastFired[$fp] = $now

    # Loop-breaker: only act on files marked status: raw
    try {
        $content = Get-Content $fp -Raw -ErrorAction SilentlyContinue
        if (-not $content) { return }
        if ($content -notmatch 'status: raw') { return }
    } catch {
        return
    }

    if (Wait-FileReady $fp) {
        Write-Host "Detected raw note: $fp. Formatting..."
        try {
            & $script:snapformatScript $fp
            
            # Automatically generate Anki cards
            Write-Host "Generating Anki cards for $fp..."
            $cardsScript = Join-Path $PSScriptRoot "snapnote-cards.ps1"
            & $cardsScript $fp "-NoPreview"
        } catch {
            Write-Warning "Formatting or card generation failed for $fp`: $_"
        }
        Write-Host "Finished formatting $fp."
    }
}

$onError = {
    Write-Warning 'FileSystemWatcher buffer overflow or error — events may have been lost.'
    # Recovery: re-scan for any raw notes the watcher may have missed
    Get-ChildItem -Path $script:watchedVault -Recurse -Filter '*.md' -ErrorAction SilentlyContinue | ForEach-Object {
        try {
            $c = Get-Content $_.FullName -Raw -ErrorAction SilentlyContinue
            if ($c -and $c -match 'status: raw') {
                Write-Host "Re-processing: $($_.FullName)"
                & $script:snapformatScript $_.FullName
            }
        } catch { }
    }
}

# Use a runspace-friendly approach: define the watcher in the main scope but
# unregister cleanly on exit.
$watcher = [System.IO.FileSystemWatcher]::new($vault, '*.*')
$watcher.IncludeSubdirectories = $true
$watcher.InternalBufferSize = 65536
$watcher.NotifyFilter = [IO.NotifyFilters]::FileName -bor `
                       [IO.NotifyFilters]::DirectoryName -bor `
                       [IO.NotifyFilters]::LastWrite -bor `
                       [IO.NotifyFilters]::Size

Register-ObjectEvent -InputObject $watcher -EventName 'Changed' -Action $handler -SourceIdentifier 'fs.Changed' | Out-Null
Register-ObjectEvent -InputObject $watcher -EventName 'Created' -Action $handler -SourceIdentifier 'fs.Created' | Out-Null
Register-ObjectEvent -InputObject $watcher -EventName 'Error'   -Action $onError  -SourceIdentifier 'fs.Error'   | Out-Null

$watcher.EnableRaisingEvents = $true
Write-Host "Watches established."

try {
    while ($true) { Start-Sleep -Seconds 1 }
}
finally {
    Unregister-Event -SourceIdentifier fs.Changed -ErrorAction SilentlyContinue
    Unregister-Event -SourceIdentifier fs.Created -ErrorAction SilentlyContinue
    Unregister-Event -SourceIdentifier fs.Error   -ErrorAction SilentlyContinue
    $watcher.Dispose()
}
