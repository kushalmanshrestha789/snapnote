# Windows port notes

A companion doc to `README.md` and `CLAUDE.md`. Where the README is "how to use it" and CLAUDE.md is "how to work on it", this is "what's different from the Linux version and why".

## Why PowerShell + AutoHotkey, not just PowerShell

PowerShell alone can register a hotkey via the `RegisterHotKey` Win32 API + a hidden WinForms message loop, but it's ugly to write and easy to get wrong (modifier-key edge cases, message-pump blocking, hotkey contention with other apps). AutoHotkey v2 has had 20+ years to get the hotkey plumbing right. Using AHK v2 for *just the hotkey* and PowerShell for *everything else* is the cleanest split: the PowerShell scripts are testable in isolation, and the hotkey is one tiny `.ahk` file you can read in 30 seconds.

## Why Task Scheduler, not NSSM

The two real options for a long-running background process on Windows are:

1. **Task Scheduler** with an `AtLogOn` trigger — built-in, no admin needed, restartable, easy to inspect (`taskschd.msc`).
2. **NSSM** — wraps any exe as a proper Windows service. More reliable (auto-restart on crash, runs before logon) but requires a third-party install.

For a personal-tool daemon, Task Scheduler is the right choice. NSSM wins for production services that need to run on a server 24/7. The Task Scheduler task is set to auto-restart on failure (`RestartCount = 3, RestartInterval = 1 minute`) so a crash doesn't silently take the watcher down.

## Why a WinForms `Form`, not a `FolderBrowserDialog`

The Linux `zenity --question` with custom buttons (`Use` / `Pick another` / `New folder…` / `Cancel`) is a four-button dialog. The native `System.Windows.Forms.FolderBrowserDialog` is a *single* "pick a folder" picker — no custom buttons, no suggestion, no "use the AI's suggestion" affordance. The cleanest equivalent is a small custom `Form` with the four buttons, plus a second `Form` for the "pick another" sub-dialog. That's what's in `Show-FolderPickerForm` and `Pick-AnotherDialog` in `snapnote.ps1`.

The trade-off: ~150 lines of WinForms boilerplate instead of one `zenity` call. The benefit: the user gets the same four-button UX as the Linux version, and the picker can pre-select the AI's suggestion.

## FileSystemWatcher — why the script is so defensive

Linux's `inotifywait` is reliable by design: it gives you a `close_write` event (the file is fully written and closed), and it queues events without losing them. Windows' `FileSystemWatcher` is **not**:

- It fires on `Created` *before* the file is fully written. Reading at that moment throws `IOException`.
- A single save fires `Changed` multiple times (write + size + lastwrite). You have to debounce.
- The internal 8KB buffer can overflow on burst writes, and the failure is silent — events are just lost.
- `IncludeSubdirectories = $true` watches the existing tree via `ReadDirectoryChangesW(bWatchSubtree=TRUE)`. New subfolders created *after* the watcher starts are still included (good), but deep trees with high churn hit the buffer cap fast.

The watcher's defenses (per the [Microsoft docs](https://learn.microsoft.com/en-us/dotnet/api/system.io.filesystemwatcher) and the [FileSystemWatcher Follies post](https://learn.microsoft.com/en-us/archive/blogs/winsdk/filesystemwatcher-follies)):

1. **`InternalBufferSize = 65536`** — 8x the default, catches most bursts.
2. **`NotifyFilter` narrowed** to the four events we care about.
3. **`Wait-FileReady`** — retries `File.Open(Read, None)` with 200ms backoff, up to 30s, before reading.
4. **Per-path debounce** — ignore repeat events within 400ms.
5. **`Error` event handler** — on buffer overflow, do a full re-scan of the vault for any `status: raw` files the watcher may have missed.

Together, these replicate the Linux daemon's reliability. The script is more code than the Linux version (~110 lines vs ~30), but every extra line is doing one of these five jobs.

## config.json — the same file, two locations

The Linux version reads from `~/.config/snapnote/config.json`. The Windows version reads from `%USERPROFILE%\.config\snapnote\config.json`. The shape is **byte-identical**. If you maintain a sync between machines (Syncthing, a USB stick, git-crypt), you can use the same `config.json` everywhere.

```json
{
  "api_keys": [...],
  "model": "gpt-oss:120b",
  "api_url": "https://ollama.com/api/chat"
}
```

`install.ps1` creates `%USERPROFILE%\.config\snapnote\config.json` from `config.example.json` on first run; subsequent runs leave it alone.

## What we deliberately didn't port

- **`wayland-specific` things** (obviously) — `wl-paste`, `wl-copy`, `xdg-open`, Hyprland bindings.
- **symlinks** — Windows doesn't have user-mode symlinks that survive across most app contexts without dev-mode toggles. The installer just *copies* the scripts to `%USERPROFILE%\.local\bin\`. Editing a script in the project repo doesn't auto-propagate; the user re-runs `install.ps1` or copies the file manually.
- **`~/.config/snapnote/system_documentation.md` symlink** — the Linux repo has a symlink from `~/.config/snapnote/system_documentation.md` to the in-repo doc. Windows doesn't need it; the README is the canonical doc.
- **systemd-style logging to journal** — there's no `journalctl` on Windows. The Task Scheduler task writes its stdout/stderr to the Application event log, which the user can inspect with `Get-WinEvent`.

