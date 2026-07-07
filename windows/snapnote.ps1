# snapnote.ps1 — clipboard capture, AI folder classification, user confirmation,
# and raw .md write. Direct Windows port of the Linux snapnote.
# The watcher (snapnote-watcher.ps1) picks up the raw file and reformats it.

$ErrorActionPreference = 'Stop'

# ===========================================================================
# Helpers
# ===========================================================================

function Show-Toast {
    param([string] $Title, [string] $Message)

    # Try BurntToast module first
    if (Get-Module -ListAvailable -Name BurntToast) {
        try {
            New-BurntToastNotification -Text $Title, $Message
            return
        } catch { }
    }

    # Fall back to a plain MessageBox (always works, slightly more intrusive)
    try {
        Add-Type -AssemblyName System.Windows.Forms
        [System.Windows.Forms.MessageBox]::Show(
            $Message, $Title,
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Information
        ) | Out-Null
    } catch { }
}

function New-FolderDialog {
    param([Parameter(Mandatory)] [string] $VaultPath)

    Add-Type -AssemblyName Microsoft.VisualBasic
    $name = [Microsoft.VisualBasic.Interaction]::InputBox(
        "Name for the new folder under snapnotes/:",
        "Snapnote - New folder",
        ""
    )
    if ([string]::IsNullOrWhiteSpace($name)) { return $null }

    # Sanitize: alnum, space, dot, underscore, dash
    $sanitized = ($name -replace '[^\w\.\- ]', '').Trim()
    if ([string]::IsNullOrWhiteSpace($sanitized)) {
        Show-Toast "Snapnote" "Invalid folder name."
        return $null
    }

    $newPath = Join-Path $VaultPath $sanitized
    if (-not (Test-Path $newPath)) {
        New-Item -ItemType Directory -Path $newPath -Force | Out-Null
    }
    return $sanitized
}

function Pick-AnotherDialog {
    param(
        [Parameter(Mandatory)] [string] $VaultPath,
        [Parameter(Mandatory)] [string] $Suggested,
        [Parameter(Mandatory)] [array]  $Subfolders
    )

    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing

    $script:result = $null

    $form = New-Object System.Windows.Forms.Form
    $form.Text = "Snapnote - Pick a folder"
    $form.Size = New-Object System.Drawing.Size(420, 320)
    $form.StartPosition = "CenterScreen"
    $form.FormBorderStyle = "FixedDialog"
    $form.MaximizeBox = $false
    $form.MinimizeBox = $false

    $label = New-Object System.Windows.Forms.Label
    $label.Text = "Choose where to save this note:"
    $label.Location = New-Object System.Drawing.Point(15, 10)
    $label.Size = New-Object System.Drawing.Size(380, 22)
    $form.Controls.Add($label)

    $listBox = New-Object System.Windows.Forms.ListBox
    $listBox.Location = New-Object System.Drawing.Point(15, 40)
    $listBox.Size = New-Object System.Drawing.Size(380, 180)

    # Add "Root (snapnotes/)" entry
    $listBox.Items.Add("Root (snapnotes/)") | Out-Null
    # Add subfolders
    foreach ($f in $Subfolders) { $listBox.Items.Add($f) | Out-Null }
    # Add "New folder..." entry
    $listBox.Items.Add("+  New folder...") | Out-Null

    # Pre-select the suggested folder if it's in the list
    $initial = "Root (snapnotes/)"
    if ($Suggested -ne "root" -and $Subfolders -contains $Suggested) {
        $initial = $Suggested
    }
    $idx = $listBox.Items.IndexOf($initial)
    if ($idx -ge 0) { $listBox.SelectedIndex = $idx }

    $form.Controls.Add($listBox)

    $btnOK = New-Object System.Windows.Forms.Button
    $btnOK.Text = "OK"
    $btnOK.Location = New-Object System.Drawing.Point(220, 235)
    $btnOK.Size = New-Object System.Drawing.Size(80, 30)
    $btnOK.Add_Click({
        $script:result = $listBox.SelectedItem
        $form.Close()
    })
    $form.Controls.Add($btnOK)

    $btnCancel = New-Object System.Windows.Forms.Button
    $btnCancel.Text = "Cancel"
    $btnCancel.Location = New-Object System.Drawing.Point(310, 235)
    $btnCancel.Size = New-Object System.Drawing.Size(80, 30)
    $btnCancel.Add_Click({
        $script:result = $null
        $form.Close()
    })
    $form.Controls.Add($btnCancel)

    $form.AcceptButton = $btnOK
    $form.CancelButton = $btnCancel

    $form.ShowDialog() | Out-Null

    if ($null -eq $script:result) { return $null }
    if ($script:result -eq "__NEW__") { return New-FolderDialog -VaultPath $VaultPath }
    if ($script:result -eq "__PICK_ANOTHER__") { return Pick-AnotherDialog -VaultPath $VaultPath -Suggested $Suggested -Subfolders $subfolders }
    return $script:result
}

