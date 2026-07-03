# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this project is

`snapnote` is a clipboard-to-Obsidian pipeline bound to **Alt+Y** on two platforms (Linux/Hyprland and Windows 10/11). Pressing the key saves the current clipboard contents as a raw Markdown file in the user's Obsidian vault; a background watcher on the same machine then rewrites the file in place as a structured "Atomic Note" using the Ollama Cloud API.

The repository ships two parallel implementations with the same behavior, the same configuration file format, and the same frontmatter contract. The pipeline is the whole product — there is no application code beyond the capture/format scripts on each platform.

## Architecture

```
                      ┌──────────────────────────────┐
                      │           Alt+Y              │
                      └──────────────┬───────────────┘
                                     │
                       ┌─────────────┴─────────────┐
                       │                           │
                  Linux path                  Windows path
                       │                           │
                  Hyprland binding            snapnote-hotkey.exe (C#)
                       │                           │
                       ▼                           ▼
                  snapnote                    snapnote.ps1
                       │                           │
                       │  wl-paste                │  Get-Clipboard
                       │  snapclassify            │  snapclassify.ps1
                       │  zenity dialog           │  WinForms Form
                       │                           │
                       └─────────┬─────────────────┘
                                 │
                                 ▼
              ~/Work/personal_notes/snapnotes/<folder>/file.md   (status: raw)
                                 │
                                 │   inotifywait -m -r     FileSystemWatcher
                                 │   (Linux, systemd)      (Windows, Task Scheduler)
                                 ▼
              snapnote-daemon                      snapnote-watcher.ps1
                                 │                           │
                                 └─────────┬─────────────────┘
                                           │
                                           ▼
                                      snapformat[.ps1]
                                           │
                                           │  POST → Ollama Cloud (gpt-oss:120b)
                                           │  same prompt, same JSON shape
                                           ▼
                              Same .md, overwritten in place
                                           (status: atomic)
```

The two paths share everything below the `Alt+Y` keypress: the classifier prompt, the Study-Guide reformat prompt, the frontmatter contract, the API key rotation logic, the four-button dialog UX, and the "fall back to `root` on failure" classifier behavior.

## Repository layout

```
.
├── README.md                       # dual-platform overview, install links
├── CLAUDE.md                       # this file
├── CHANGELOG.md                    # release history
├── LICENSE                         # MIT
├── config.example.json             # config template (top-level; byte-identical
│                                   #   to the windows/ copy)
├── classifier_prompt.txt           # classifier prompt (top-level; byte-identical
│                                   #   to the windows/ copy)
│
├── install.sh                      # one-shot Linux installer (8 steps, idempotent)
├── uninstall.sh                    # reverse of install.sh
│
├── snapnote                        # Linux capture + classify + confirm + write
├── snapclassify                    # Linux AI folder classifier
├── snapformat                      # Linux AI atomic-note transformer
├── snapnote-daemon                 # Linux recursive inotifywait watcher
│
├── systemd/
│   └── snapnote-formatter.service.in   # template; rendered to ~/.config/systemd/user/
│                                       # at install time with $HOME substituted
│
├── docs/
│   ├── README.md                   # index of per-platform docs
│   ├── system_documentation.md     # Linux-specific doc
│   └── future_features.md          # 20 prioritized feature ideas
│
└── windows/                        # Windows port (PowerShell + C# hotkey daemon)
    ├── CLAUDE.md                   # Windows-specific CLAUDE.md (Windows-only details)
    ├── snapnote-hotkey.cs          # C# hotkey daemon (compiles to .exe)
    ├── snapnote.ps1                # Windows capture + classify + confirm + write
    ├── snapclassify.ps1            # Windows AI folder classifier
    ├── snapformat.ps1              # Windows AI atomic-note transformer
    ├── snapnote-watcher.ps1        # Windows FileSystemWatcher watcher
    ├── install.ps1                 # one-shot Windows installer
    ├── uninstall.ps1
    ├── config.example.json         # byte-identical to top-level
    ├── classifier_prompt.txt       # byte-identical to top-level
    └── docs/
        └── windows-port-notes.md   # Windows-specific doc
```

## Platforms — start here

