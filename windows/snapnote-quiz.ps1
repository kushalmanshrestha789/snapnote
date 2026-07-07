# snapnote-quiz.ps1 — Interactive "Teach It Back" active recall self-quiz mode using WinForms.

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$configFile = Join-Path $env:USERPROFILE ".config\snapnote\config.json"
$vault      = Join-Path $env:USERPROFILE "Work\personal_notes\snapnotes"
$quizzedDir = Join-Path $vault "_quizzed"

if (-not (Test-Path $vault)) {
    [System.Windows.Forms.MessageBox]::Show("Vault not found at $vault", "Snapnote Quiz", [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
    exit 1
}

# Find all atomic notes
$files = @()
$mdFiles = Get-ChildItem -Path $vault -Filter "*.md" -Recurse -ErrorAction SilentlyContinue
foreach ($f in $mdFiles) {
    if ($f.FullName -like "*\_quizzed\*" -or $f.FullName -like "*\_daily\*") { continue }
    $content = Get-Content $f.FullName -Raw
    if ($content -match 'status:\s*atomic') {
        $files += $f
    }
}

if ($files.Count -eq 0) {
    [System.Windows.Forms.MessageBox]::Show("No formatted atomic notes found to quiz on. Capture some notes first!", "Snapnote Quiz", [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Warning) | Out-Null
    exit 1
}

# Speak helper using local Piper TTS (or native fallback)
function Speak-Text {
    param (
        [string]$text
    )
    Start-Job -ScriptBlock {
        param($t)
        try {
            $body = @{ text = $t; slot = "quiz" } | ConvertTo-Json -Compress
            Invoke-RestMethod -Uri "http://localhost:8082/" -Method Post -Headers @{ "Content-Type" = "application/json" } -Body $body -TimeoutSec 2 | Out-Null
        } catch {
            try {
                Add-Type -AssemblyName System.Speech
                $synth = New-Object System.Speech.Synthesis.SpeechSynthesizer
                $synth.Speak($t)
            } catch {}
        }
    } -ArgumentList $text | Out-Null
}

# Pick random note
$randomIdx = Get-Random -Maximum $files.Count
$randomFile = $files[$randomIdx]
$noteName = $randomFile.BaseName
$noteContent = Get-Content $randomFile.FullName -Raw

$noteTitle = $noteName
if ($noteContent -match '(?m)^#\s+(.+)$') {
    $noteTitle = $Matches[1].Trim()
}

# Speak the prompt
Speak-Text "Concept: $noteTitle. Teach back this concept."

# Display WinForms multi-line input box
$form = New-Object System.Windows.Forms.Form
$form.Text = "Snapnote Quiz: $noteTitle"
$form.Size = New-Object System.Drawing.Size(550, 420)
$form.StartPosition = "CenterScreen"
$form.FormBorderStyle = "FixedDialog"
$form.MaximizeBox = $false
$form.MinimizeBox = $false

$label = New-Object System.Windows.Forms.Label
$label.Text = "Teach back this concept. Describe its definition, formulas, rules, or details:"
$label.Location = New-Object System.Drawing.Point(15, 15)
$label.Size = New-Object System.Drawing.Size(500, 30)
$label.Font = New-Object System.Drawing.Font("Segoe UI", 10)
$form.Controls.Add($label)

$textBox = New-Object System.Windows.Forms.TextBox
$textBox.Multiline = $true
$textBox.ScrollBars = "Vertical"
$textBox.Text = "Explain the concept of '$noteTitle' here..."
$textBox.Location = New-Object System.Drawing.Point(15, 55)
$textBox.Size = New-Object System.Drawing.Size(500, 240)
$textBox.Font = New-Object System.Drawing.Font("Segoe UI", 10)
$form.Controls.Add($textBox)

$btnOk = New-Object System.Windows.Forms.Button
$btnOk.Text = "Submit"
$btnOk.DialogResult = [System.Windows.Forms.DialogResult]::OK
$btnOk.Location = New-Object System.Drawing.Point(320, 320)
$btnOk.Size = New-Object System.Drawing.Size(95, 35)
$btnOk.Font = New-Object System.Drawing.Font("Segoe UI", 10)
$form.AcceptButton = $btnOk
$form.Controls.Add($btnOk)

$btnCancel = New-Object System.Windows.Forms.Button
$btnCancel.Text = "Cancel"
$btnCancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
$btnCancel.Location = New-Object System.Drawing.Point(420, 320)
$btnCancel.Size = New-Object System.Drawing.Size(95, 35)
$btnCancel.Font = New-Object System.Drawing.Font("Segoe UI", 10)
$form.CancelButton = $btnCancel
$form.Controls.Add($btnCancel)

if ($form.ShowDialog() -ne [System.Windows.Forms.DialogResult]::OK) {
    exit 0
}

$userAnswer = $textBox.Text
if ([string]::IsNullOrWhiteSpace($userAnswer) -or $userAnswer -eq "Explain the concept of '$noteTitle' here...") {
    exit 0
}

# Evaluation via Ollama Cloud
if (-not (Test-Path $configFile)) {
    [System.Windows.Forms.MessageBox]::Show("Config file not found!", "Snapnote Quiz", [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
    exit 1
}

$config = Get-Content $configFile -Raw | ConvertFrom-Json
$apiUrl = $config.api_url
$model = $config.model
$apiKeys = @($config.api_keys)

$prompt = @"
You are a high-precision educational tutor. Rate the user's explanation of the concept compared to the canonical note content.

CANONICAL NOTE CONTENT:
$noteContent

USER'S EXPLANATION:
$userAnswer

Rate the user's explanation from 1 to 10 (where 10 is completely correct and covers all details, and 1 is completely wrong/blank).
Identify specific gaps or inaccuracies in the user's answer compared to the canonical note.
Provide brief, helpful feedback.

Output ONLY a valid JSON object with these keys:
- 'score': an integer (1 to 10)
- 'feedback': a short string of general feedback
- 'gaps': a JSON array of strings identifying specific missing details or mistakes

Do not include any conversational filler, markdown formatting, or HTML. Output only raw JSON.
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

        $resp = Invoke-RestMethod -Uri $apiUrl -Method Post -Headers $headers -Body $body -TimeoutSec 45
        $aiText = "$($resp.message.content)"
        $aiJson = $aiText | ConvertFrom-Json
        if ($aiJson.score -ne $null) {
            $success = $true
            break
        }
    } catch {
        # try next key
    }
}

if (-not $success) {
    [System.Windows.Forms.MessageBox]::Show("Evaluation failed. AI endpoint was unreachable or timed out.", "Snapnote Quiz", [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
    exit 1
}

$score = $aiJson.score
$feedback = $aiJson.feedback
$gaps = @($aiJson.gaps)

$gapsText = ""
if ($gaps.Count -eq 0) {
    $gapsText = "• No major gaps identified! Exceptional job."
} else {
    foreach ($g in $gaps) {
        $gapsText += "• $g`r`n"
    }
}

# Speak the results
Speak-Text "You scored $score out of 10. $feedback"

# Display results in a nice dialog
$resForm = New-Object System.Windows.Forms.Form
$resForm.Text = "Quiz Results: Score $score/10"
$resForm.Size = New-Object System.Drawing.Size(500, 400)
$resForm.StartPosition = "CenterScreen"
$resForm.FormBorderStyle = "FixedDialog"
$resForm.MaximizeBox = $false
$resForm.MinimizeBox = $false

$resLabel = New-Object System.Windows.Forms.Label
$resLabel.Text = "Concept: $noteTitle`r`nScore: $score/10`r`n`r`nFeedback:`r`n$feedback"
$resLabel.Location = New-Object System.Drawing.Point(15, 15)
$resLabel.Size = New-Object System.Drawing.Size(450, 80)
$resLabel.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Bold)
$resForm.Controls.Add($resLabel)

$gapsLabel = New-Object System.Windows.Forms.Label
$gapsLabel.Text = "Identified Gaps:"
$gapsLabel.Location = New-Object System.Drawing.Point(15, 110)
$gapsLabel.Size = New-Object System.Drawing.Size(450, 20)
$gapsLabel.Font = New-Object System.Drawing.Font("Segoe UI", 10, [System.Drawing.FontStyle]::Underline)
$resForm.Controls.Add($gapsLabel)

$gapsBox = New-Object System.Windows.Forms.TextBox
$gapsBox.Multiline = $true
$gapsBox.ReadOnly = $true
$gapsBox.ScrollBars = "Vertical"
$gapsBox.Text = $gapsText
$gapsBox.Location = New-Object System.Drawing.Point(15, 135)
$gapsBox.Size = New-Object System.Drawing.Size(450, 150)
$gapsBox.Font = New-Object System.Drawing.Font("Segoe UI", 9.5)
$resForm.Controls.Add($gapsBox)

$btnResOk = New-Object System.Windows.Forms.Button
$btnResOk.Text = "OK"
$btnResOk.DialogResult = [System.Windows.Forms.DialogResult]::OK
$btnResOk.Location = New-Object System.Drawing.Point(370, 310)
$btnResOk.Size = New-Object System.Drawing.Size(95, 30)
$btnResOk.Font = New-Object System.Drawing.Font("Segoe UI", 10)
$resForm.Controls.Add($btnResOk)

$resForm.ShowDialog() | Out-Null

# Save attempt log
if (-not (Test-Path $quizzedDir)) {
    New-Item -ItemType Directory -Path $quizzedDir -Force | Out-Null
}

$timestamp = Get-Date -Format "yyyy-MM-dd-HHmmss"
$logFile = Join-Path $quizzedDir "$timestamp-$noteName.md"

$createdDate = Get-Date -Format "yyyy-MM-dd HH:mm"
$attemptLog = @"
---
quiz_date: $createdDate
note: "[[$noteTitle]]"
score: $score
---
# Quiz Attempt: [[$noteTitle]]

## User Explanation
$userAnswer

## AI Feedback
* **Score**: $score/10
* **Feedback**: $feedback

### Identified Gaps
"@

foreach ($g in $gaps) {
    $attemptLog += "`r`n- $g"
}

$attemptLog | Out-File -FilePath $logFile -Encoding utf8
Write-Host "Quiz attempt logged to $logFile"
