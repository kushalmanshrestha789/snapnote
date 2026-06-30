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
