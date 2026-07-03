# build-installer.ps1 — compile windows/snapnote-setup.cs into a self-contained
# windows/dist/snapnote-setup.exe with all scripts embedded as resources.
#
# The resulting .exe is a standalone installer that copies all files,
# sets up PATH, registers the Task Scheduler watcher, compiles the hotkey
# daemon, and creates the startup shortcut — all with no external
# dependencies (only .NET Framework 4.x, which ships with Windows 10/11).
#
# Usage (from the windows/ directory):
#   powershell -ExecutionPolicy Bypass -File build-installer.ps1

$ErrorActionPreference = 'Stop'

$projectRoot = $PSScriptRoot
$srcScript   = Join-Path $projectRoot "snapnote-setup.cs"
$distDir     = Join-Path $projectRoot "dist"
$outExe      = Join-Path $distDir "snapnote-setup.exe"

# Files to embed as resources
$resources = @(
    "snapnote.ps1",
    "snapclassify.ps1",
    "snapformat.ps1",
    "snapnote-watcher.ps1",
    "snapnote-hotkey.cs",
    "classifier_prompt.txt",
    "config.example.json"
)

# Locate csc.exe
$csc = "$env:windir\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
}

if (-not (Test-Path $csc)) {
    Write-Host "ERROR: C# compiler (csc.exe) not found." -ForegroundColor Red
    exit 1
}

if (-not (Test-Path $srcScript)) {
    Write-Host "ERROR: $srcScript not found." -ForegroundColor Red
    exit 1
}

# Verify all resource files exist
foreach ($r in $resources) {
    $rp = Join-Path $projectRoot $r
    if (-not (Test-Path $rp)) {
        Write-Host "ERROR: Resource file missing: $rp" -ForegroundColor Red
        exit 1
    }
}

# Ensure dist/ exists
if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
    Write-Host "Created $distDir" -ForegroundColor Green
}

Write-Host "=== snapnote installer build ===" -ForegroundColor Cyan
Write-Host "Source : $srcScript"
Write-Host "Output : $outExe"
Write-Host "Compiler: $csc"
Write-Host ""

# Build the /resource argument list
$resArgs = $resources | ForEach-Object { "/resource:`"$(Join-Path $projectRoot $_)`"" }

Write-Host "Compiling ..." -ForegroundColor Cyan
& $csc /nologo /target:winexe `
    /reference:System.Windows.Forms.dll `
    /reference:System.Drawing.dll `
    /reference:System.dll `
    $resArgs `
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

# List embedded resources
$resourcesEmbedded = [System.Reflection.Assembly]::LoadFrom($outExe).GetManifestResourceNames()

Write-Host ""
Write-Host "=== build complete ===" -ForegroundColor Cyan
Write-Host "Output : $outExe"           -ForegroundColor Green
Write-Host "Size   : $sizeMB MB ($sizeBytes bytes)" -ForegroundColor Green
Write-Host "SHA256 : $hash"             -ForegroundColor Green
Write-Host ""
Write-Host "Embedded resources:"
foreach ($r in $resourcesEmbedded) {
    Write-Host "  - $r" -ForegroundColor DarkGray
}
Write-Host ""
Write-Host "Distribute snapnote-setup.exe to end users. They just run it"
Write-Host "(no admin, no tools, no downloads needed)."
