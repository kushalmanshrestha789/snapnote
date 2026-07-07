# snapnote

Clipboard → Obsidian "Atomic Note" pipeline, bound to **Alt+Y** on Linux (Hyprland) and Windows (AutoHotkey v2). The same product, the same configuration file format, the same frontmatter contract — two platform implementations.

## Install

### Linux (Hyprland / Wayland)

```bash
git clone https://github.com/kushalmanshrestha789/snapnote.git ~/projects/snapnote
cd ~/projects/snapnote
./install.sh
```

`install.sh` handles every step: tool preflight, `~/.local/bin` symlinks, `~/.config/snapnote/config.json` bootstrap, systemd --user unit, service start. Re-running it is safe. When the installer finishes it prints the Hyprland binding line — add it to `~/.config/hypr/bindings.conf` and run `hyprctl reload`.

To uninstall: `./uninstall.sh` (leaves your config and notes in place).

### Windows (10 / 11)

**1. Get the pre-built `snapnote-hotkey.exe` from a GitHub Release** (recommended — no AutoHotkey install required):

1. Visit the [Releases page](https://github.com/kushalmanshrestha789/snapnote/releases) and download `snapnote-hotkey.exe` from the latest release.
2. Place it at `%USERPROFILE%\.local\bin\snapnote-hotkey.exe`:
   ```powershell
   # From the folder you downloaded to:
   Move-Item .\snapnote-hotkey.exe $env:USERPROFILE\.local\bin\snapnote-hotkey.exe
   ```

**2. Clone and run the installer:**

```powershell
git clone https://github.com/kushalmanshrestha789/snapnote.git C:\projects\snapnote
cd C:\projects\snapnote\windows
powershell -ExecutionPolicy Bypass -File install.ps1
```

The installer copies scripts to `%USERPROFILE%\.local\bin\`, registers a Task Scheduler task, and creates a `shell:startup` shortcut that runs the pre-built `snapnote-hotkey.exe` — none of that needs admin.

**Alternative to step 1:** if you'd rather not download a binary, [install AutoHotkey v2](https://www.autohotkey.com/download/) (pick the **v2.0** download) and re-run `install.ps1`. The installer will fall back to running `hotkey.ahk` via the AHK v2 runtime. The pre-built `.exe` is still the recommended path because it removes the AHK dependency.

When you press **Alt+Y**, a brief "snapnote: capturing…" tooltip near the cursor confirms the hotkey fired, then the folder picker dialog appears. If nothing happens at all, see the "Hotkey is not firing" troubleshooting section in [windows/docs/windows-port-notes.md](windows/docs/windows-port-notes.md).

To uninstall: `powershell -ExecutionPolicy Bypass -File uninstall.ps1` (leaves your config and notes in place).

---

```
Alt+Y
  │
  ▼
  hotkey      ── Linux: Hyprland binding       ──▶  snapnote
              ── Windows: AutoHotkey v2 .ahk    ──▶  snapnote.ps1
  │
  │   capture (wl-paste / Get-Clipboard)
  │   AI folder classifier (snapclassify[.ps1])
  │   user confirms the folder (zenity / WinForms)
  ▼
  ~/Work/personal_notes/snapnotes/<folder>/file.md   (status: raw)
  │
  │   file watcher:
  │   - Linux:   snapnote-daemon  (inotifywait -m -r, systemd --user)
  │   - Windows: snapnote-watcher.ps1  (FileSystemWatcher, Task Scheduler)
  ▼
  snapformat[.ps1]    POST → Ollama Cloud (gpt-oss:120b)
  │
  ▼
  Same .md, overwritten    (status: atomic)
```

Two platforms, one pipeline. The classifier prompt, the Study-Guide reformat prompt, the frontmatter contract, and the API key rotation logic are identical across both.

## Platforms

This repository ships two parallel implementations. Pick your platform, follow its guide, and you're capturing notes in 5 minutes.

### Linux (Hyprland / Wayland)

- **Install:** `./install.sh` from the repo root — idempotent 8-step installer (tool preflight, `~/.local/bin` symlinks, `config.json` bootstrap, systemd --user unit, service start, Hyprland binding hint). See [Install](#install) above.
- **Status:** original implementation. Mature.
- **Scripts:** `snapnote`, `snapclassify`, `snapformat`, `snapnote-daemon` (root of this repo), plus `install.sh` / `uninstall.sh`.
- **Hotkey wiring:** one line in `~/.config/hypr/bindings.conf` (printed by the installer at the end of the run).

### Windows (10 / 11)

- **Install:** `install.ps1` from `windows/` — one-shot installer (see [Install](#install) above).
- **Install guide:** [windows/docs/windows-port-notes.md](windows/docs/windows-port-notes.md) — PowerShell scripts, AutoHotkey v2 hotkey, Task Scheduler, WinForms folder picker.
- **Status:** complete port. Feature-parity with Linux (see [windows/docs/windows-port-notes.md](windows/docs/windows-port-notes.md) for the full feature-by-feature mapping).
- **Scripts:** `windows/snapnote.ps1`, `windows/snapclassify.ps1`, `windows/snapformat.ps1`, `windows/snapnote-watcher.ps1`, `windows/hotkey.ahk`, `windows/install.ps1`, `windows/uninstall.ps1`.
- **Hotkey wiring:** `install.ps1` registers an autostart shortcut for `hotkey.ahk` in `shell:startup`.

## Shared contracts

These three things are the same on Linux and Windows. They are what let a user keep one `config.json` and one set of notes in sync across machines.

- **`config.json` shape** — `{ api_keys: [...], model: ..., api_url: ... }`. See [config.example.json](config.example.json) (top-level; the Windows installer bootstraps from [windows/config.example.json](windows/config.example.json) — the two are byte-identical).
- **`classifier_prompt.txt`** — the AI folder-classification behavior. The two copies in this repo are byte-identical.
- **`status: raw` → `status: atomic` frontmatter contract** — the loop-breaker signal between capture and watcher. The watcher's "only reformat if `status: raw` is present" guard is what prevents the in-place rewrite from re-triggering itself.

## Shared conventions

- **API key rotation** — both `snapformat` and `snapclassify` iterate `config.api_keys` in order and use the first key that returns parseable output. To rotate, edit the array; no script changes.
- **Classifier fallback to `root`** — if the API call fails, the model is unreachable, or the model returns an invented folder name, both classifier implementations print `root` and exit 0. The capture flow must never block on classification.
- **Closed-list prompt** — the classifier is told to return *one* of the existing `snapnotes/` subfolders, or the string `root`. It will not invent a new folder name.
- **User-confirmed folder routing** — the capture script shows a four-button dialog (Use / Pick another / New folder / Cancel). Cancel writes nothing.

## Quick reference (cross-platform)

| What | Linux | Windows |
|---|---|---|
| Capture script | `snapnote` | `snapnote.ps1` |
| Classifier | `snapclassify` | `snapclassify.ps1` |
| Formatter | `snapformat` | `snapformat.ps1` |
| Watcher | `snapnote-daemon` (systemd --user) | `snapnote-watcher.ps1` (Task Scheduler `SnapnoteWatcher`) |
| Anki card generator | `snapnote-cards` | `snapnote-cards.ps1` |
| Study Dashboard | `snapnote-dashboard` | `snapnote-dashboard.ps1` |
| Hotkey | Hyprland binding | `hotkey.ahk` (AutoHotkey v2) |
| Folder picker | `zenity` | WinForms `Form` |
| Real config | `~/.config/snapnote/config.json` | `%USERPROFILE%\.config\snapnote\config.json` |
| Output vault | `~/Work/personal_notes/snapnotes/` | `%USERPROFILE%\Work\personal_notes\snapnotes\` |
| Classifier prompt | `classifier_prompt.txt` (next to script) | `classifier_prompt.txt` (next to script) |

## Required system tools

**Linux:** `wl-clipboard` (`wl-paste`), `inotify-tools` (`inotifywait`), `jq`, `curl`, `libnotify` (`notify-send`), `zenity`, `xdg-open`. An Ollama Cloud API key (or swap the URL/model in `config.json` for another OpenAI-compatible endpoint).

**Windows:** PowerShell 5.1+ (ships with Windows 10/11), AutoHotkey v2 (from <https://www.autohotkey.com/download/>), optionally the `BurntToast` module for nicer toast notifications (`Install-Module -Name BurntToast -Scope CurrentUser`). An Ollama Cloud API key.

## Maintenance

- **Update API keys:** edit `~/.config/snapnote/config.json` (Linux) or `%USERPROFILE%\.config\snapnote\config.json` (Windows). Same shape on both.
- **Tweak the prompt:** edit the prompt at the top of `snapformat` (Linux) or `$prompt` at the top of `windows/snapformat.ps1` (Windows), then restart the watcher.
- **Change the layout rules:** the prompt and the JSON extraction in `snapformat` / `snapformat.ps1` are coupled — see the note in `CLAUDE.md`.
- **Add a feature:** see [docs/future_features.md](docs/future_features.md) for the prioritized backlog. Implement on Linux first, then port the same behavior to Windows — both implementations need to stay feature-parity.

## Secrets safety

`config.json` holds real Ollama Cloud API keys and lives at `~/.config/snapnote/config.json` (Linux) or `%USERPROFILE%\.config\snapnote\config.json` (Windows) — **outside the repo**. `config.example.json` and `windows/config.example.json` are the placeholder templates. Before every commit, verify no real keys leaked into the tracked tree:

```bash
cd ~/projects/snapnote
git diff --cached
# or, for the whole tree regardless of staging:
git grep -i 'ollama.*api' -- ':!README.md' ':!CLAUDE.md' ':!docs/*' ':!windows/*'
# the docs and config.example files legitimately mention the API; just confirm the only matches are in those files
```

Then visually scan the diff for any hex-string of 32+ characters that could be a key. If something looks wrong, `git reset` the staging area and edit the file before re-adding.

## See also

- [docs/README.md](docs/README.md) — index of per-platform and per-topic docs
- [docs/system_documentation.md](docs/system_documentation.md) — Linux implementation deep-dive
- [docs/future_features.md](docs/future_features.md) — 20 prioritized feature ideas
- [windows/README.md](windows/README.md) — Windows install guide
- [windows/docs/windows-port-notes.md](windows/docs/windows-port-notes.md) — Windows implementation deep-dive
- [CHANGELOG.md](CHANGELOG.md) — release history
