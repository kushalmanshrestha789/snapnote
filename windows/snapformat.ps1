# snapformat.ps1 — transforms a raw snapnote into a structured Obsidian
# "Atomic Note" using AI. Direct port of the Linux snapformat.
# Usage: snapformat.ps1 <path_to_note>

$ErrorActionPreference = 'Stop'

if ($args.Count -lt 1) {
    Write-Host "Usage: snapformat.ps1 <filename>"
    exit 1
}

$configFile = Join-Path $env:USERPROFILE ".config\snapnote\config.json"
$vault = Join-Path $env:USERPROFILE "Work\personal_notes\snapnotes"

# Resolve file path
$filePath = $args[0]
if (-not ($filePath -like "*:*")) {  # not an absolute path (no drive letter)
    $filePath = Join-Path $vault $filePath
}

if (-not (Test-Path $filePath)) {
    Write-Host "Error: File $filePath not found."
    exit 1
}

if (-not (Test-Path $configFile)) {
    Write-Host "Error: Config file not found at $configFile"
    exit 1
}

try {
    $config = Get-Content $configFile -Raw | ConvertFrom-Json
} catch {
    Write-Host "Error: Config file is not valid JSON."
    exit 1
}

$apiUrl = $config.api_url
$model = $config.model
$apiKeys = @($config.api_keys)

$content = Get-Content $filePath -Raw

# The Study-Guide prompt — identical to the Linux version
$prompt = @"
You are a high-precision educational architect. Your task is to transform raw text into a professional, visually structured Obsidian Study Guide.

### STRICT LAYOUT REQUIREMENTS
Your output must follow this specific visual architecture:

1. **Numbered Core Sections**: Use '1. Title', '2. Title' for main concepts.
2. **The 'Where' Block**: When explaining mathematical expansions, use a clear 'where' section with a list:
   - Example:
     V* = V⁰ ∪ V¹ ∪ V² ...
     where
     V⁰ = {ε}
     V¹ = {ab}
3. **Comparison Tables**: If the text compares two concepts (e.g., Kleene vs Positive), you MUST create a Markdown Table for a side-by-side comparison.
4. **Callout Sections**: Create dedicated sections for:
   - **Key Points**: Use a bulleted list.
   - **Easy Memory Trick**: A short, punchy mnemonic.
   - **Important Formula**: A standalone, highlighted formula.
5. **Visual Separators**: Use horizontal rules (---) to separate major logical blocks.

### FORMATTING RULES
- **Math**: Use double dollar signs `$$ ... $$` for standalone formulas and single `$ ... $` for inline symbols.
- **Cleanliness**: No chatbot filler. No 'You said'. No conversational intros.
- **Structure**: Ensure a logical flow: Concept -> Expansion -> Comparison -> Memory Trick -> Final Formula.

### OUTPUT REQUIREMENT
Output ONLY a JSON object with these keys:
- 'title': A concise, descriptive title.
- 'content': The full markdown body following the Study Guide layout described above.

TEXT TO TRANSFORM:
$content
"@

$finalTitle = ""
$finalContent = ""

# Try each API key
foreach ($key in $apiKeys) {
    if ([string]::IsNullOrWhiteSpace($key)) { continue }
    if ($key -eq "YOUR_OLLAMA_CLOUD_API_KEY_HERE") { continue }

    try {
        $body = @{
            model    = $model
            messages = @(@{ role = "user"; content = $prompt })
            stream   = $false
            format   = "json"
        } | ConvertTo-Json -Depth 5 -Compress

        $headers = @{
            Authorization  = "Bearer $key"
            "Content-Type" = "application/json"
        }

        $resp = Invoke-RestMethod -Uri $apiUrl `
                                  -Method Post `
                                  -Headers $headers `
                                  -Body $body `
                                  -TimeoutSec 60

        $aiText = "$($resp.message.content)"
        $aiJson = $aiText | ConvertFrom-Json

        $candidateTitle = "$($aiJson.title)".Trim()
        $candidateContent = "$($aiJson.content)"

        if ($candidateTitle -and $candidateContent) {
            $finalTitle = $candidateTitle
            $finalContent = $candidateContent
            break
        }
    } catch {
        # try next key
    }
}

if (-not $finalContent) {
    Write-Host "AI failed to transform the note."
    exit 1
}

# Build new content with atomic frontmatter
$created = Get-Date -Format "yyyy-MM-dd HH:mm"
$newContent = @"
---
created: $created
source: clipboard
status: atomic
---
# $finalTitle

$finalContent
"@

Set-Content -Path $filePath -Value $newContent -Encoding UTF8 -NoNewline

# Call snaplink helper to generate wiki links and check contradictions
$scriptDir = $PSScriptRoot
if (-not $scriptDir) {
    $scriptDir = Split-Path $MyInvocation.MyCommand.Path -Parent
}
$snaplinkPath = Join-Path $scriptDir "snaplink"
if (Test-Path $snaplinkPath) {
    Write-Host "Running link and contradiction checks..."
    try {
        python $snaplinkPath $filePath
    } catch {
        Write-Warning "Failed running snaplink: $_"
    }
}

Write-Host "Note formatted successfully: $filePath"