When working on platform-specific code, **read the per-platform CLAUDE.md** for the gotchas and conventions that are unique to that platform. The top-level CLAUDE.md only covers the cross-cutting concerns.

- **Linux** — see [docs/system_documentation.md](docs/system_documentation.md) for the implementation deep-dive, and the script headers in `snapnote` / `snapclassify` / `snapformat` / `snapnote-daemon` for the line-by-line details.
- **Windows** — see [windows/CLAUDE.md](windows/CLAUDE.md) for the per-script notes and Windows-specific gotchas (FileSystemWatcher pitfalls, C# hotkey daemon, Task Scheduler vs NSSM, BurntToast fallback), and [windows/docs/windows-port-notes.md](windows/docs/windows-port-notes.md) for the design rationale.

## Scripts (cross-platform summary)

**Linux (bash):**
- `snapnote` — synchronous capture. Reads `wl-paste`, derives a filename from the first non-blank line (≤30 chars, alnum/space/`.`/`_`/`-`). Calls `snapclassify` to suggest a subject folder, then shows a `zenity` dialog letting the user accept, pick a different folder from a list, create a new folder on the spot, or cancel. Writes the file with `status: raw` frontmatter into the chosen subfolder. Shows a `notify-send` toast, and optionally prompts `zenity` to open the note via the `obsidian://` URI scheme.
- `snapclassify` — stateless helper. Reads note text from stdin, sends a closed-list prompt to the Ollama endpoint, prints one folder name (or `root`) on stdout. On any failure, prints `root` and exits 0 — it must never block capture. The prompt is in `classifier_prompt.txt` (separate file so it's easy to tune).
- `snapnote-daemon` — long-running watcher. `inotifywait -m -r -e close_write --include '\.md$'` on the vault directory (recursive so it sees subfolders). For each `.md` whose contents match `status: raw`, shells out to `snapformat`. The `status: raw` guard is the loop-breaker.
- `snapformat` — AI transformer. POSTs the raw content to the Ollama chat API with the Study-Guide prompt. Expects the model to reply with a JSON object `{title, content}`. Overwrites the same file with new frontmatter (`status: atomic`).

**Windows (PowerShell + C# hotkey daemon):**
- `snapnote.ps1` — same flow as `snapnote`, but `Get-Clipboard` instead of `wl-paste` and a custom WinForms `Form` instead of `zenity`. Same four-button UX.
- `snapclassify.ps1` — direct port of `snapclassify`. Reads `[Console]::In.ReadToEnd()`, calls `Invoke-RestMethod`, same closed-list validation.
- `snapnote-watcher.ps1` — `System.IO.FileSystemWatcher` with `IncludeSubdirectories = $true`, `InternalBufferSize = 65536`, per-path debounce (400ms), `Wait-FileReady` retry, and an `Error` handler that re-scans the vault on buffer overflow. See [windows/docs/windows-port-notes.md](windows/docs/windows-port-notes.md) for the five defenses.
- `snapformat.ps1` — direct port of `snapformat`. Same Study-Guide prompt, same key rotation, same JSON-in-JSON unwrap.
- `snapnote-hotkey.cs` / `snapnote-hotkey.exe` — C# hotkey daemon compiled with the built-in .NET Framework compiler. Uses `RegisterHotKey` via P/Invoke + a `NativeWindow` message pump. Launches `snapnote.ps1` hidden on Alt+Y.
- `install.ps1` — idempotent installer. Copies scripts and C# source to `%USERPROFILE%\.local\bin\`, sets up `config.json` from the template, adds the bin dir to user PATH, registers the Task Scheduler task, compiles the C# hotkey daemon and creates the `shell:startup` shortcut for `snapnote-hotkey.exe`.
- `uninstall.ps1` — reverse of `install.ps1`.

## External wiring (paths the scripts assume)

**Linux:**
- `~/.local/bin/snapnote`, `~/.local/bin/snapformat`, `~/.local/bin/snapnote-daemon`, `~/.local/bin/snapclassify`, `~/.local/bin/classifier_prompt.txt` — symlinks into this repo, created by `./install.sh`. Hyprland's `bind = ALT, Y, exec, …` calls `~/.local/bin/snapnote`.
- `~/.config/systemd/user/snapnote-formatter.service` — a real file (not a symlink) rendered at install time from `systemd/snapnote-formatter.service.in` with `$HOME` substituted. The template's `__HOME__` placeholder is what makes the installer portable to any user.
- `~/.config/snapnote/config.json` — real file with API keys. **Never edit anything in the repo to point at it differently; the script reads from this exact path.**
- `~/Work/personal_notes/snapnotes/` — the Obsidian vault output directory. Hardcoded as `VAULT_FOLDER`/`SNAPNOTES_DIR` in two scripts.

**Windows:** see [windows/CLAUDE.md](windows/CLAUDE.md) for the parallel wiring (`%USERPROFILE%\.local\bin\`, `%USERPROFILE%\.config\snapnote\config.json`, Task Scheduler `SnapnoteWatcher`, `shell:startup\snapnote-hotkey.lnk`).

## API key rotation

`config.json` has a JSON array `api_keys`. `snapformat` / `snapformat.ps1` (and `snapclassify` / `snapclassify.ps1`) iterate the array in order and use the first key that returns parseable output. This is the 429-rate-limit workaround — keys are rotated by editing the array, not the script.

## Conventions (cross-platform)

- The `status: raw` → `status: atomic` frontmatter contract is the synchronization signal. The watcher uses it to avoid infinite loops; do not add other trigger signals without re-thinking that contract.
- The Ollama response is wrapped in the API's JSON envelope (`.message.content`), and the model is told to return *another* JSON object inside that string. Both `snapformat` and `snapformat.ps1` peel both layers (bash with `jq`, PowerShell with `ConvertFrom-Json`). If you change the prompt's output format, the extraction lines need to change in lockstep on **both** platforms.
- The classifier skips the placeholder key `"YOUR_OLLAMA_CLOUD_API_KEY_HERE"` (so running before filling in keys doesn't accidentally succeed with empty data).
- **Feature parity is the rule.** A new behavior must be added to both platforms, not one. If you change a prompt, a config field, a script flag, a file extension, a frontmatter key, a filename regex, or the user dialog UX, port it to the other platform in the same commit (or in a follow-up that lands before the next release).

## Common commands

**Linux:**
```bash
# First-time setup (one command, idempotent)
./install.sh

# Tail the daemon (the most useful debug surface)
journalctl --user -u snapnote-formatter.service -f

# Restart after editing any of the four scripts
systemctl --user restart snapnote-formatter.service

# Manually reformat a file (skips the daemon, calls Ollama directly)
~/.local/bin/snapformat "Some Raw Note.md"

# Manually trigger a capture from the current clipboard
echo "paste this" | wl-copy && ~/.local/bin/snapnote

# Confirm the symlink chain after a fresh clone or move
ls -la ~/.local/bin/snapnote ~/.local/bin/snapformat ~/.local/bin/snapnote-daemon \
       ~/.config/systemd/user/snapnote-formatter.service
```

**Windows:**
```powershell
# Restart the watcher
Restart-ScheduledTask -TaskName SnapnoteWatcher

# Check watcher status
Get-ScheduledTask -TaskName SnapnoteWatcher

# Test the hotkey daemon manually
%USERPROFILE%\.local\bin\snapnote-hotkey.exe
```

## Secrets safety

`~/.config/snapnote/config.json` (Linux) and `%USERPROFILE%\.config\snapnote\config.json` (Windows) contain real Ollama Cloud API keys and are **outside the repo**. The two `config.example.json` files in this repo are the placeholder templates (and are byte-identical to each other). Before any commit that touches config, run the secrets check described in the [Secrets safety](#secrets-safety) section of `README.md` — it will print nothing if clean.

## Things that are deliberately not in this repo

- `~/.config/snapnote/config.json` (Linux) and `%USERPROFILE%\.config\snapnote\config.json` (Windows) — real keys, no symlink
- `~/Work/personal_notes/snapnotes/` (Linux) and the parallel Windows path — generated notes
- The Hyprland binding line itself (`~/.config/hypr/bindings.conf`) — that file is system-wide, edited in place
- The `windows/snapnote-windows/` separate-repo local copy at `~/projects/snapnote-windows/` — kept as a stale local copy after the merge, but the canonical source of truth is this repo
