# Changelog

All notable changes to snapnote are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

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
