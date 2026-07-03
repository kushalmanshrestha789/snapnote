# AGENTS.md — snapnote

Dual-platform (Linux bash / Windows PowerShell) clipboard-to-Obsidian pipeline bound to Alt+Y. No package manager, no test suite, no CI/CD.

## Platform parity rule

Every feature, prompt change, config field, or dialog UX change must be ported to **both** platforms in the same commit (or a follow-up before the next release). The two `config.example.json` files and the two `classifier_prompt.txt` files are byte-identical — edit both copies in lockstep.

## Architecture (tl;dr)

1. Alt+Y fires the capture script (`snapnote` / `snapnote.ps1`) — reads clipboard, AI-classifies folder, shows 4-button dialog, writes file with `status: raw` frontmatter.
2. A file watcher (`snapnote-daemon` / `snapnote-watcher.ps1`) detects new `.md` with `status: raw` and shells out to the formatter.
3. The formatter (`snapformat` / `snapformat.ps1`) POSTs to Ollama Cloud API, overwrites the file with `status: atomic` frontmatter + AI-generated content.

## Critical conventions

- **`status: raw` → `status: atomic`** is the loop-breaker signal. Do NOT add other trigger signals without rethinking the contract.
- **Classifier always falls back to `root`** on any failure. It must never block capture.
- **API key rotation**: scripts iterate `config.api_keys[]` and use the first parseable response. The placeholder `YOUR_OLLAMA_CLOUD_API_KEY_HERE` is always skipped.
- **Double JSON unwrap**: Ollama returns `{message: {content: "..."}}` where the string is itself JSON. Both `snapformat` and `snapformat.ps1` peel both layers. Classifier expects `{folder}`, formatter expects `{title, content}`. Changing the prompt's output format requires updating extraction code on **both** platforms.
- **Filename from first line**: first non-blank line, ≤30 chars, `[[:alnum:] \.\_-]` only. Timestamp (no colon) used as fallback. Frontmatter `created` field uses `yyyy-MM-dd HH:mm` (with colon).
- **Relative paths in `snapformat`**: if the argument is not absolute, it's resolved under `$VAULT_FOLDER/$SNAPNOTES_DIR/` (Linux) or `%USERPROFILE%\Work\personal_notes\snapnotes\` (Windows).

## Secrets safety

Real API keys live **outside the repo** at `~/.config/snapnote/config.json` (Linux) or `%USERPROFILE%\.config\snapnote\config.json` (Windows). Before committing:
```bash
git grep -i 'ollama.*api' -- ':!README.md' ':!CLAUDE.md' ':!AGENTS.md' ':!docs/*' ':!windows/*'
```
Visually scan staged diff for any 32+ char hex string that could be a key.

## Developer commands

### Linux
- Tail daemon: `journalctl --user -u snapnote-formatter.service -f`
- Restart daemon: `systemctl --user restart snapnote-formatter.service`
- Format one file: `~/.local/bin/snapformat "Note.md"`
- Simulate capture: `echo "text" | wl-copy && ~/.local/bin/snapnote`
- Setup: `./install.sh` (idempotent)

### Windows
- Restart watcher: `Restart-ScheduledTask -TaskName SnapnoteWatcher`
- Watcher status: `Get-ScheduledTask -TaskName SnapnoteWatcher`
- Test hotkey manually: double-click `%USERPROFILE%\.local\bin\snapnote-hotkey.exe`
- Setup: `powershell -ExecutionPolicy Bypass -File windows\install.ps1`

## Non-obvious gotchas

- **`windows/CLAUDE.md` does not exist** — root `CLAUDE.md` references it as the Windows-specific guide, but the file was never created. See `windows/docs/windows-port-notes.md` instead.
- **No test suite, no CI/CD at all** — all testing is manual.
- **systemd unit has `__HOME__` placeholder** — `systemd/snapnote-formatter.service.in` is rendered via `sed "s|__HOME__|${HOME}|g"` at install time. The template is tracked; the rendered file at `~/.config/systemd/user/snapnote-formatter.service` is not.
- **Windows scripts use `$PSScriptRoot`** for sibling file resolution (classifier_prompt.txt, snapformat.ps1). Linux scripts use `readlink -f "$0"` then `dirname`.
- **`ErrorActionPreference` differs**: `snapclassify.ps1` uses `'SilentlyContinue'`; all other Windows scripts use `'Stop'`.
- **Windows watcher has 5 defenses** against FileSystemWatcher unreliability: 64KB buffer (`InternalBufferSize` = 65536), narrowed `NotifyFilter`, `Wait-FileReady` retry (200ms backoff, 30s timeout), 400ms per-path debounce, Error handler that re-scans vault on overflow. The Linux inotifywait watcher (`snapnote-daemon`) has none of these — `inotifywait` is reliable by design.
- **Hotkey .exe** is compiled from `windows/snapnote-hotkey.cs` using the built-in .NET Framework C# compiler (`csc.exe`). It is a 6 KB standalone PE binary with no external dependencies. Installer has 3 states: pre-built .exe (A), compile from source (B), error (C). The binary is **not** committed (`.gitignore` excludes `windows/dist/`).
- **Installer .exe** (`windows/snapnote-setup.cs`) is a self-contained installer built via `windows/build-installer.ps1`. It embeds all scripts, classifier prompt, config example, and C# hotkey source as resources. End users download and run `snapnote-setup.exe` — no tools, no downloads, no admin needed.
- **Ollama API URL** defaults to `https://ollama.com/api/chat`, model to `gpt-oss:120b`. Both are settable in `config.json`.
