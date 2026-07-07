# v0.1.0 — First stable release (Linux + Windows)

This is the first public release of snapnote. It ships the same clipboard-to-Obsidian pipeline on two platforms with the same configuration file format and the same frontmatter contract.

## What's in this release

**Linux (Hyprland / Wayland)**
- Global hotkey: **Alt+Y** (Hyprland)
- Capture: `wl-paste` → raw `.md` in the Obsidian vault
- AI folder classification: `snapclassify` (Ollama Cloud, key rotation)
- Folder picker: `zenity` with four-button UX (Use / Pick another / New folder / Cancel)
- Background watcher: `snapnote-daemon` (systemd --user, `inotifywait -m -r`)
- AI reformat: `snapformat` (Ollama Cloud, key rotation, same Study-Guide prompt)

**Windows (10 / 11)**
- Global hotkey: **Alt+Y** (AutoHotkey v2)
- Capture: `Get-Clipboard` → raw `.md` in the Obsidian vault
- AI folder classification: `snapclassify.ps1`
- Folder picker: WinForms `Form` with the same four-button UX
- Background watcher: `snapnote-watcher.ps1` (Task Scheduler `SnapnoteWatcher`, `FileSystemWatcher`)
- AI reformat: `snapformat.ps1` (same prompt, same API)
- One-shot installer: `windows/install.ps1` (copies scripts, sets up Task Scheduler, creates `shell:startup` shortcut)

**Both platforms**
- Shared `config.json` shape — same `api_keys`, `model`, `api_url` fields. A user can sync the same file across machines.
- Shared `classifier_prompt.txt` — the AI's folder-classification behavior is identical.
- Shared `status: raw` → `status: atomic` frontmatter contract — the synchronization signal between capture and watcher.
- Shared Ollama API key rotation pattern (try each key in order, fall back gracefully on failure).
- Shared "fall back to `root` on failure" classifier behavior — capture must never block on classification.

## Install

**Linux** (Arch / Hyprland):
```bash
git clone https://github.com/kushalmanshrestha789/snapnote.git ~/projects/snapnote
cd ~/projects/snapnote

# Restore the runtime symlinks
ln -sf "$(pwd)/snapnote"            ~/.local/bin/snapnote
ln -sf "$(pwd)/snapformat"          ~/.local/bin/snapformat
ln -sf "$(pwd)/snapnote-daemon"     ~/.local/bin/snapnote-daemon
ln -sf "$(pwd)/snapclassify"        ~/.local/bin/snapclassify
ln -sf "$(pwd)/systemd/snapnote-formatter.service" \
                                    ~/.config/systemd/user/snapnote-formatter.service

# Create your real config from the template and fill in API keys
mkdir -p ~/.config/snapnote
cp config.example.json ~/.config/snapnote/config.json
$EDITOR ~/.config/snapnote/config.json

# Start the daemon
systemctl --user daemon-reload
systemctl --user enable --now snapnote-formatter.service
```

Then add the Hyprland binding in `~/.config/hypr/bindings.conf`:
```
bind = ALT, Y, exec, /home/<you>/.local/bin/snapnote
```

**Windows** (10 / 11):
1. Install [AutoHotkey v2](https://www.autohotkey.com/download/) if you don't have it.
2. `git clone https://github.com/kushalmanshrestha789/snapnote.git C:\path\to\snapnote`
3. From PowerShell (regular, not admin):
   ```powershell
   cd C:\path\to\snapnote\windows
   powershell -ExecutionPolicy Bypass -File install.ps1
   ```
4. Edit `%USERPROFILE%\.config\snapnote\config.json` to add your Ollama Cloud API key.
5. Log out and back in to start the Task Scheduler task and the AutoHotkey hotkey.
6. Press **Alt+Y** to capture the current clipboard.

## Documentation

- Top-level overview: [README.md](README.md)
- Linux implementation: [docs/system_documentation.md](docs/system_documentation.md)
- Windows implementation: [windows/docs/windows-port-notes.md](windows/docs/windows-port-notes.md)
- Future-feature roadmap: [docs/future_features.md](docs/future_features.md)
- Full changelog: [CHANGELOG.md](CHANGELOG.md)

## Known limitations

This is a v0.1.0 — the core capture-and-format loop works end-to-end on both platforms, but most of the 20 ideas in `docs/future_features.md` are not yet implemented. Notably absent: Anki card generation, voice capture, screenshot-to-OCR, contradictions detector, session rituals. The classifier only suggests one folder; tagging and multi-folder are future work. No CI, no signed releases, no Windows `.exe` wrapper.

## Breaking changes

None. This is the first release.
