# build-hotkey-exe.ps1 — compile windows/snapnote-hotkey.cs to a standalone
# windows/dist/snapnote-hotkey.exe using the built-in .NET Framework C# compiler.
#
# Why this exists : install.ps1 prefers a pre-built .exe over compilation
# at install time. The .exe is a pure .NET Framework 4.x Windows binary with
# no dependencies (the framework ships with Windows 10/11).
#
# What it does :
#   1. Locates csc.exe (the C# compiler bundled with .NET Framework)
#   2. Ensures windows/dist/ exists
#   3. Compiles snapnote-hotkey.cs with /target:winexe (no console window)
#   4. Reports the output size and SHA-256
#
# Requirements :
#   - .NET Framework 4.x (ships with Windows 10/11, no install needed)
#   - PowerShell 5.1+ (ships with Windows 10/11)
#
# Usage :
#   cd windows
#   powershell -ExecutionPolicy Bypass -File build-hotkey-exe.ps1
#
# Output goes to windows/dist/snapnote-hotkey.exe (gitignored).

$ErrorActionPreference = 'Stop'

$projectRoot = $PSScriptRoot
$srcScript   = Join-Path $projectRoot "snapnote-hotkey.cs"
$distDir     = Join-Path $projectRoot "dist"
$outExe      = Join-Path $distDir "snapnote-hotkey.exe"

# Locate csc.exe — ships with .NET Framework 4.x
$csc = "$env:windir\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
}

if (-not (Test-Path $csc)) {
    Write-Host "ERROR: C# compiler (csc.exe) not found." -ForegroundColor Red
    Write-Host ""
    Write-Host "csc.exe ships with .NET Framework 4.x, which is pre-installed" -ForegroundColor Yellow
    Write-Host "on all Windows 10/11 machines. If it's missing, install the" -ForegroundColor Yellow
    Write-Host "'.NET Framework 4.x SDK' from Windows Features or Microsoft." -ForegroundColor Yellow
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
Write-Host "Compiler: $csc"
Write-Host ""

Write-Host "Compiling ..." -ForegroundColor Cyan
& $csc /nologo /target:winexe `
    /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll `
    /reference:System.dll `
    /out:"$outExe" `
    "$srcScript" 2>&1

if ($LASTEXITCODE -ne 0) {
    Write-Host "Compilation failed with exit code $LASTEXITCODE" -ForegroundColor Red
    exit $LASTEXITCODE
}

if (-not (Test-Path $outExe)) {
    Write-Host "ERROR: Compiler reported success but $outExe was not created." -ForegroundColor Red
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
Write-Host "Next step:"
Write-Host "  Re-run install.ps1 to pick up the new .exe and update the shortcut."
Write-Host "    powershell -ExecutionPolicy Bypass -File windows\install.ps1"
Write-Host ""
Write-Host "To build the standalone installer (self-contained setup.exe):"
Write-Host "    powershell -ExecutionPolicy Bypass -File windows\build-installer.ps1"
