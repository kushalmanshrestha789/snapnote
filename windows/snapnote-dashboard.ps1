# snapnote-dashboard.ps1 — launches the local Python snapnote-dashboard server on Windows.

$ErrorActionPreference = 'Stop'

$scriptDir = $PSScriptRoot
if (-not $scriptDir) {
    $scriptDir = Split-Path $MyInvocation.MyCommand.Path -Parent
}

$pyScript = Join-Path $scriptDir "snapnote-dashboard"
if (-not (Test-Path $pyScript)) {
    $pyScript = Join-Path $scriptDir "snapnote-dashboard.py"
}

if (-not (Test-Path $pyScript)) {
    Write-Host "Error: snapnote-dashboard server file not found." -ForegroundColor Red
    exit 1
}

# Run the Python server script
python $pyScript