function Show-FolderPickerForm {
    param(
        [Parameter(Mandatory)] [string] $VaultPath,
        [Parameter(Mandatory)] [string] $Suggested
    )

    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing

    # Get list of subfolders
    $subfolders = @()
    if (Test-Path $VaultPath) {
        $subfolders = @(Get-ChildItem -Path $VaultPath -Directory -ErrorAction SilentlyContinue |
                        Select-Object -ExpandProperty Name | Sort-Object)
    }

    $script:result = $null

    $form = New-Object System.Windows.Forms.Form
    $form.Text = "Snapnote - Folder"
    $form.Size = New-Object System.Drawing.Size(440, 240)
    $form.StartPosition = "CenterScreen"
    $form.FormBorderStyle = "FixedDialog"
    $form.MaximizeBox = $false
    $form.MinimizeBox = $false

    # Question label
    $label = New-Object System.Windows.Forms.Label
    if ($Suggested -eq "root") {
        $label.Text = "No subject match. Save in snapnotes/ root, or pick a folder?"
    } else {
        $label.Text = "Detected subject: $Suggested`n`nSave here, or pick another folder?"
    }
    $label.Location = New-Object System.Drawing.Point(15, 15)
    $label.Size = New-Object System.Drawing.Size(400, 50)
    $label.Font = New-Object System.Drawing.Font("Segoe UI", 9.5)
    $form.Controls.Add($label)

    # Buttons
    $y = 90
    $btnWidth = 180
    $btnHeight = 32
    $btnX = 15

    # "Use <folder>" or "Save in root"
    $suggestLabel = if ($Suggested -eq "root") { "Save in root" } else { "Use $Suggested" }
    $btnSuggest = New-Object System.Windows.Forms.Button
    $btnSuggest.Text = $suggestLabel
    $btnSuggest.Location = New-Object System.Drawing.Point($btnX, $y)
    $btnSuggest.Size = New-Object System.Drawing.Size($btnWidth, $btnHeight)
    $btnSuggest.Add_Click({
        $script:result = $Suggested
        $form.Close()
    })
    $form.Controls.Add($btnSuggest)

    # "Pick another"
    $btnX += $btnWidth + 10
    $btnPick = New-Object System.Windows.Forms.Button
    $btnPick.Text = "Pick another"
    $btnPick.Location = New-Object System.Drawing.Point($btnX, $y)
    $btnPick.Size = New-Object System.Drawing.Size($btnWidth, $btnHeight)
    $btnPick.Add_Click({
        $script:result = "__PICK_ANOTHER__"
        $form.Close()
    })
    $form.Controls.Add($btnPick)

    # "New folder"
    $y += $btnHeight + 8
    $btnNew = New-Object System.Windows.Forms.Button
    $btnNew.Text = "New folder..."
    $btnNew.Location = New-Object System.Drawing.Point(15, $y)
    $btnNew.Size = New-Object System.Drawing.Size($btnWidth, $btnHeight)
    $btnNew.Add_Click({
        $script:result = "__NEW__"
        $form.Close()
    })
    $form.Controls.Add($btnNew)

    # "Cancel"
    $btnX2 = 15 + $btnWidth + 10
    $btnCancel = New-Object System.Windows.Forms.Button
    $btnCancel.Text = "Cancel"
    $btnCancel.Location = New-Object System.Drawing.Point($btnX2, $y)
    $btnCancel.Size = New-Object System.Drawing.Size($btnWidth, $btnHeight)
    $btnCancel.Add_Click({
        $script:result = $null
        $form.Close()
    })
    $form.Controls.Add($btnCancel)

    $form.ShowDialog() | Out-Null

    if ($null -eq $script:result) { return $null }
    if ($script:result -eq "__NEW__") { return New-FolderDialog -VaultPath $VaultPath }
    if ($script:result -eq "__PICK_ANOTHER__") { return Pick-AnotherDialog -VaultPath $VaultPath -Suggested $Suggested -Subfolders $subfolders }
    return $script:result
}

