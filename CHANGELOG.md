# Changelog

All notable changes to snapnote are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.1] — 2026-07-03

Fixes the Windows Alt+Y hotkey. The previous `hotkey.ahk` had three problems
that combined into "nothing happens when I press Alt+Y":

1. Path resolution via `A_AppData "\..\..\.local\bin\..."` is fragile — it
   depends on `%APPDATA%` walking up exactly two levels to `%USERPROFILE%`,
   which is the conventional default but not guaranteed.
2. No visual feedback. PowerShell is launched in a hidden window, so any
   error in `snapnote.ps1` is invisible. The user had no way to tell
   whether the hotkey fired, whether the script was missing, or whether
   the launch failed.
3. The installer copied only the four `.ps1` scripts to `~/.local/bin/`.
   The startup shortcut pointed at the repo's `hotkey.ahk`, so moving the
   repo broke the hotkey. The installer also did not distinguish AHK v1
   from v2 installs — a v1 install would silently fail to run the v2
   script.

### Changed
- `windows/hotkey.ahk` rewritten using AHK v2 best practices:
  - Uses `A_ScriptDir` to find `snapnote.ps1` next to itself. install.ps1
    now installs both files to the same directory, so the path resolution
    is independent of `%APPDATA%`, `%USERPROFILE%`, or repo location.
  - Drops the redundant `#UseHook` directive (v2 uses the hook by default
    for hotkeys — confirmed against the
    [v2 docs](https://www.autohotkey.com/docs/v2/lib/_UseHook.htm)).
  - Uses `Format()` to build the PowerShell command line, instead of
    relying on implicit string concatenation.
  - On Alt+Y, shows a 1.5-second "snapnote: capturing…" tooltip near the
    cursor so the user has visible confirmation the hotkey fired. If
    `snapnote.ps1` is missing, the tooltip is replaced with a clear
    error MsgBox telling the user to re-run `install.ps1`.

- `windows/install.ps1` rewritten for the new hotkey wiring:
  - **Copies `hotkey.ahk` to `%USERPROFILE%\.local\bin\`** (alongside the
    `.ps1` scripts), and points the `shell:startup` shortcut at the
    *copied* file. The wiring now survives moving or renaming the repo.
  - Probes well-known AHK v2 install locations first
    (`%ProgramFiles%\AutoHotkey\v2\`, the WOW6432 node, the MSIX install
    path) before falling back to PATH lookup. Warns explicitly if the
    resolved `.exe` is not in a `\v2\` subfolder (i.e., a v1 install),
    since a v1 install cannot run `#Requires AutoHotkey v2.0` scripts.

- `windows/uninstall.ps1` now removes `hotkey.ahk` from `~/.local/bin/`
  along with the four `.ps1` scripts.

- `windows/docs/windows-port-notes.md` gets a new "Hotkey is not firing"
  troubleshooting section with seven ordered checks, including the
  manual double-click test, the v1-vs-v2 detection snippet, and a guide
  to the system-tray AHK icon.

### Notes
- No change to the capture flow (`snapnote.ps1`) or the watcher
  (`snapnote-watcher.ps1`). The fix is entirely in the hotkey layer and
  the installer wiring.
- The Linux `install.sh` (v0.2.0) already used the equivalent pattern
  (`readlink -f` for the prompt, real file for the rendered systemd
  unit). The Windows side now matches.

## [0.2.0] — 2026-07-03

Linux installer + uninstaller bring the Linux side of the pipeline to feature
parity with the Windows one-shot `install.ps1` / `uninstall.ps1`.

### Added
- `install.sh` — one-shot Linux installer at the repo root. Eight numbered
  steps, all idempotent: tool preflight (`wl-paste`/`inotifywait`/`jq`/`curl`/
  `notify-send`/`zenity`/`xdg-open`/`systemctl`), XDG dir creation, symlinking
  the four scripts plus `classifier_prompt.txt` into `~/.local/bin/`,
  bootstrapping `~/.config/snapnote/config.json` from `config.example.json`
  (if missing), rendering the systemd --user unit from a new
  `systemd/snapnote-formatter.service.in` template with `$HOME` substituted,
  `daemon-reload` + `enable --now`, restarting the service so the user sees
  it work without logging out, and printing the Hyprland
  `bind = ALT, Y, exec, ~/.local/bin/snapnote` line for manual paste into
  `~/.config/hypr/bindings.conf`. Mirrors the structure of `windows/install.ps1`.
- `uninstall.sh` — reverse of `install.sh`. Stops and disables the service,
  removes the rendered systemd unit, removes the five `~/.local/bin/`
  symlinks (but only if they point into this repo), prints the preserved
  config + vault block, and offers to remove the empty parent dirs. Leaves
  the user's `config.json` and Obsidian vault untouched. Mirrors
  `windows/uninstall.ps1`.
- Top-level `README.md` "Install" section: copy-pasteable `git clone` +
  `./install.sh` (Linux) and `git clone` + `install.ps1` (Windows) blocks
  near the top of the file. Replaces the prior "follow this guide" pointer
  with concrete commands.

### Changed
- `systemd/snapnote-formatter.service` renamed to
  `systemd/snapnote-formatter.service.in`. The tracked unit now contains a
  `__HOME__` placeholder and is rendered into
  `~/.config/systemd/user/snapnote-formatter.service` at install time. This
  fixes the hardcoded `/home/cipher` path that previously meant the tracked
  unit only worked on one machine.
- `CLAUDE.md` — Repository layout now lists `install.sh` and `uninstall.sh`
  and renames the systemd entry to `*.service.in`; the *External wiring
  (Linux)* section now describes the wiring as the installer's output and
  points at the rendered (not symlinked) unit; the *Common commands (Linux)*
  block adds `./install.sh` as the canonical first-time setup.
- `docs/system_documentation.md` and `docs/README.md` — one-line pointer at
  `./install.sh`. The deep-dive content of `system_documentation.md` is
  unchanged.

### Notes
- `install.sh` does **not** edit `~/.config/hypr/bindings.conf`. The Hyprland
  binding is one user-edited line; the installer prints it for the user to
  paste, matching the existing manual workflow.
- `install.sh` aborts (rather than warns-and-continues, the way
  `windows/install.ps1` does for AutoHotkey) when a required tool is
  missing. Half-installed Linux pipelines fail in ways the user can't debug
  from the GUI; a hard preflight fail is easier to recover from.

## [0.1.0] — 2026-06-30

First public release. The core capture-classify-format loop is implemented on
both Linux (Hyprland) and Windows (10/11) with the same behavior, the same
configuration file format, and the same frontmatter contract.

### Added
- **Linux pipeline**: `snapnote` (capture + classify + confirm + write),
  `snapclassify` (AI folder classifier), `snapformat` (AI atomic-note
  transformer), `snapnote-daemon` (recursive inotifywait watcher), systemd
  user unit `systemd/snapnote-formatter.service`.
- **Windows pipeline**: `windows/snapnote.ps1`, `windows/snapclassify.ps1`,
  `windows/snapformat.ps1`, `windows/snapnote-watcher.ps1` (FileSystemWatcher
  watcher with debounce, Wait-FileReady retry, and buffer-overflow recovery),
  `windows/hotkey.ahk` (AutoHotkey v2 global hotkey), `windows/install.ps1`
  (one-shot installer for scripts, PATH, Task Scheduler, shell:startup
  shortcut), `windows/uninstall.ps1`.
- AI folder classification with a closed-list prompt: the model is told to
  return one of the existing `snapnotes/` subfolders or the string `root`,
  never an invented folder name. Silent fall-back to `root` on API failure.
- User-confirmed folder routing via a four-button dialog (Use / Pick another /
  New folder / Cancel) on both platforms — `zenity` on Linux, WinForms `Form`
  on Windows.
- API key rotation across an `api_keys` array in `config.json` — each script
  tries the keys in order and uses the first that returns parseable output.
  Works around HTTP 429 rate limits without scripting.
- Shared `status: raw` → `status: atomic` frontmatter contract between
  capture and watcher, used as the loop-breaker for the watcher's in-place
  reformatting.
- `config.example.json` (top-level + in `windows/`, byte-identical).
- `classifier_prompt.txt` (top-level + in `windows/`, byte-identical).
- `LICENSE` (MIT).
- `README.md`, `CLAUDE.md`, `docs/system_documentation.md` (Linux),
  `docs/future_features.md`, `windows/docs/windows-port-notes.md` (Windows),
  `docs/README.md` (per-platform doc index).

### Known limitations
- 18 of the 20 ideas in `docs/future_features.md` are not yet implemented.
  Most notably: Anki card generation, voice capture, OCR, contradiction
  detection, session rituals, and multi-folder classification. See the
  docs file for the full menu and a suggested build order.
- The classifier is single-folder only; it does not return tags or
  multi-folder suggestions.
- The reformatting prompt is a single hard-coded Study-Guide layout; there
  is no per-folder prompt variant yet.
- No CI / GitHub Actions. No signed releases. No Windows `.exe` wrapper.

[0.1.0]: https://github.com/kushalmanshrestha789/snapnote/releases/tag/v0.1.0
