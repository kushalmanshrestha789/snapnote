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

### Task 9-10: v0.5 feature set + GDI+ redesign
- Built all 11 v0.5 features into snapnote.cs: stats panel (words/chars/reading time), RichTextBox activity log with colored icons, emoji tab buttons + visual hierarchy, confidence display from classifier, fake TabControl with AI Output + keywords panels, AI suggestions (rename + tags), Markdown preview via WebBrowser, dark mode toggle, command palette (Ctrl+K), recent captures sidebar list
- GDI+ redesign: borderless form, custom title bar with close/max/min (WM_NCHITTEST), double buffering, unified dark theme (#1e1e2e base, #6366f1 accent)
- Custom RoundedButton class (GDI+ owner-draw) with anti-aliased rounded corners, hover/press color transitions, drop shadow
- Fake TabControl: 3 custom buttons as tab headers, 3px accent underline on active; 3 Panels for content, only active visible
- Dark ComboBox helper (DarkCombo): OwnerDrawFixed, DropDownList, SetWindowTheme dark scrollbar
- Dark scrollbars on _clipPreview, _aiOutputBox, _keywordsBox, _activityLog via SetWindowTheme("DarkMode_Explorer")
- Dark Settings dialog with full dark theme, owner-draw combo, dark text inputs
- Folder selection dialog (FolderPickerDialog): borderless with custom title bar, 1px border, red hover close, clipboard preview, folder dropdown + New Folder button
- Open Vault: launches Obsidian.exe --disable-gpu --no-sandbox directly
- LLM title generation via GetAISuggestions + GenerateTitle fallback
- "Vault Root" rename to disambiguate from subfolders
- Removed old snapnote-hotkey.exe from startup/local bin, app now starts minimized to tray (WindowState=Minimized, ShowInTaskbar=false)

### Fixes applied
- **Title gen bug (Jul 4)**: GetAISuggestions sent full clipboard text → LLM truncated JSON → parse failed → fell back to raw first-line substring. Fixed: truncate to 3000 chars in GetAISuggestions, strengthen GenerateTitle prompt to forbid quoting verbatim, replace first-line fallback in SaveToFile with timestamp-only.
- **Confidence badge**: New green/amber pill next to suggested folder, clears after user picks folder.
- **Clear log button**: "Clear" button in activity log header row.
- **Titlebar icon**: 16x16 GDI+-drawn icon (white checkmark on indigo square).
- **SHORTCUTS section removed**: Empty section header deleted.
- **Format combo tooltip**: Hover shows format descriptions.
- **Classifier prompt files**: Updated both copies to "Vault Root" (was "root").
- **Destination dropdown sync (Jul 4)**: After save, _folderCombo.SelectedIndex now matches actual folder used (FindStringExact).
- **Stray glyph sanitization (Jul 4)**: Created SanitizeDisplay() — strips control chars, zero-width spaces, BOM, object replacement. Applied to _clipPreview.Text and FolderPickerDialog previewBox.Text.
- **SplitContainer crash (Jul 4)**: Panel1MinSize/Panel2MinSize set in constructor at default container width (150px) → Width - Panel2MinSize negative → InvalidOperationException. Fixed: moved both min sizes and SplitterDistance to Load event with SafeSplitterMinSizes/SafeSplitterDistance helpers (clamped, try/catch, Resize event handler).
- **Clipboard preview layout (Jul 4)**: Added explicit RowStyles (100%/26px) to clipInner TableLayoutPanel — text box now dominates 85-90% vertical space. Reduced stats label padding to 4px top.

## Architecture

```
snapnote.exe (C# WinForms, 66 KB)
├── SnapnoteForm : Form
│   ├── BuildUI() — SplitContainer, left sidebar (folder/combo/stats/recent), right tab panel (clipboard/AI output/keywords)
│   ├── CaptureAndSave() — clipboard → classify → save → AI format
│   ├── CallAI() — shared AI caller (Ollama Cloud API)
│   ├── Classify() — inline classify prompt, folder+confidence extraction
│   ├── GenerateTitle() — LLM title generation (3-6 words semantic)
│   ├── GetAISuggestions() — JSON title+tags+content from AI
│   ├── FormatNoteAtomic() / FormatNoteSummary() — AI formatting
│   ├── RegisterHotkey() — Alt+Y via Win32 RegisterHotKey (loaded on startup)
│   ├── HotkeyListener : NativeWindow — WndProc subclass
│   ├── DrawTitleBar() — GDI+ custom title bar with close/max/min
│   ├── SafeSplitterDistance / SafeSplitterMinSizes — clamped try/catch helpers
│   └── SanitizeDisplay() — strips control chars from display text
├── RoundedButton : Button — GDI+ owner-draw, anti-aliased rounded corners
├── FolderPickerDialog : Form — borderless folder picker with preview
├── SettingsForm : Form — modal for keys/model/URL/provider/vault
└── NativeMethods — SetWindowTheme DllImport
```

## Key Decisions
- **Built-in JSON parser** — `System.Web.Extensions` / `JavaScriptSerializer` (available in all .NET Framework 4.x)
- **Two extract layers** — Ollama returns `{message: {content: "..."}}` where content is itself JSON. Both peel both layers in snapformat/snapformat.ps1
- **Auto-save + optional AI format** — Capture Now does full read→classify→save→(optional AI rewrite)
- **Three output formats**: Raw (no AI), Atomic (study guide), Summary (concise)
- **Editable folder combo** — type a new folder name + Enter to create it on the fly
- **Obsidian launched directly** via executable path + --disable-gpu --no-sandbox (URI scheme unreliable)
- **Obsidian vault**: `P:\Obsidian_records\OBSI_records`
- **Config**: `~/.config/snapnote/config.json` (outside repo)
- **Four API keys in rotation** — scripts iterate config.api_keys[], skip placeholder
- **Borderless form chosen** over native title bar for complete dark theme immersion
- **Native TabControl abandoned** in favor of custom buttons + panels (no white backgrounds, no grey borders)
- **SetWindowTheme("DarkMode_Explorer")** used instead of owner-drawn scrollbars
- **SafeSplitterDistance** clamps between Panel1MinSize and Width-Panel2MinSize with try/catch, called on Load + Resize
- **SanitizeDisplay** shared across all clipboard-preview surfaces to prevent control-char leak

## 2026-07-04 (late): AccentButton + bug verifications + startup checkbox

### AccentButton (replaces RoundedButton)
- Created `AccentButton : Button` at namespace level (was nested in SnapnoteForm as `RoundedButton`)
- Full owner-draw: `OnPaintBackground` no-op, `OnPaint` draws rounded rect with accent fill + centered text, no border, no shadow
- Manual hover/pressed: lighter on MouseEnter, darker on MouseDown
- `SetStyle(ControlStyles.Selectable, false)` — no focus rectangle ever
- `FlatAppearance.BorderSize = 0` — no other FlatAppearance props relied on
- Applied to all 3 accent buttons: Capture Now (sidebar), Save (SettingsForm), Save (FolderPickerDialog)
- Build: 67 KB (was 68 KB — slightly smaller after dropping FlatAppearance props)

### Bug verifications (all confirmed already fixed from prior session)
1. **SplitContainer crash** — SafeSplitterMinSizes(150,300) + SafeSplitterDistance(270) in Load event, re-clamped in Resize, try/catch wrappers
2. **Capture Now border** — BorderColor=AccentColor, MouseDownBackColor/OverBackColor/BackColor=Transparent (now superceded by AccentButton's full owner-draw)
3. **+ button alignment** — Height=32 matches combo, Font 14 Regular, Padding(0,2,0,0)
4. **Clipboard preview vs stats** — RowStyle(Percent,100) + RowStyle(Absolute,26), stats padding 2,4,2,2

### Startup-on-boot checkbox
- Added to SettingsForm (row 5, spans 2 columns, pre-checked if shell:startup\snapnote.lnk exists)
- Save creates/removes shortcut via WScript.Shell COM
- Form height increased 420→470

### File audit (%USERPROFILE%\.local\bin\)
- Dead (GUI replaces): snapnote.ps1, snapclassify.ps1, snapnote-hotkey.cs
- Active: snapformat.ps1, snapnote-watcher.ps1, classifier_prompt.txt
- Unrelated: claude.exe (241 MB Claude Code binary)

## Architecture (updated)

```
snapnote.exe (C# WinForms, 67 KB)
├── SnapnoteForm : Form
│   ├── BuildUI() — SplitContainer, left sidebar, right tab panel (clipboard/AI/keywords)
│   ├── CaptureAndSave() — clipboard → classify → save → AI format
│   ├── CallAI() — shared AI caller
│   ├── Classify() / GenerateTitle() / GetAISuggestions()
│   ├── FormatNoteAtomic() / FormatNoteSummary()
│   ├── RegisterHotkey() — Alt+Y via Win32 RegisterHotKey
│   ├── HotkeyListener : NativeWindow
│   ├── DrawTitleBar() — GDI+ custom title bar
│   ├── SafeSplitterDistance / SafeSplitterMinSizes
│   └── SanitizeDisplay()
├── AccentButton : Button — full owner-draw, no native chrome
├── FolderPickerDialog : Form — borderless folder picker with preview
├── SettingsForm : Form — modal for keys/model/URL/provider/vault + startup checkbox
└── NativeMethods — SetWindowTheme DllImport
```

## Pending / Open
- Vault watcher (snapformat.ps1 + snapnote-watcher.ps1) still runs as separate scheduled task — less relevant now since snapnote.cs does formatting in-process
- No test suite — all testing manual
- `classifier_prompt.txt` exists but is not used by snapnote.cs (prompt is inline — kept for external script compatibility)
- Old snapclassify scripts still return "root" (legacy, GUI does inline classify with "Vault Root")
- Dead files in %USERPROFILE%\.local\bin\ (snapnote.ps1, snapclassify.ps1, snapnote-hotkey.cs) could be cleaned up