# ===========================================================================
# Main Execution
# ===========================================================================

$vault = Join-Path $env:USERPROFILE "Work\personal_notes\snapnotes"
$snapclassify = Join-Path $PSScriptRoot "snapclassify.ps1"

# Create vault if it doesn't exist
if (-not (Test-Path $vault)) {
    New-Item -ItemType Directory -Path $vault -Force | Out-Null
}

# --- 1. Capture clipboard ---
$content = Get-Clipboard -Raw
if ([string]::IsNullOrWhiteSpace($content)) {
    Show-Toast "Snapnote" "Clipboard is empty!"
    exit 0
}

# --- 2. Title from first line ---
$firstLine = ($content -split "`r?`n")[0]
$rawTitle = ($firstLine -replace '[^\w\.\- ]', '').Trim()
if ($rawTitle.Length -gt 30) { $rawTitle = $rawTitle.Substring(0, 30).Trim() }

$timestamp = Get-Date -Format "yyyy-MM-dd HHmm"
if ([string]::IsNullOrWhiteSpace($rawTitle)) {
    $filename = "$timestamp.md"
} else {
    $filename = "$rawTitle.md"
}

# --- 3. Classify ---
$suggested = $content | & $snapclassify
if ([string]::IsNullOrWhiteSpace($suggested)) { $suggested = "root" }

# --- 4. Folder picker ---
$chosen = Show-FolderPickerForm -VaultPath $vault -Suggested $suggested
if (-not $chosen) { exit 0 }  # user cancelled

# --- 5. Write raw note ---
if ($chosen -eq "root") {
    $writeDir = $vault
} else {
    $writeDir = Join-Path $vault $chosen
    if (-not (Test-Path $writeDir)) {
        New-Item -ItemType Directory -Path $writeDir -Force | Out-Null
    }
}
$writePath = Join-Path $writeDir $filename

$created = Get-Date -Format "yyyy-MM-dd HH:mm"
$body = @"
---
created: $created
source: clipboard
status: raw
folder: $chosen
---
# Raw Capture: $rawTitle

$content
"@

Set-Content -Path $writePath -Value $body -Encoding UTF8 -NoNewline

# --- 6. Notify ---
if ($chosen -eq "root") {
    Show-Toast "Snapnote" "Raw capture saved: $filename"
} else {
    Show-Toast "Snapnote" "Saved -> $chosen/$filename"
}

# --- 7. Optional: open in Obsidian ---
$openInObsidian = [System.Windows.Forms.MessageBox]::Show(
    "Would you like to open '$filename' in Obsidian?",
    "Snapnote - Open Note?",
    [System.Windows.Forms.MessageBoxButtons]::YesNo,
    [System.Windows.Forms.MessageBoxIcon]::Question
)
if ($openInObsidian -eq [System.Windows.Forms.DialogResult]::Yes) {
    $escapedFilename = [Uri]::EscapeDataString($filename)
    if ($chosen -eq "root") {
        $uri = "obsidian://open?vault=personal_notes&file=snapnotes/$escapedFilename"
    } else {
        $escapedChosen = [Uri]::EscapeDataString($chosen)
        $uri = "obsidian://open?vault=personal_notes&file=snapnotes/$escapedChosen/$escapedFilename"
    }
    Start-Process $uri
}
