#Requires AutoHotkey v2.0
#SingleInstance Force
#Persistent
#UseHook

; snapnote global hotkey: Alt+Y
; Launches the PowerShell capture script when pressed.
; Installed by install.ps1 to autostart via shell:startup shortcut.

!y:: {
    try {
        scriptPath := A_AppData "\..\..\.local\bin\snapnote.ps1"
        Run 'powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "' scriptPath '"',, "Hide"
    } catch as e {
        MsgBox "snapnote failed to launch: " e.Message
    }
}
