# snapnote-cards.ps1 — Extracts active recall Q&A pairs from atomic notes for Anki.
# Usage: snapnote-cards.ps1 [file_or_folder] [-NoPreview]

$ErrorActionPreference = 'Stop'

function Show-Toast {
    param([string] $Title, [string] $Message)

    # Try BurntToast module first
    if (Get-Module -ListAvailable -Name BurntToast) {
        try {
            New-BurntToastNotification -Text $Title, $Message
            return
        } catch { }
    }

    # Fall back to a plain MessageBox
    try {
        Add-Type -AssemblyName System.Windows.Forms
        [System.Windows.Forms.MessageBox]::Show(
            $Message, $Title,
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Information
        ) | Out-Null
    } catch { }
}

$configFile = Join-Path $env:USERPROFILE ".config\snapnote\config.json"
$vault      = Join-Path $env:USERPROFILE "Work\personal_notes\snapnotes"
$cardsFile  = Join-Path $vault ".cards.tsv"

# --- Parse optional -NoPreview switch ---
$noPreview = $false
$remainingArgs = @()
foreach ($arg in $args) {
    if ($arg -eq "-NoPreview" -or $arg -eq "--no-preview") {
        $noPreview = $true
    } else {
        $remainingArgs += $arg
    }
}

# --- Handle View Existing Deck Request ---
if ($remainingArgs.Count -gt 0 -and $remainingArgs[0] -eq "--view-existing") {
    $previewHtml = Join-Path $env:TEMP "snapnote_cards_preview.html"
    
    $scriptDir = $PSScriptRoot
    if (-not $scriptDir) {
        $scriptDir = Split-Path $MyInvocation.MyCommand.Path -Parent
    }
    $templatePath = Join-Path $scriptDir "cards_preview_template.html"

    if (-not (Test-Path $cardsFile)) {
        Write-Host "Error: No cards.tsv file found at $cardsFile" -ForegroundColor Red
        exit 1
    }

    if (-not (Test-Path $templatePath)) {
        Write-Host "Error: Preview template not found at $templatePath" -ForegroundColor Red
        exit 1
    }

    try {
        $cards = @()
        $lines = Get-Content $cardsFile
        foreach ($line in $lines) {
            if ([string]::IsNullOrWhiteSpace($line)) { continue }
            $parts = $line -split "`t"
            if ($parts.Count -ge 2) {
                $front = $parts[0]
                $back = $parts[1]
                $tags = @()
                if ($parts.Count -gt 2) {
                    $tags = @($parts[2] -split " " | Where-Object { $_.Trim() -ne "" })
                }
                $cards += [PSCustomObject]@{
                    front = $front
                    back  = $back
                    tags  = $tags
                }
            }
        }

        $cardsJson = ConvertTo-Json -InputObject $cards -Depth 5 -Compress
        $cardsJs = "const cards = $cardsJson;"
        $templateContent = Get-Content $templatePath -Raw
        $newHtml = $templateContent.Replace("const cards = [];", $cardsJs)
        Set-Content -Path $previewHtml -Value $newHtml -Encoding UTF8
        
        Start-Process $previewHtml
    } catch {
        Write-Host "Error generating preview GUI: $_" -ForegroundColor Red
        exit 1
    }
    exit 0
}

# --- Determine target ---
$target = $vault
if ($remainingArgs.Count -gt 0) {
    $target = $remainingArgs[0]
    if (-not ($target -like "*:*")) {  # not absolute
        $target = Join-Path $vault $target
    }
}

if (-not (Test-Path $target)) {
    Write-Host "Error: Target $target not found."
    exit 1
}

# --- Load Config ---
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

# --- Find candidate files ---
$files = @()
if (Test-Path $target -PathType Container) {
    # Recursive search
    $mdFiles = Get-ChildItem -Path $target -Filter "*.md" -Recurse
    foreach ($f in $mdFiles) {
        $content = Get-Content $f.FullName -Raw
        if ($content -match 'status:\s*atomic' -and $content -notmatch 'cards:\s*generated') {
            $files += $f
        }
    }
} else {
    # Single file
    $content = Get-Content $target -Raw
    if ($content -match 'status:\s*atomic') {
        $files += Get-Item $target
    } else {
        Write-Host "Error: File $target is not a formatted atomic note (missing 'status: atomic' in frontmatter)."
        exit 1
    }
}

$numFiles = $files.Count
if ($numFiles -eq 0) {
    Write-Host "No new atomic notes found for card generation."
    exit 0
}

Write-Host "Found $numFiles atomic note(s) to process."
$notifTarget = if ($remainingArgs.Count -gt 0) { $remainingArgs[0] } else { "All Topics" }
Show-Toast "Snapnote Cards" "Generating Anki cards for: $notifTarget ($numFiles notes)..."

# Counter for new cards
$totalCardsGen = 0
$newCards = @()

