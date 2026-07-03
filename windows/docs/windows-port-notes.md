# Windows port notes

A companion doc to `README.md` and `CLAUDE.md`. Where the README is "how to use it" and CLAUDE.md is "how to work on it", this is "what's different from the Linux version and why".

## Why a C# hotkey daemon (not PowerShell, not AutoHotkey)

The hotkey daemon (`snapnote-hotkey.cs` / `snapnote-hotkey.exe`) is a tiny C# program compiled with the built-in .NET Framework C# compiler (`csc.exe` — ships with all Windows 10/11 machines). It uses `RegisterHotKey` (Win32 API via P/Invoke) with a `NativeWindow` message pump to listen for Alt+Y.

Why C# over the alternatives:
- **PowerShell alone** can register a hotkey via `RegisterHotKey` + a hidden WinForms loop, but the code is fragile and hard to debug.
- **AutoHotkey** requires a separate install, v1/v2 detection, and an extra runtime.
- **C#** compiles to a 6 KB native .exe with zero external dependencies (the .NET Framework is pre-installed). The source is a single readable file with no DSL or macro magic.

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
| Alt+Y global hotkey | Hyprland | `snapnote-hotkey.exe` (C#) |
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

If pressing **Alt+Y** does nothing, work through this checklist in order.

### 1. Confirm the hotkey process is running

Look in the system tray (near the clock) for the snapnote application icon. If it's there, the hotkey is registered. If not:

```powershell
# Check if the process is running
Get-Process "snapnote-hotkey" -ErrorAction SilentlyContinue
```

If no process is found, the startup shortcut may not have fired at logon. Run the .exe manually from `%USERPROFILE%\.local\bin\snapnote-hotkey.exe` — the system tray icon should appear.

### 2. Confirm the startup shortcut exists

```powershell
$shortcut = Join-Path ([Environment]::GetFolderPath("Startup")) "snapnote-hotkey.lnk"
if (Test-Path $shortcut) {
    $wsh = New-Object -ComObject WScript.Shell
    $lnk = $wsh.CreateShortcut($shortcut)
    "Target:    $($lnk.TargetPath)"
    "Workdir:   $($lnk.WorkingDirectory)"
} else {
    "Shortcut missing — re-run install.ps1"
}
```

The shortcut's `TargetPath` should be `%USERPROFILE%\.local\bin\snapnote-hotkey.exe`.

### 3. Check for hotkey conflicts

Some applications reserve Alt+Y (e.g., some terminals use it for yank). Try a different application with an editable text field (like Notepad) — if the folder picker appears there but not in your terminal, the terminal is eating the keystroke.

### 4. Confirm the PowerShell script path

The hotkey daemon launches `powershell.exe -File "%USERPROFILE%\.local\bin\snapnote.ps1"`. To verify the script exists:

```powershell
Test-Path "$env:USERPROFILE\.local\bin\snapnote.ps1"   # must be True
```

If False, re-run `install.ps1`.

### 5. Watch for balloon notifications

When Alt+Y fires, `snapnote-hotkey.exe` shows a system-tray balloon: "snapnote: capturing..." **If you see the balloon, the hotkey is wired correctly** — the failure is downstream (in the PowerShell script, the API call, or the watcher). If no balloon, the hotkey daemon isn't running or another app has the hotkey.

## Building `snapnote-hotkey.exe`

The hotkey daemon is a C# program compiled with the .NET Framework's built-in `csc.exe` — no runtime dependencies, no separate install steps. The compiler is included with Windows 10/11.

### How the .exe is produced

`windows/build-hotkey-exe.ps1` runs `csc.exe` (at `%windir%\Microsoft.NET\Framework\v4.0.30319\csc.exe`) with the C# source at `windows/snapnote-hotkey.cs`, producing a ~6 KB Windows PE binary at `windows/dist/snapnote-hotkey.exe`.

The `install.ps1` step 8 tries to compile from source if no pre-built .exe is found, using the same built-in compiler.

### Build steps

```powershell
cd C:\path\to\snapnote\windows
powershell -ExecutionPolicy Bypass -File build-hotkey-exe.ps1
```

The script reports the output path, size, and SHA-256. No additional tools or downloads needed — `csc.exe` ships with Windows.

### When to rebuild

Rebuild whenever `snapnote-hotkey.cs` changes. The build script is idempotent: re-running it overwrites the existing binary.

## Standalone installer (`snapnote-setup.exe`)

The standalone installer is a C# program (`windows/snapnote-setup.cs`) compiled to a single .exe with all scripts, config template, classifier prompt, and hotkey C# source embedded as resources. End users download and run it — no repo clone, no tools, no admin needed.

### How it's built

```powershell
cd C:\path\to\snapnote\windows
powershell -ExecutionPolicy Bypass -File build-installer.ps1
```

Output: `windows/dist/snapnote-setup.exe` (~43 KB).

### What it does

1. Creates `%USERPROFILE%\.local\bin\`, `.config\snapnote\`, `Work\personal_notes\snapnotes\`
2. Extracts all scripts and the classifier prompt to `~/.local/bin/`
3. Creates `config.json` from the example if not present
4. Adds `~/.local/bin/` to user PATH
5. Registers the `SnapnoteWatcher` Task Scheduler task and starts it
6. Compiles `snapnote-hotkey.exe` from the embedded C# source using `csc.exe`
7. Creates `shell:startup\snapnote-hotkey.lnk`
8. Shows a completion dialog
