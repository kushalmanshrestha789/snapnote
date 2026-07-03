# build-hotkey-exe.ps1 — compile windows/hotkey.ahk to a standalone
# windows/dist/snapnote-hotkey.exe using Ahk2Exe (bundled with AutoHotkey v2).
#
# Why this exists : install.ps1 prefers a pre-built .exe over the
# AHK v2 runtime + .ahk combination. A standalone .exe removes the
# AutoHotkey v2 install dependency for end users — the .exe runs on
# any Windows 10/11 box with no prerequisites.
#
# What it does :
#   1. Locates Ahk2Exe.exe from a known v2 install location
#   2. Ensures windows/dist/ exists
#   3. Runs Ahk2Exe with /in=hotkey.ahk, /out=dist/snapnote-hotkey.exe,
#      /compress to shrink the binary
#   4. Reports the output size and SHA-256
#
# Requirements :
#   - AutoHotkey v2 installed (https://www.autohotkey.com/download/, pick v2.0)
#   - PowerShell 5.1+ (ships with Windows 10/11)
#   - Run from a regular PowerShell, NOT admin
#
# Usage :
#   cd windows
#   powershell -ExecutionPolicy Bypass -File build-hotkey-exe.ps1
#
# After it runs, commit windows/dist/snapnote-hotkey.exe so other
# users don't need AHK v2 to install.

$ErrorActionPreference = 'Stop'

$projectRoot = $PSScriptRoot
$srcScript   = Join-Path $projectRoot "hotkey.ahk"
$distDir     = Join-Path $projectRoot "dist"
$outExe      = Join-Path $distDir "snapnote-hotkey.exe"

# Ahk2Exe ships with AHK v2 in the standard install location.
# Probing well-known paths (registry lookup is slower; the v2 installer
# writes the path in HKLM, but a file-probe is enough for this one-time
# check).
$ahk2exeCandidates = @(
    "$env:ProgramFiles\AutoHotkey\v2\Compiler\Ahk2Exe.exe"
    "${env:ProgramFiles(x86)}\AutoHotkey\v2\Compiler\Ahk2Exe.exe"
    "$env:LOCALAPPDATA\Programs\AutoHotkey\v2\Compiler\Ahk2Exe.exe"
)
$ahk2exe = $null
foreach ($cand in $ahk2exeCandidates) {
    if ($cand -and (Test-Path $cand)) {
        $ahk2exe = (Get-Item $cand).FullName
        break
    }
}
# Fallback: PATH lookup.
if (-not $ahk2exe) {
    $pathHit = Get-Command "Ahk2Exe.exe" -ErrorAction SilentlyContinue
    if ($pathHit) { $ahk2exe = $pathHit.Source }
}

if (-not $ahk2exe) {
    Write-Host "ERROR: Ahk2Exe.exe not found." -ForegroundColor Red
    Write-Host ""
    Write-Host "Ahk2Exe ships with AutoHotkey v2. Install v2 from" -ForegroundColor Yellow
    Write-Host "  https://www.autohotkey.com/download/" -ForegroundColor Yellow
    Write-Host "and re-run this script." -ForegroundColor Yellow
    Write-Host ""
    Write-Host "If v2 is installed in a non-standard location, add its Compiler\" -ForegroundColor Yellow
    Write-Host "subdirectory to PATH and re-run." -ForegroundColor Yellow
    exit 1
}

if (-not (Test-Path $srcScript)) {
    Write-Host "ERROR: $srcScript not found." -ForegroundColor Red
    exit 1
}

# Ensure dist/ exists
if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
    Write-Host "Created $distDir" -ForegroundColor Green
}

Write-Host "=== snapnote hotkey build ===" -ForegroundColor Cyan
Write-Host "Source : $srcScript"
Write-Host "Output : $outExe"
Write-Host "Compiler: $ahk2exe"
Write-Host ""

# Build the args. /compress reduces the .exe size by ~50% via UPX.
$args = @(
    "/in"  "`"$srcScript`""
    "/out" "`"$outExe`""
    "/compress" "2"     # 2 = UPX-compress (best ratio, slightly slower startup)
)

Write-Host "Running Ahk2Exe ..." -ForegroundColor Cyan
$process = Start-Process -FilePath $ahk2exe -ArgumentList $args -NoNewWindow -Wait -PassThru
if ($process.ExitCode -ne 0) {
    Write-Host "Ahk2Exe failed with exit code $($process.ExitCode)" -ForegroundColor Red
    exit $process.ExitCode
}

if (-not (Test-Path $outExe)) {
    Write-Host "ERROR: Ahk2Exe reported success but $outExe was not created." -ForegroundColor Red
    exit 1
}

$sizeBytes = (Get-Item $outExe).Length
$sizeMB    = "{0:N2}" -f ($sizeBytes / 1MB)
$hash      = (Get-FileHash -Path $outExe -Algorithm SHA256).Hash

Write-Host ""
Write-Host "=== build complete ===" -ForegroundColor Cyan
Write-Host "Output : $outExe"           -ForegroundColor Green
Write-Host "Size   : $sizeMB MB ($sizeBytes bytes)" -ForegroundColor Green
Write-Host "SHA256 : $hash"             -ForegroundColor Green
Write-Host ""
Write-Host "Next steps:"
Write-Host "  1. Test the .exe: double-click $outExe in Explorer."
Write-Host "     The AHK v2 system-tray icon should appear. Press Alt+Y."
Write-Host "  2. If the hotkey fires, commit the binary:"
Write-Host "       git add windows/dist/snapnote-hotkey.exe"
Write-Host "       git commit -m 'chore(windows): ship pre-built snapnote-hotkey.exe'"
Write-Host "  3. install.ps1 will now use this .exe on any machine — no AHK v2 install needed."
