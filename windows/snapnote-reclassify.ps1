#!/usr/bin/env pwsh
# snapnote-reclassify.ps1 — Walk the vault, find every raw note, classify it,
# and if the suggested folder differs from where it lives, ask the user
# whether to move it there and run snapformat on it.
#
# Usage: .\snapnote-reclassify.ps1 [-All]
#   -All      skip interactive prompt; reclassify every raw note
#
# Each processed note:
#   1. Calls snapclassify.ps1 on the file's content
#   2. Compares the classified folder with the file's actual subfolder
#   3. If they differ: asks the user whether to move + format
#   4. If yes: moves the file to the correct folder and runs snapformat.ps1
#
# Uses the same config, API keys, and fallback-to-root contract as the
# rest of the snapnote pipeline.

$ErrorActionPreference = 'Stop'

$scriptDir = $PSScriptRoot
$configFile = Join-Path $env:USERPROFILE ".config\snapnote\config.json"
$vault = Join-Path $env:USERPROFILE "Work\personal_notes\snapnotes"

# Resolve sibling scripts
$snapclassify = Join-Path $scriptDir "snapclassify.ps1"
$snapformat = Join-Path $scriptDir "snapformat.ps1"

if (-not (Test-Path $configFile)) {
    Write-Host "Error: Config file not found at $configFile" -ForegroundColor Red
    exit 1
}

# Load config
try {
    $config = Get-Content $configFile -Raw | ConvertFrom-Json
} catch {
    Write-Host "Error: Config file is not valid JSON." -ForegroundColor Red
    exit 1
}

# Ensure vault subfolder exists
if (-not (Test-Path $vault)) {
    New-Item -ItemType Directory -Path $vault -Force | Out-Null
}

# Collect all .md files with "status: raw" in frontmatter
$rawFiles = Get-ChildItem -Path $vault -Recurse -Filter '*.md' -File 2>$null |
    Where-Object { (Get-Content $_.FullName -Head 5) -match 'status:\s*raw' } |
    ForEach-Object { $_.FullName }

if ($rawFiles.Count -eq 0) {
    Write-Host "No raw notes found in $vault."
    exit 0
}

Write-Host "Found $($rawFiles.Count) raw note(s) with status: raw"
Write-Host ""

# Collect mismatches: each entry is [PSCustomObject] with filepath, predicted, current
$mismatches = [System.Collections.Generic.List[object]]::new()

foreach ($file in $rawFiles) {
    # Get current folder relative to snapnotes
    $relPath = $file -replace [regex]::Escape($vault.TrimEnd('\')) + '\\', ''
    $currentFolder = Split-Path $relPath -Parent

    # If file is directly in snapnotes/ (no subfolder), show "root"
    if (-not $currentFolder -or $currentFolder -eq $relPath) {
        $currentShow = "root"
    } else {
        $currentShow = $currentFolder
    }

    # Get note content (skip frontmatter between --- delimiters)
    $allContent = Get-Content $file -Raw
    $lines = $allContent -split "`n"
    $contentStart = -1
    $foundFirst = $false
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i].Trim() -eq '---' -and $foundFirst) {
            $contentStart = $i + 1
            break
        }
        if ($lines[$i].Trim() -eq '---') {
            $foundFirst = $true
        }
    }
    if ($contentStart -eq -1) {
        continue
    }
    $noteContent = $lines[$contentStart..($lines.Count-1)] -join "`n"

    # Call snapclassify via stdin to get the suggested folder
    $predicted = $null
    try {
        $predicted = $noteContent | & $snapclassify
        $predicted = $predicted.Trim()
    } catch {
        $predicted = "root"
    }

    # If predicted = "root" and current = "root", already in the right place
    if ($predicted -eq "root" -and $currentShow -eq "root") {
        continue
    }

    # If they differ, it's a mismatch
    if ($predicted -ne $currentShow) {
        $mismatches.Add([PSCustomObject]@{
            Filepath   = $file
            Predicted  = $predicted
            Current    = $currentShow
        })
    }
}

if ($mismatches.Count -eq 0) {
    Write-Host "All raw notes are already in their correct folders."
    exit 0
}

# Display each mismatch
Write-Host ""
Write-Host "Found $($mismatches.Count) raw note(s) that should be in a different folder:" -ForegroundColor Yellow
Write-Host ""

for ($i = 0; $i -lt $mismatches.Count; $i++) {
    $m = $mismatches[$i]
    Write-Host "  [$($i + 1)] $(Split-Path $m.Filepath -Leaf)"
    Write-Host "      Current: $($m.Current) → Suggested: $($m.Predicted)"
}

Write-Host ""

# Ask user which to reclassify
Write-Host "Which notes to reclassify? (comma-separated numbers, 'a' = all, 'q' = quit)"
$choice = (Read-Host).Trim()

if ($choice -eq 'q' -or $choice -eq 'Q') {
    Write-Host "Cancelled."
    exit 0
}

function Process-Note {
    param(
        [string]$Filepath,
        [string]$Predicted,
        [string]$Current
    )

    # Resolve destination path
    $destDir = if ($Predicted -eq "root") {
        $vault
    } else {
        $newPath = Join-Path $vault $Predicted
        if (-not (Test-Path $newPath)) {
            New-Item -ItemType Directory -Path $newPath -Force | Out-Null
        }
        $newPath
    }

    $baseName = Split-Path $Filepath -Leaf
    $destPath = Join-Path $destDir $baseName

    # Move the file
    Move-Item -Path $Filepath -Destination $destPath -Force

    if ($Current -ne "root" -and $Predicted -ne "root") {
        Write-Host "  Moved: $baseName → $Predicted/" -ForegroundColor Green
    } else {
        if ($Predicted -eq "root") {
            Write-Host "  Moved: $baseName → root (snapnotes/)" -ForegroundColor Green
        } else {
            Write-Host "  Moved: $baseName → $Predicted/" -ForegroundColor Green
        }
    }

    # Run snapformat to transform it
    if (Test-Path $snapformat) {
        Write-Host "  Formatting: $baseName"
        try {
            & $snapformat $destPath 2>&1 | Out-Null
            if ($LASTEXITCODE -eq 0) {
                Write-Host "  ✓ $baseName reclassified." -ForegroundColor Green
            } else {
                Write-Host "  ✗ Formatting failed for $baseName" -ForegroundColor Red
            }
        } catch {
            $err = $_ | Out-String
            $msg = "  ✗ Formatting failed for {0}: {1}" -f $baseName, $err
            Write-Host $msg -ForegroundColor Red
        }
    } else {
        Write-Host "  ⚠ snapformat not found — file moved but not formatted." -ForegroundColor Yellow
    }
}

# Process selected notes
if ($choice -eq 'a' -or $choice -eq 'A') {
    foreach ($m in $mismatches) {
        Process-Note -Filepath $m.Filepath -Predicted $m.Predicted -Current $m.Current
    }
} else {
    $numbers = $choice -split ',' | ForEach-Object { $_.Trim() }
    foreach ($num in $numbers) {
        $idx = [int]$num - 1
        if ($idx -ge 0 -and $idx -lt $mismatches.Count) {
            $m = $mismatches[$idx]
            Process-Note -Filepath $m.Filepath -Predicted $m.Predicted -Current $m.Current
        }
    }
}

Write-Host ""
Write-Host "Done."