foreach ($f in $files) {
    $parentDir = Split-Path (Split-Path $f.FullName -Parent) -Leaf
    if ($parentDir -eq "snapnotes") {
        $parentDir = "general"
    }
    # Sanitize folder name
    $folderTag = ($parentDir -replace ' ', '-') -replace '[^a-zA-Z0-9_-]', ''

    Write-Host "Processing note: $($f.Name) [$parentDir]..."

    $content = Get-Content $f.FullName -Raw

    $prompt = @"
You are a high-precision educational assistant. Your task is to extract high-quality, atomic active recall question-and-answer pairs from the provided study guide / note content.

These question-and-answer pairs will be imported into Anki. Follow these strict guidelines to ensure high card quality:
1. **Be Atomic**: Each question must ask for exactly one key concept, definition, formula, or relationship. Avoid multi-part questions or questions that ask for lists of items (e.g., "List the 5 properties of X" is bad; "What is the primary difference between X and Y?" or "What is property 1 of X?" is good).
2. **Be Clear and Precise**: The question must be clear on its own without relying on context from the note.
3. **Format**: Output the response as a JSON array of objects. Each object must have these keys:
   - 'front': The question (front of the card).
   - 'back': The answer (back of the card).
   - 'tags': A list of tags for this card. Always include the subject folder name and general keywords.

If the note content does not contain any suitable concepts for flashcards, return an empty array [].

Output ONLY a valid JSON array of objects. Do not include any markdown formatting, wrappers, or conversational filler.

NOTE CONTENT:
$content
"@

    $success = $false
    $aiJson = $null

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
            $aiJson = @($aiText | ConvertFrom-Json)
            $success = $true
            break
        } catch {
            # try next key
        }
    }

    if ($success) {
        $cardsCount = $aiJson.Count
        if ($cardsCount -gt 0) {
            $tsvLines = @()
            foreach ($card in $aiJson) {
                # Format fields: replace tabs with space, newlines with <br>
                $front = "$($card.front)".Replace("`t", " ").Replace("`r`n", "<br>").Replace("`n", "<br>")
                $back  = "$($card.back)".Replace("`t", " ").Replace("`r`n", "<br>").Replace("`n", "<br>")
                
                # Sanitize and compile tags
                $tagsList = @()
                if ($card.tags) {
                    foreach ($t in $card.tags) {
                        $cleanTag = ("$t".Replace(" ", "-")) -replace '[^a-zA-Z0-9_-]', ''
                        if ($cleanTag) { $tagsList += $cleanTag }
                    }
                }
                # Add folder tag and ensure uniqueness
                if ($tagsList -notcontains $folderTag) {
                    $tagsList += $folderTag
                }
                $tags = ($tagsList | Select-Object -Unique) -join " "

                $tsvLines += "$front`t$back`t$tags"

                # Keep track for the HTML preview
                $newCards += [PSCustomObject]@{
                    front = $front
                    back  = $back
                    tags  = @($tagsList | Select-Object -Unique)
                }
            }

            # Append to cards.tsv (UTF8 encoding, no header, line by line)
            $tsvLines | Out-File -FilePath $cardsFile -Append -Encoding utf8
            $totalCardsGen += $cardsCount
            Write-Host "  Successfully generated $cardsCount cards."
        } else {
            Write-Host "  No suitable cards found in this note."
        }

        # Mark the file as cards-generated in its frontmatter
        $fileContent = Get-Content $f.FullName -Raw
        $newContent = $fileContent -replace 'status:\s*atomic', "status: atomic`r`ncards: generated"
        Set-Content -Path $f.FullName -Value $newContent -Encoding UTF8 -NoNewline
    } else {
        Write-Host "  Error: AI card generation failed for this note."
    }
}

Write-Host ""
Write-Host "Card generation complete. Generated $totalCardsGen new card(s)."
Write-Host "Cards appended to: $cardsFile"

# Open preview if new cards were generated and -NoPreview is not set
if ($newCards.Count -gt 0) {
    $previewHtml = Join-Path $env:TEMP "snapnote_cards_preview.html"
    
    $scriptDir = $PSScriptRoot
    if (-not $scriptDir) {
        $scriptDir = Split-Path $MyInvocation.MyCommand.Path -Parent
    }
    $templatePath = Join-Path $scriptDir "cards_preview_template.html"

    if (Test-Path $templatePath) {
        try {
            $cardsJson = ConvertTo-Json -InputObject $newCards -Depth 5 -Compress
            $cardsJs = "const cards = $cardsJson;"
            $templateContent = Get-Content $templatePath -Raw
            $newHtml = $templateContent.Replace("const cards = [];", $cardsJs)
            Set-Content -Path $previewHtml -Value $newHtml -Encoding UTF8
            if (-not $noPreview) {
                Start-Process $previewHtml
            }
        } catch {
            Write-Host "Error generating preview GUI: $_" -ForegroundColor Red
        }
    } else {
        Write-Warning "Preview template not found at $templatePath"
    }
}

Show-Toast "Snapnote Cards" "Card generation complete. Generated $totalCardsGen new card(s)."