## Cross-platform feature parity (as of this port)

| Feature | Linux | Windows |
|---|---|---|
| Alt+Y global hotkey | Hyprland | AutoHotkey v2 |
| Clipboard capture | `wl-paste` | `Get-Clipboard` |
| AI folder classifier | `snapclassify` (bash) | `snapclassify.ps1` |
| WinForms-style folder picker | `zenity --question --list --entry` | Custom `System.Windows.Forms.Form` |
| Recursive file watch | `inotifywait -m -r` | `System.IO.FileSystemWatcher` |
| Background process | `systemd --user` | Task Scheduler AtLogOn |
| Notifications | `notify-send` | BurntToast (or `MessageBox` fallback) |
| AI reformat | `snapformat` (bash) | `snapformat.ps1` |
| Config file | `~/.config/snapnote/config.json` | `%USERPROFILE%\.config\snapnote\config.json` |
| `status: raw` / `status: atomic` frontmatter | ✓ | ✓ |
| Key rotation across `api_keys` array | ✓ | ✓ |
| Closed-list folder classification | ✓ | ✓ |
| Failure → fall back to `root` | ✓ | ✓ |
| Failure → "atomic" formatter exits non-zero | ✓ | ✓ |

The two repos are feature-parity complete. Future features added to either version should be ported to the other.

## Hotkey is not firing — troubleshooting

If pressing **Alt+Y** does nothing, work through this checklist in order. The most common cause is a v1 / v2 mismatch, or the autostart shortcut not being created.

### 1. Confirm AutoHotkey v2 is installed (not v1)

