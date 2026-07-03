# Snapnote System Documentation

## Install

Run `./install.sh` from the repo root. The script handles every step of the wiring described in this file (tool preflight, `~/.local/bin` symlinks, `~/.config/snapnote/config.json` bootstrap, systemd --user unit, service start, Hyprland binding hint). It is idempotent — re-running it is a no-op.

This file is the *what* and *why*; the script is the *how*.

## Overview
Snapnote is an automated pipeline that captures clipboard content and transforms it into professional, structured "Atomic Notes" (Study Guides) for Obsidian.

## Workflow
1. **Capture (`Alt + Y`)**: Triggered by the `snapnote` script. It captures the current clipboard content.
2. **Classify**: `snapnote` calls `snapclassify`, which sends the content to the AI engine with a closed-list prompt of the existing `snapnotes/` subfolders. The AI returns one folder name (or `root`).
3. **Confirm**: `snapnote` shows a `zenity` dialog — the user can accept the suggested folder, pick a different one from a list, create a new folder on the spot, or cancel.
4. **Write raw**: The file is saved into the chosen subfolder with `status: raw` frontmatter (and the folder recorded in the frontmatter for the formatter to keep).
5. **Detection**: The `snapnote-daemon` (a systemd service) uses `inotifywait -m -r` to watch the `snapnotes` directory recursively for new files with `status: raw`.
6. **Transformation**: Upon detection, the daemon calls `snapformat`, which sends the content to the AI engine using a high-precision "Study Guide" prompt.
7. **Output**: The raw note is overwritten with a structured version including:
   - YAML frontmatter.
   - Numbered core sections.
   - Comparison tables.
   - "Where" blocks for mathematical expansions.
   - Memory tricks and key points.
   - Proper LaTeX math rendering.

## Technical Implementation

### File Paths
- **Capture Script**: `~/projects/snapnote/snapnote` (symlinked from `~/.local/bin/snapnote`)
- **Classifier Script**: `~/projects/snapnote/snapclassify` (symlinked from `~/.local/bin/snapclassify`)
- **Classifier Prompt**: `~/projects/snapnote/classifier_prompt.txt`
- **Formatter Script**: `~/projects/snapnote/snapformat` (symlinked from `~/.local/bin/snapformat`)
- **Daemon Script**: `~/projects/snapnote/snapnote-daemon` (symlinked from `~/.local/bin/snapnote-daemon`)
- **Configuration**: `~/.config/snapnote/config.json`
- **Systemd Service**: `~/.config/systemd/user/snapnote-formatter.service`
- **Obsidian Vault**: `~/Work/personal_notes/snapnotes`

### Logic Highlights
- **Secure Config**: API keys and model settings are decoupled from the logic and stored in JSON.
- **Key Rotation**: The formatter (and classifier) iterate through multiple API keys to handle 429 rate limits.
- **JSON-in-JSON Parsing**: Both pipelines correctly extract the AI's output from within the API's JSON response structure. The classifier additionally enforces a closed list of folder names.
- **Folder Routing**: After capture, the classifier picks one of the existing `snapnotes/` subfolders (or `root`). The user confirms via `zenity`, can pick a different folder, or create a new one.
- **Obsidian URI**: Integrated `zenity` and `jq` to provide a prompt that opens the note directly in Obsidian via `obsidian://open`.

## Prompt Engineering (Current Version)
The system uses a "High-Precision Educational Architect" persona with strict negative constraints to prevent chatbot-style filler and enforces a la-structured layout (Concept $\rightarrow$ Expansion $\rightarrow$ Comparison $\rightarrow$ Memory Trick).

## Maintenance
- To update API keys: Edit `~/.config/snapnote/config.json`.
- To restart the daemon: `systemctl --user restart snapnote-formatter.service`.
- To check logs: `journalctl --user -u snapnote-formatter.service`.
