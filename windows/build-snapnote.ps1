# build-snapnote.ps1 — compile windows/snapnote.cs into a standalone
# GUI desktop application at windows/dist/snapnote.exe.
#
# Replace the hotkey daemon and PowerShell capture scripts with one
# integrated GUI app. Only the watcher + formatter remain as scripts.
#
# Usage (from the windows/ directory):
#   powershell -ExecutionPolicy Bypass -File build-snapnote.ps1

$ErrorActionPreference = 'Stop'

$projectRoot = $PSScriptRoot
$srcScript   = Join-Path $projectRoot "snapnote.cs"
$distDir     = Join-Path $projectRoot "dist"
$outExe      = Join-Path $distDir "snapnote.exe"

$csc = "$env:windir\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
}
if (-not (Test-Path $csc)) {
    Write-Host "ERROR: C# compiler not found." -ForegroundColor Red
    exit 1
}
if (-not (Test-Path $srcScript)) {
    Write-Host "ERROR: $srcScript not found." -ForegroundColor Red
    exit 1
}
if (-not (Test-Path $distDir)) { New-Item -ItemType Directory -Path $distDir -Force | Out-Null }

Write-Host "=== snapnote GUI build ===" -ForegroundColor Cyan
Write-Host "Source : $srcScript"
Write-Host "Output : $outExe"
Write-Host ""

& $csc /nologo /target:winexe `
    /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll `
    /reference:System.dll `
    /reference:System.Web.Extensions.dll `
    /reference:Microsoft.VisualBasic.dll `
    /out:"$outExe" "$srcScript" 2>&1

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if (-not (Test-Path $outExe)) { Write-Host "ERROR: $outExe not created."; exit 1 }

$sizeBytes = (Get-Item $outExe).Length
$hash = (Get-FileHash -Path $outExe -Algorithm SHA256).Hash

Write-Host "=== build complete ===" -ForegroundColor Cyan
Write-Host "Output : $outExe"        -ForegroundColor Green
Write-Host "Size   : $sizeBytes bytes" -ForegroundColor Green
Write-Host "SHA256 : $hash"          -ForegroundColor Green
Write-Host ""
Write-Host "To install:"
Write-Host "  Copy dist\snapnote.exe to %USERPROFILE%\.local\bin\"
Write-Host "  Update shell:startup shortcut to point at snapnote.exe (not snapnote-hotkey.exe)"
Write-Host ""
Write-Host "The app replaces snapnote-hotkey.exe + snapnote.ps1 + snapclassify.ps1."
Write-Host "The watcher (snapnote-watcher.ps1) and formatter (snapformat.ps1) still run separately."
