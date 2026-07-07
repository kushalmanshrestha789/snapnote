# snapclassify.ps1 — read note text from stdin, print one folder name on stdout.
# Reads %USERPROFILE%\.config\snapnote\config.json (same shape as the Linux version).
# On any failure (API down, bad response, returned folder not in the list),
# prints "root" and exits 0. Never errors visibly — this is fire-and-forget.

$ErrorActionPreference = 'SilentlyContinue'

# Read content from stdin or pipeline
$content = $input | Out-String
if ([string]::IsNullOrWhiteSpace($content)) {
    try {
        if ([System.Console]::IsInputRedirected) {
            $content = [Console]::In.ReadToEnd()
        }
    } catch {}
}

if ([string]::IsNullOrWhiteSpace($content)) {
    "root"
    exit 0
}

# Config and vault paths
$configFile = Join-Path $env:USERPROFILE ".config\snapnote\config.json"
$vault = Join-Path $env:USERPROFILE "Work\personal_notes\snapnotes"

if (-not (Test-Path $configFile)) {
    "root"
    exit 0
}

# Load config
try {
    $config = Get-Content $configFile -Raw | ConvertFrom-Json
} catch {
    "root"
    exit 0
}

# List existing subfolders
$folders = @()
if (Test-Path $vault) {
    $folders = @(Get-ChildItem -Path $vault -Directory -ErrorAction SilentlyContinue |
                 Select-Object -ExpandProperty Name | Sort-Object)
}

if ($folders.Count -eq 0) {
    "root"
    exit 0
}

# Load classifier prompt
$promptFile = Join-Path $PSScriptRoot "classifier_prompt.txt"
if (-not (Test-Path $promptFile)) {
    "root"
    exit 0
}
$basePrompt = Get-Content $promptFile -Raw

# Build full prompt with folder list and note text
$folderList = ($folders | ForEach-Object { "  - $_" }) -join "`n"
$fullPrompt = "$basePrompt`n`nVALID FOLDER NAMES:`n$folderList`n`nNOTE TEXT:`n$content"

# Try each API key
$predicted = ""
foreach ($key in $config.api_keys) {
    if ([string]::IsNullOrWhiteSpace($key)) { continue }
    if ($key -eq "YOUR_OLLAMA_CLOUD_API_KEY_HERE") { continue }

    try {
        $body = @{
            model    = $config.model
            messages = @(@{ role = "user"; content = $fullPrompt })
            stream   = $false
            format   = "json"
        } | ConvertTo-Json -Depth 5 -Compress

        $headers = @{
            Authorization  = "Bearer $key"
            "Content-Type" = "application/json"
        }

        $resp = Invoke-RestMethod -Uri $config.api_url `
                                  -Method Post `
                                  -Headers $headers `
                                  -Body $body `
                                  -TimeoutSec 30

        $aiText = "$($resp.message.content)"
        $aiJson = $aiText | ConvertFrom-Json
        $candidate = "$($aiJson.folder)".Trim()

        if ($candidate) {
            $predicted = $candidate
            break
        }
    } catch {
        # try next key
    }
}

# Validate: predicted must be exactly "root" or one of the known folder names.
if ($predicted -eq "root") {
    "root"
    exit 0
}

if ($folders -contains $predicted) {
    $predicted
    exit 0
}

# Anything else: silent fall-back to root.
"root"
