# snapnote-cards-ui.ps1 — UI wrapper for card generation using WinForms.
# Spawns a list of topics for the user to choose.
# Runs the generator in the background and posts toast notifications.

$ErrorActionPreference = 'Stop'

$binDir = Join-Path $env:USERPROFILE ".local\bin"
$vault  = Join-Path $env:USERPROFILE "Work\personal_notes\snapnotes"

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

# Get list of subfolders
$subfolders = @()
if (Test-Path $vault) {
    $subfolders = @(Get-ChildItem -Path $vault -Directory -ErrorAction SilentlyContinue |
                    Select-Object -ExpandProperty Name | Sort-Object)
}

$form = New-Object System.Windows.Forms.Form
$form.Text = "Snapnote — Generate Cards"
$form.Size = New-Object System.Drawing.Size(360, 380)
$form.StartPosition = "CenterScreen"
$form.FormBorderStyle = "FixedDialog"
$form.MaximizeBox = $false
$form.MinimizeBox = $false

# Label
$label = New-Object System.Windows.Forms.Label
$label.Text = "Choose a topic folder to generate flashcards from:"
$label.Location = New-Object System.Drawing.Point(15, 15)
$label.Size = New-Object System.Drawing.Size(330, 20)
$label.Font = New-Object System.Drawing.Font("Segoe UI", 9.5)
$form.Controls.Add($label)

# ListBox
$listBox = New-Object System.Windows.Forms.ListBox
$listBox.Location = New-Object System.Drawing.Point(15, 45)
$listBox.Size = New-Object System.Drawing.Size(315, 220)
$listBox.Font = New-Object System.Drawing.Font("Segoe UI", 9.5)
$listBox.Items.Add("All Topics (Recursive)") | Out-Null
$listBox.Items.Add("View Existing Deck (cards.tsv)") | Out-Null
foreach ($sub in $subfolders) {
    $listBox.Items.Add($sub) | Out-Null
}
$listBox.SelectedIndex = 0
$form.Controls.Add($listBox)

# OK Button
$btnOk = New-Object System.Windows.Forms.Button
$btnOk.Text = "OK"
$btnOk.DialogResult = [System.Windows.Forms.DialogResult]::OK
$btnOk.Location = New-Object System.Drawing.Point(135, 290)
$btnOk.Size = New-Object System.Drawing.Size(90, 30)
$btnOk.Font = New-Object System.Drawing.Font("Segoe UI", 9.5)
$form.AcceptButton = $btnOk
$form.Controls.Add($btnOk)

# Cancel Button
$btnCancel = New-Object System.Windows.Forms.Button
$btnCancel.Text = "Cancel"
$btnCancel.DialogResult = [System.Windows.Forms.DialogResult]::Cancel
$btnCancel.Location = New-Object System.Drawing.Point(240, 290)
$btnCancel.Size = New-Object System.Drawing.Size(90, 30)
$btnCancel.Font = New-Object System.Drawing.Font("Segoe UI", 9.5)
$form.CancelButton = $btnCancel
$form.Controls.Add($btnCancel)

if ($form.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
    $selection = $listBox.SelectedItem.ToString()
    
    $argsList = ""
    if ($selection -eq "View Existing Deck (cards.tsv)") {
        $argsList = "--view-existing"
    } elseif ($selection -ne "All Topics (Recursive)") {
        $argsList = "`"$selection`""
    }
    
    # Launch snapnote-cards.ps1 in the background
    $scriptPath = Join-Path $binDir "snapnote-cards.ps1"
    Start-Process powershell.exe -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$scriptPath`" $argsList" -WindowStyle Hidden
}
