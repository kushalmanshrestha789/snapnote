# Changelog

All notable changes to snapnote are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.5.0] — 2026-07-05

The Windows side gets a full WinForms GUI rewrite — `snapnote.cs` replaces
the `snapnote-hotkey.exe` + `snapnote.ps1` + `snapclassify.ps1` stack with a
single 67 KB C# executable that does capture, classification, save, and
optional AI formatting inline. The pipeline is now in-process on Windows;
`%USERPROFILE%\.local\bin\` only needs `snapformat.ps1`,
`snapnote-watcher.ps1`, and `classifier_prompt.txt` from the old PowerShell
stack.

### Added
- **`windows/snapnote.cs`** — single-file WinForms GUI (.NET Framework 4.x,
  ~2380 lines). Borderless form, custom GDI+ title bar, dark theme, double
  buffered, owner-drawn `AccentButton` / `SecondaryButton` / `TabButton`
  classes. Built-in `RegisterHotKey` for global Alt+Y. Inline Ollama API
  calls via `HttpWebRequest` (no PowerShell, no Newtonsoft.Json — uses
  `System.Web.Extensions` for `JavaScriptSerializer`).
- **Feature #2 — reclassify existing notes** — `snapnote-reclassify` (bash)
  and `windows/snapnote-reclassify.ps1` (PowerShell) walk the vault, find
  every `status: raw` note, call `snapclassify` on the content, and if the
  suggested folder differs from the current subfolder, prompt the user to
  move + format. Interactive prompt (comma-separated indices, `a` = all,
  `q` = quit). Same API key rotation, same `status: raw` → `status:
  atomic` contract, same fallback-to-root behavior on both platforms.
- **`docs/future_features.md`** — Feature #2 marked as ✅ DONE in the
  quick-pick table, the build-order list, and the section heading.
- **v0.5 GUI features in `snapnote.cs`** — stats panel (word/char/reading
  time), RichTextBox activity log with colored icons, AI Output / Keywords
  tabs, AI suggestions (rename + tags), Markdown preview via
  `WebBrowser`, dark mode toggle (default on), command palette
  (Ctrl+K), recent captures sidebar.
- **Startup-on-boot checkbox** in the in-app Settings dialog — toggles
  `shell:startup\snapnote.lnk` via `WScript.Shell` COM.

### Changed
- **Windows capture flow** — the old 3-process stack
  (`snapnote-hotkey.exe` → `snapnote.ps1` → `snapclassify.ps1`) is
  superseded by `snapnote.exe`. The hotkey daemon
  (`snapnote-hotkey.exe` / `hotkey.ahk`) and the PowerShell capture /
  classifier scripts are no longer needed in `%USERPROFILE%\.local\bin\`;
  `snapformat.ps1` and `snapnote-watcher.ps1` remain because the watcher
  is a separate scheduled task.
- **Code review refactor pass** on `windows/snapnote.cs`:
  - `Theme` static class consolidates all dark-theme color constants
    (removed three duplicate color blocks across `SnapnoteForm`,
    `SettingsForm`, `FolderPickerDialog`).
  - `Sizing` static class holds all magic numbers (border width, title
    bar height, splitter distances, preview max lengths, etc.).
  - `ApplySplitLayout(SplitContainer)` replaces the ad-hoc
    `SafeSplitterDistance` / `SafeSplitterMinSizes` helpers — single
    try/catch, clamped to the current container width, re-applied on
    `Load` and `Resize`.
  - `SetCurrentFolder(folder, showConfidenceColor)` is the single
    source of truth for the active destination — updates the
    suggested-folder label, the confidence pill, and the destination
    combo in one call.
  - `SanitizeDisplay(string)` is routed through every UI text surface
    (clipboard preview, folder-picker preview, AI Output box, Keywords
    box, activity log entries) — strips control chars, zero-width
    spaces, BOM, object replacement.
  - `AccentButton` (primary actions) + `SecondaryButton` (neutral
    actions) + `TabButton` (custom fake `TabControl` headers) replace
    the previous `FlatStyle.Flat` + `FlatAppearance` pattern.
  - `PromptCreateFolder(ComboBox, string, Action<string>)` extracted to
    a static helper used by both the main form's `+` button and the
    folder-picker dialog's `New Folder` button.

### Notes
- The old PowerShell scripts (`snapnote.ps1`, `snapclassify.ps1`,
  `hotkey.ahk`, `snapnote-hotkey.cs`) are still in `windows/` for
  reference but are no longer the active capture flow. The installer
  (`windows/install.ps1`) and the standalone installer
  (`windows/snapnote-setup.cs`) are also kept for users who prefer the
  classic 3-process stack or want the one-shot installer.
- The Linux side is unchanged. The capture / classify / format / watch
  scripts on Linux are already a clean bash pipeline; the WinForms GUI
  rewrite is Windows-only.
- Build output: `windows/dist/snapnote.exe` (67 KB, SHA-256
  `32F39386D0D3F4C1EC54DDDEEA7F1AD8D081217A216AEBBA0EA46FF03F481933`).
  `windows/dist/` and `publish/` are both `.gitignore`d — the binaries
  are hosted on the [Releases
  page](https://github.com/kushalmanshrestha789/snapnote/releases).

## [0.2.3] — 2026-07-03

Stop tracking the pre-built `snapnote-hotkey.exe` in the source repo. v0.2.2
inverted the .gitignore to allow tracking it; that was the wrong call —
compiled binaries belong in GitHub Release assets, not the source tree
(merges-on-binary, bloat on clone, conflicts in PRs). The .exe is now
hosted on the [Releases page](https://github.com/kushalmanshrestha789/snapnote/releases)
and the install flow downloads it from there.

### Changed
- `.gitignore` — `windows/dist/` is now fully ignored. The previous
  v0.2.2 pattern (`windows/dist/*` with `!windows/dist/snapnote-hotkey.exe`
  re-include) is reverted.
- `windows/install.ps1` step 8 — State A (pre-built .exe) now looks for
  `%USERPROFILE%\.local\bin\snapnote-hotkey.exe` (where the user puts it
  after downloading from a Release) instead of `windows\dist\` (the
  in-repo location that no longer exists). State C's error message
  points at the GitHub Releases page directly.
- `README.md` Windows install block — new "1. Get the pre-built
  snapnote-hotkey.exe from a GitHub Release" step before the
  `git clone` / `install.ps1` block. Includes a one-line
  `Invoke-WebRequest` snippet for downloading from the release asset
  URL.
- `windows/docs/windows-port-notes.md` "Building a standalone
  snapnote-hotkey.exe" section rewritten for the Release flow: the
  build artifact is uploaded via `gh release create` (or the GitHub
  web UI), not `git commit`. End-user download + install is two
  commands: `Invoke-WebRequest` to fetch the asset, then `install.ps1`.

### Note
- The `.exe` was never actually committed in v0.2.2 (the v0.2.2 commit
  only changed `.gitignore`, install.ps1, and the build script — no
  binary in the tree), so no `git rm --cached` cleanup is needed. If
  you did a local build that created `windows/dist/snapnote-hotkey.exe`,
  it's already excluded by this commit's `.gitignore` update.

## [0.2.2] — 2026-07-03

Ship a pre-built standalone `snapnote-hotkey.exe` so end users never need
to install AutoHotkey v2. The previous v0.2.1 release required AHK v2 as a
runtime dependency; v0.2.2 makes it optional — `install.ps1` prefers the
committed `.exe` and only falls back to the AHK v2 runtime when the `.exe`
is absent.

### Added
- `windows/build-hotkey-exe.ps1` — one-time build script. Locates
  `Ahk2Exe.exe` (bundled with AutoHotkey v2), compiles `hotkey.ahk` to
  `windows/dist/snapnote-hotkey.exe` with `/compress 2` (UPX), and
  reports the output size and SHA-256. Idempotent — re-running rebuilds.
- `windows/dist/snapnote-hotkey.exe` — the pre-built binary. **Not in
  this commit** — must be built on a Windows dev box with AHK v2
  installed (one command: `powershell -ExecutionPolicy Bypass -File
  build-hotkey-exe.ps1`) and committed separately as a binary follow-up
  commit. Once present, install.ps1 picks it up automatically.

### Changed
- `windows/install.ps1` step 8 rewritten with three explicit states:
  - **State A (preferred):** `windows/dist/snapnote-hotkey.exe` present
    → copy to `~/.local/bin/`, shortcut points at the `.exe` directly.
    No AHK v2 install needed on the target machine.
  - **State B (fallback):** no `.exe` but AHK v2 runtime present →
    use the AHK v2 binary + `hotkey.ahk`, as in v0.2.1.
  - **State C (clear error):** neither present → print a yellow
    warning with two paths to recovery (get the `.exe` from the repo
    or install AHK v2). No more silent "install complete" with no
    hotkey wired up.
- `.gitignore` updated: `windows/dist/*` ignored **except**
  `windows/dist/snapnote-hotkey.exe`, which is tracked. This keeps
  future Ahk2Exe intermediates (custom `.bin`, `.ico`) out of the
  repo while still shipping the final binary.
- `windows/uninstall.ps1` now removes `snapnote-hotkey.exe` from
  `~/.local/bin/` along with the four `.ps1` scripts and `hotkey.ahk`.
- `windows/docs/windows-port-notes.md` gets a new "Building a
  standalone `snapnote-hotkey.exe`" section covering the build steps,
  the size/SHA-256 verification, the commit step, and when to rebuild.
- `README.md` Windows install block now mentions the `.exe` path and
  what happens if neither the `.exe` nor AHK v2 is present.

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