`hotkey.ahk` starts with `#Requires AutoHotkey v2.0`. A v1 install (`AutoHotkey.exe` somewhere in `C:\Windows\` or `%ProgramFiles%` without a `v2` subfolder) cannot run a v2 script — it will throw a syntax error on the `#Requires` line and exit silently.

```powershell
# Where is the .exe that would handle the hotkey?
Get-Command AutoHotkey.exe | Select-Object -ExpandProperty Source
# Should be inside a "\v2\" folder, e.g.
#   C:\Program Files\AutoHotkey\v2\AutoHotkey.exe
# If you see ...\AutoHotkey\AutoHotkey.exe (no \v2\), that's v1.
```

`install.ps1` v0.2.1+ warns explicitly when it detects a v1 install. Re-run it after installing v2 from <https://www.autohotkey.com/download/> (pick the "v2.0" download).

### 2. Confirm the startup shortcut exists

```powershell
# Should print the .lnk's full path and target.
$shortcut = Join-Path ([Environment]::GetFolderPath("Startup")) "snapnote-hotkey.lnk"
if (Test-Path $shortcut) {
    $wsh = New-Object -ComObject WScript.Shell
    $lnk = $wsh.CreateShortcut($shortcut)
    "Target:    $($lnk.TargetPath)"
    "Args:      $($lnk.Arguments)"
    "Workdir:   $($lnk.WorkingDirectory)"
} else {
    "Shortcut missing — re-run install.ps1"
}
```

The shortcut's `TargetPath` should be `...\AutoHotkey\v2\AutoHotkey.exe` and `Args` should be `"C:\Users\<you>\.local\bin\hotkey.ahk"`.

### 3. Run the hotkey script manually to test

Double-click `%USERPROFILE%\.local\bin\hotkey.ahk` in Explorer. AHK v2 should launch silently (it lives in the system tray — look for the green "H" icon). Press **Alt+Y** — you should see a small "snapnote: capturing…" tooltip near the cursor, then either the folder-picker dialog (success) or an error MsgBox (failure, with details).

If the tooltip appears but no PowerShell process spawns, the issue is in the `Run` line (see step 5). If nothing appears at all, the hotkey isn't being registered — check the system tray for the AHK icon, and confirm no other app has grabbed Alt+Y (e.g., some terminals reserve `Alt+Y` for tab/yank).

### 4. Confirm the AHK process is running at all

Open Task Manager → Details tab. There should be an `AutoHotkey v2.exe` process running as your user. If not, the autostart shortcut isn't firing at logon, or the .exe path in the shortcut is wrong. Re-run `install.ps1`.

### 5. Confirm the PowerShell script path

The hotkey launches `powershell.exe -File "<A_ScriptDir>\snapnote.ps1"`. `A_ScriptDir` is the directory the .ahk file lives in, which should be `%USERPROFILE%\.local\bin\`. To verify:

```powershell
Test-Path "$env:USERPROFILE\.local\bin\snapnote.ps1"   # must be True
Test-Path "$env:USERPROFILE\.local\bin\hotkey.ahk"     # must be True
```

If either is False, the `install.ps1` step 2 didn't run cleanly — re-run it.

### 6. PowerShell execution policy

The hotkey launches with `-ExecutionPolicy Bypass` explicitly, so the system execution policy is overridden. If you still see a "running scripts is disabled" error, the issue is elsewhere (likely a UAC / non-interactive session split — the hotkey's PowerShell runs non-interactively, the policy bypass should cover it).

### 7. The new version (v0.2.1+) prints a tooltip on success

The rewritten `hotkey.ahk` shows a 1.5-second "snapnote: capturing…" tooltip near the cursor the moment Alt+Y fires. **If you see the tooltip, the hotkey is wired correctly** — the failure is downstream (in the PowerShell script, the API call, or the watcher). If you don't see the tooltip, the hotkey itself isn't firing — go back to step 1.

## Building a standalone `snapnote-hotkey.exe`

The v0.2.2+ installer prefers a pre-built `.exe` over the AHK v2 runtime + `.ahk` combination. The `.exe` is fully self-contained — no AutoHotkey install, no v1/v2 detection, no script-management headaches. **The end user just downloads it from the GitHub Releases page, drops it in `~/.local/bin/`, and Alt+Y works.**

### How the .exe is produced

`windows/build-hotkey-exe.ps1` calls `Ahk2Exe.exe` (bundled with AutoHotkey v2) with `/in hotkey.ahk /out dist\snapnote-hotkey.exe /compress 2`. The output is a single ~1.5 MB Windows PE binary that contains the AHK runtime + the script. The startup shortcut in step 8 of `install.ps1` runs the `.exe` directly, so the machine needs no AHK install.

### Build steps (one-time, on any Windows box with AHK v2)

1. Install AutoHotkey v2 from <https://www.autohotkey.com/download/> (pick the **v2.0** download).
2. From a regular PowerShell in the `windows/` directory:
   ```powershell
   cd C:\path\to\snapnote\windows
   powershell -ExecutionPolicy Bypass -File build-hotkey-exe.ps1
   ```
3. The script reports the output path, size, and SHA-256:
   ```
   === build complete ===
   Output : C:\path\to\snapnote\windows\dist\snapnote-hotkey.exe
   Size   : 1.42 MB (1492992 bytes)
   SHA256 : <hash>
   ```
4. **Test it:** double-click `dist\snapnote-hotkey.exe` in Explorer. The system-tray AHK icon should appear. Press **Alt+Y** — you should see the "snapnote: capturing…" tooltip near the cursor and the folder picker dialog. If that works, the binary is ready to upload.

### Distributing via GitHub Releases (NOT the source repo)

The `.exe` is hosted as a **GitHub Release asset**, not committed to the source repo. This keeps the repo lightweight, avoids merge conflicts on binary diffs, and follows the [recommended practice](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository) for distributing compiled artifacts.

To upload a new build:

1. Build it (steps above).
2. Create a new GitHub Release. From PowerShell with the `gh` CLI:
   ```powershell
   cd C:\path\to\snapnote
   git tag v0.2.3
   git push origin v0.2.3
   gh release create v0.2.3 `
       --title "v0.2.3" `
       --notes-file release-notes.md `
       windows\dist\snapnote-hotkey.exe
   ```
   Or via the GitHub web UI: <https://github.com/kushalmanshrestha789/snapnote/releases/new> → upload `windows\dist\snapnote-hotkey.exe` as a release asset.
3. End users then download it from <https://github.com/kushalmanshrestha789/snapnote/releases> and place it at `%USERPROFILE%\.local\bin\snapnote-hotkey.exe` before running `install.ps1`.

The download + install is two commands:
```powershell
# Download (replace URL with the actual release asset URL)
Invoke-WebRequest -Uri "https://github.com/kushalmanshrestha789/snapnote/releases/latest/download/snapnote-hotkey.exe" `
                  -OutFile "$env:USERPROFILE\.local\bin\snapnote-hotkey.exe"

# Then run the installer as usual
cd C:\path\to\snapnote\windows
powershell -ExecutionPolicy Bypass -File install.ps1
```

### When to rebuild

Rebuild the `.exe` whenever `hotkey.ahk` changes — the binary embeds the script source. The build script is idempotent: re-running it overwrites the existing binary.

### Why we don't auto-build on install

`Ahk2Exe` is a separate download (~3 MB) on top of the AHK v2 install. Auto-building on install would require either shipping `Ahk2Exe.exe` in the repo (bloat), or asking the user to install yet another tool. A release-page download is simpler and standard practice.

## Why we kept the hotkey as a separate `.ahk` file

PowerShell alone can register a global hotkey via the `RegisterHotKey` Win32 API + a hidden WinForms message loop, but the code is ugly and easy to get wrong. AHK v2 has had 20+ years to get the hotkey plumbing right, and the script is 30 lines instead of 200. The trade is one extra install step (AutoHotkey v2) for a much smaller, more reliable hotkey. **For end users, the pre-built `.exe` removes that extra step entirely** — they get the AHK runtime benefits (small binary, no dependencies, reliable hotkey registration) without the install dance.
