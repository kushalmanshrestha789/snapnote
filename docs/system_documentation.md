# Snapnote System Documentation

## Overview
Snapnote is an automated pipeline that captures clipboard content and transforms it into professional, structured "Atomic Notes" (Study Guides) for Obsidian.

## Workflow
1. **Capture (`Alt + Y`)**: Triggered by the `snapnote` script. It captures the current clipboard content and saves it as a raw Markdown file in the Obsidian vault.
2. **Detection**: The `snapnote-daemon` (a systemd service) monitors the `snapnotes` directory for new files with `status: raw`.
3. **Transformation**: Upon detection, the daemon calls `snapformat`, which sends the content to an AI engine (Ollama Cloud API) using a high-precision "Study Guide" prompt.
4. **Output**: The raw note is overwritten with a structured version including:
   - YAML frontmatter.
   - Numbered core sections.
   - Comparison tables.
   - "Where" blocks for mathematical expansions.
   - Memory tricks and key points.
   - Proper LaTeX math rendering.

## Technical Implementation

### File Paths
- **Capture Script**: `/home/cipher/.local/bin/snapnote`
- **Formatter Script**: `/home/cipher/.local/bin/snapformat`
- **Daemon Script**: `/home/cipher/.local/bin/snapnote-daemon`
- **Configuration**: `/home/cipher/.config/snapnote/config.json`
- **Systemd Service**: `/home/cipher/.config/systemd/user/snapnote-formatter.service`
- **Obsidian Vault**: `/home/cipher/Work/personal_notes/snapnotes`

### Logic Highlights
- **Secure Config**: API keys and model settings are decoupled from the logic and stored in JSON.
- **Key Rotation**: The formatter iterates through multiple API keys to handle 429 rate limits.
- **JSON-in-JSON Parsing**: The system correctly extracts the AI's markdown output from within the API's JSON response structure.
- **Obsidian URI**: Integrated `zenity` and `jq` to provide a prompt that opens the note directly in Obsidian via `obsidian://open`.

## Prompt Engineering (Current Version)
The system uses a "High-Precision Educational Architect" persona with strict negative constraints to prevent chatbot-style filler and enforces a la-structured layout (Concept $\rightarrow$ Expansion $\rightarrow$ Comparison $\rightarrow$ Memory Trick).

## Maintenance
- To update API keys: Edit `~/.config/snapnote/config.json`.
- To restart the daemon: `systemctl --user restart snapnote-formatter.service`.
- To check logs: `journalctl --user -u snapnote-formatter.service`.
