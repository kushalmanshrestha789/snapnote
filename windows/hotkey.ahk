#Requires AutoHotkey v2.0
#SingleInstance Force
#Persistent

; snapnote — Windows global hotkey: Alt+Y
;
; Launches the PowerShell capture script (snapnote.ps1) hidden. The script
; is expected to live next to this file in the same directory (typically
; %USERPROFILE%\.local\bin\, where windows/install.ps1 copies it).
;
; Why A_ScriptDir and not A_AppData + ..\..\.. :
;   A_AppData = %APPDATA% (C:\Users\<user>\AppData\Roaming). Walking up two
;   levels is fragile — if the user changes %APPDATA% or the path has a
;   junction, the resolution breaks. A_ScriptDir is the directory this .ahk
;   file lives in, regardless of how the script was launched. install.ps1
;   installs hotkey.ahk and snapnote.ps1 to the same directory, so
;   A_ScriptDir always finds its sibling.
;
; Why no #UseHook :
;   v2 uses the keyboard hook by default for hotkeys (it was a v1 thing
;   that v2 made the default). The directive is redundant.
;
; Why the ToolTip :
;   Hidden PowerShell windows are silent. A 1.5s ToolTip near the cursor
;   is the standard AHK affordance for "I heard you, doing the thing now."
;   If the .ps1 file is missing, the ToolTip is replaced with a MsgBox
;   so the user knows what went wrong instead of seeing nothing happen.

scriptPath := A_ScriptDir "\snapnote.ps1"
cardsScriptPath := A_ScriptDir "\snapnote-cards-ui.ps1"

!y:: {
    ; --- 1. Validate the target script exists ---
    if !FileExist(scriptPath) {
        MsgBox("snapnote: snapnote.ps1 not found at`n"
             . scriptPath
             . "`n`n"
             . "Re-run windows/install.ps1 to install it.",
             "snapnote — missing script", 16)
        return
    }

    ; --- 2. Visual feedback that the hotkey fired ---
    ToolTip "snapnote: capturing…"
    SetTimer () => ToolTip(), -1500   ; negative period = run once, auto-delete

    ; --- 3. Launch the PowerShell script hidden ---
    try {
        cmd := Format('powershell.exe -NoProfile -ExecutionPolicy Bypass -File "{1}"', scriptPath)
        ; Options: "" working dir (default), "Hide" window. We use "Hide" instead
        ; of -WindowStyle Hidden to avoid double-suppression; PowerShell will
        ; still start, just with no visible window.
        Run cmd, , "Hide"
    } catch as e {
        MsgBox("snapnote: failed to launch PowerShell`n`n"
             . "Error: " e.Message "`n`n"
             . "Tried: " cmd,
             "snapnote — launch error", 16)
    }
}

!k:: {
    ; --- 1. Validate the target script exists ---
    if !FileExist(cardsScriptPath) {
        MsgBox("snapnote: snapnote-cards-ui.ps1 not found at`n"
             . cardsScriptPath
             . "`n`n"
             . "Re-run windows/install.ps1 to install it.",
             "snapnote — missing script", 16)
        return
    }

    ; --- 2. Visual feedback that the hotkey fired ---
    ToolTip "snapnote: opening card generator…"
    SetTimer () => ToolTip(), -1500   ; negative period = run once, auto-delete

    ; --- 3. Launch the PowerShell script hidden ---
    try {
        cmd := Format('powershell.exe -NoProfile -ExecutionPolicy Bypass -File "{1}"', cardsScriptPath)
        Run cmd, , "Hide"
    } catch as e {
        MsgBox("snapnote: failed to launch PowerShell`n`n"
             . "Error: " e.Message "`n`n"
             . "Tried: " cmd,
             "snapnote — launch error", 16)
    }
}

quizScriptPath := A_ScriptDir "\snapnote-quiz.ps1"

!+t:: {
    ; --- 1. Validate the target script exists ---
    if !FileExist(quizScriptPath) {
        MsgBox("snapnote: snapnote-quiz.ps1 not found at`n"
             . quizScriptPath
             . "`n`n"
             . "Re-run windows/install.ps1 to install it.",
             "snapnote — missing script", 16)
        return
    }

    ; --- 2. Visual feedback ---
    ToolTip "snapnote: starting self-quiz..."
    SetTimer () => ToolTip(), -1500

    ; --- 3. Launch the PowerShell script ---
    try {
        cmd := Format('powershell.exe -NoProfile -ExecutionPolicy Bypass -File "{1}"', quizScriptPath)
        Run cmd
    } catch as e {
        MsgBox("snapnote: failed to launch PowerShell`n`n"
             . "Error: " e.Message "`n`n"
             . "Tried: " cmd,
             "snapnote — launch error", 16)
    }
}

voiceScriptPath := A_ScriptDir "\snapnote-voice.ps1"

!v:: {
    ; --- 1. Validate the target script exists ---
    if !FileExist(voiceScriptPath) {
        MsgBox("snapnote: snapnote-voice.ps1 not found at`n"
             . voiceScriptPath
             . "`n`n"
             . "Re-run windows/install.ps1 to install it.",
             "snapnote — missing script", 16)
         return
    }

    ; --- 2. Visual feedback ---
    ToolTip "snapnote: starting voice capture..."
    SetTimer () => ToolTip(), -1500

    ; --- 3. Launch the PowerShell script ---
    try {
        cmd := Format('powershell.exe -NoProfile -ExecutionPolicy Bypass -File "{1}"', voiceScriptPath)
        Run cmd, , "Hide"
    } catch as e {
        MsgBox("snapnote: failed to launch PowerShell`n`n"
             . "Error: " e.Message "`n`n"
             . "Tried: " cmd,
             "snapnote — launch error", 16)
    }
}

