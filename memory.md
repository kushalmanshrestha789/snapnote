# snapnote — Session Memory

## 2026-07-04: Full C# GUI rewrite + UI redesign

### Task 1: Remove AutoHotkey, replace with C# hotkey daemon
- Uninstalled AutoHotkey v2 from the system
- Created `windows/snapnote-hotkey.cs` — C# hotkey daemon using RegisterHotKey + NativeWindow
  - `HOTKEY_ID=1`, `MOD_ALT|MOD_NOREPEAT`, `VK_Y=0x59`
  - Shells out to `snapnote.ps1` for the actual capture
- Compiled to `windows/dist/snapnote-hotkey.exe` (13 KB) using `csc.exe` (built-in .NET Framework 4.x compiler)
- Updated `windows/install.ps1`, `windows/uninstall.ps1` to use C# instead of AHK
- Created startup shortcut in `shell:startup`
- Updated README.md, CLAUDE.md, AGENTS.md, docs/ to remove AHK references
- Updated `windows/build-hotkey-exe.ps1` build script

### Task 2: Compile hotkey .exe via .NET compiler
- First attempt: `csc.exe` not found — needed v4.0.30319 path
- Successfully compiled with:
  ```
  C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe /nologo /target:winexe
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll
  /reference:System.dll /out:windows\dist\snapnote-hotkey.exe windows\snapnote-hotkey.cs
  ```

### Task 3: Create standalone installer
- Created `windows/snapnote-setup.cs` — self-contained installer with all scripts embedded as resources
  - Embeds: snapnote.ps1, snapnote-watcher.ps1, snapformat.ps1, snapclassify.ps1, classifier_prompt.txt, config.example.json, snapnote-hotkey.cs
  - No external downloads needed — unpacks to `%USERPROFILE%\.local\bin\`
  - Creates scheduled task for watcher, startup shortcut for hotkey
- Built via `windows/build-installer.ps1` → `windows/dist/snapnote-setup.exe` (43 KB)

### Task 4: Alt+Y diagnostic — user pressed and nothing happened
- The app registered Alt+Y hotkey but provided no visual feedback
- Enhanced `snapnote-hotkey.cs` with a GUI LogWindow (Form) showing green-on-black terminal log
- Compiled and reinstalled
- User saw log but found "check log window for output" message frustrating — wanted proper GUI integration

### Task 5: Build full GUI app `snapnote.cs`
- Created `windows/snapnote.cs` — replaces snapnote-hotkey.exe + snapnote.ps1 + snapclassify.ps1
  - Four tabs: Capture, Log, Settings, About
  - Global Alt+Y via RegisterHotKey + NativeWindow
  - Inline Ollama API calls via HttpWebRequest (no PowerShell dependency)
  - Manual JSON parsing via regex (no Newtonsoft.Json dependency)
- Compile errors fixed:
  - Line 186: `_vaultLabel` was `TextBox` but assigned `Label` → changed type to `Label`
  - Line 222: `NativeWindow.WndProc` is protected → created `HotkeyListener` subclass

### Task 6: Hotkey garbage collection bug
- `HotkeyListener` was a local variable in `RegisterHotkey()` → garbage collected → hotkey silently died
- Fixed: stored as form field `_hotkeyWindow` to keep reference alive
- Added finalizer to `HotkeyListener` for cleanup

### Task 7: Full UI redesign (per user feedback)
- Replaced tab-based layout with single-window two-panel design:
  - **Left panel** (280px): Capture button, folder suggestion, destination combo, hotkey card
  - **Right panel** (flex): large clipboard preview on top, green activity log on bottom
  - **Status strip**: "Ready" + vault path
- **Menu strip**: File (Capture, Open Vault, Settings, Exit), Help (About)
- **Keyboard shortcuts**: Ctrl+O (vault), Ctrl+Q (quit), Ctrl+, (settings)
- **Clean typography**: Segoe UI 10pt, Consolas 9pt for code/monospace
- **Proper spacing**: 14px padding, section headers styled as labels
- **Style**: white left panel with blue capture button, dark activity area with green text
- **Settings**: moved to modal dialog (SettingsForm) instead of tab
- Compile fixes: split container constraints moved to `Load` event (was crashing at 0-width form)

### Task 8: Obsidian URI + memory.md
- Obsidian not installed on this machine — removed `obsidian://open` dialog
- Removed blocking popup entirely — now saves silently with balloon tip and activity log
- User can open vault folder from left panel "Open Vault" button
- Created this `memory.md` to track session progress

## Architecture

```
snapnote.exe (C# WinForms, 34 KB)
├── SnapnoteForm : Form
│   ├── BuildUI() — two-panel SplitContainer + format dropdown + editable folder
│   ├── CaptureAndSave() — clipboard → classify → save → AI format
│   ├── CallAI() — shared AI caller (Ollama + OpenAI-compatible)
│   ├── Classify() — folder classification via AI
│   ├── FormatNoteAtomic() — study guide generation
│   ├── FormatNoteSummary() — concise summary generation
│   ├── RegisterHotkey() — Alt+Y via Win32 RegisterHotKey
│   └── HotkeyListener : NativeWindow — WndProc subclass
├── SettingsForm : Form — modal dialog for keys/model/URL/provider/vault
```

## Key Decisions
- **Built-in JSON parser** — `System.Web.Extensions` / `JavaScriptSerializer` (available in all .NET Framework 4.x)
- **Auto-save + optional AI format** — Capture Now does full read→classify→save→(optional AI rewrite)
- **Three output formats**: Raw (no AI), Atomic (study guide), Summary (concise)
- **Editable folder combo** — type a new folder name + Enter to create it on the fly
- **Two providers**: Ollama (cloud/local) and OpenAI-compatible (LM Studio)
- **Configurable vault path** in settings
- **Obsidian vault**: `P:\Obsidian_records\OBSI_records` (URI vault name `OBSI_records`)
- **Obsidian GPU fix**: registry handler patched with `--disable-gpu --no-sandbox`

## Pending / Open
- Vault watcher (snapformat.ps1 + snapnote-watcher.ps1) still runs as separate scheduled task — less relevant now since snapnote.cs does formatting in-process
- No test suite — all testing manual
- `classifier_prompt.txt` exists but is not used by snapnote.cs (prompt is inline)
- Config file stored at `~/.config/snapnote/config.json`
