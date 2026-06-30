# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this project is

`snapnote` is a clipboard-to-Obsidian pipeline bound to **Alt+Y** on Hyprland. Pressing the key saves the current clipboard contents as a raw Markdown file in the user's Obsidian vault; a systemd daemon then rewrites the file in place as a structured "Atomic Note" using the Ollama Cloud API. The whole thing is three bash scripts, one systemd unit, and one JSON config (which holds secrets and lives outside the repo).

## Architecture

```
Hyprland (Alt+Y)
     │
     ▼
snapnote                 ── writes raw .md ──▶  ~/Work/personal_notes/snapnotes/<folder>/
                                              (status: raw)
                                                    ▲
                                                    │  (user-confirmed folder)
                                                    │
                                              snapclassify
                                              (Ollama API, closed-list prompt)
                                                    ▲
                                                    │
                                              snapnote reads wl-paste
                                                    │
                                                    │  inotifywait -r CLOSE_WRITE
                                                    ▼
                                              snapnote-daemon  (systemd --user)
                                                    │
                                                    ▼
                                              snapformat
                                                    │
                                                    ▼
                                          Ollama Cloud API  (gpt-oss:120b)
                                                    │
                                                    ▼
                                              Same .md, overwritten in place
                                              (status: atomic)
```

The pipeline is the whole product. There is no application code beyond these four scripts.

**Scripts (in repo root, all `bash`):**
- `snapnote` — synchronous capture. Reads `wl-paste`, derives a filename from the first non-blank line (≤30 chars, alnum/space/`.`/`_`/`-`). Calls `snapclassify` to suggest a subject folder, then shows a `zenity` dialog letting the user accept, pick a different folder from a list, create a new folder on the spot, or cancel. Writes the file with `status: raw` frontmatter into the chosen subfolder. Shows a `notify-send` toast, and optionally prompts `zenity` to open the note via the `obsidian://` URI scheme.
- `snapclassify` — stateless helper. Reads note text from stdin, sends a closed-list prompt to the same Ollama endpoint, prints one folder name (or `root`) on stdout. On any failure, prints `root` and exits 0 — it must never block capture. The prompt is in `classifier_prompt.txt` (separate file so it's easy to tune).
- `snapnote-daemon` — long-running watcher. `inotifywait -m -r -e close_write --include '\.md$'` on the vault directory (recursive so it sees subfolders). For each `.md` whose contents match `status: raw`, shells out to `snapformat` with the absolute path. The `status: raw` guard is the loop-breaker — the atomic write is what allows this script to ignore its own output.
- `snapformat` — AI transformer. POSTs the raw content to the Ollama chat API with a long "high-precision educational architect" prompt that demands a specific Study-Guide layout (numbered sections, `where` blocks, comparison tables, Key Points, Memory Trick, LaTeX). Expects the model to reply with a JSON object `{title, content}`. Overwrites the same file with new frontmatter (`status: atomic`).

**External wiring (paths the scripts assume):**
- `~/.local/bin/snapnote`, `~/.local/bin/snapformat`, `~/.local/bin/snapnote-daemon`, `~/.local/bin/snapclassify` — symlinks into this repo. Hyprland's `bind = ALT, Y, exec, …` calls `~/.local/bin/snapnote`.
- `~/.config/systemd/user/snapnote-formatter.service` — symlink into `systemd/snapnote-formatter.service` here. The `ExecStart` line still hardcodes the `~/.local/bin/snapnote-daemon` path, so the symlink chain is what keeps it working.
- `~/.config/snapnote/config.json` — real file with API keys. **Never edit anything in the repo to point at it differently; the script reads from this exact path.**
- `~/Work/personal_notes/snapnotes/` — the Obsidian vault output directory. Hardcoded as `VAULT_FOLDER`/`SNAPNOTES_DIR` in two scripts.

## API key rotation

`config.json` has a JSON array `api_keys`. `snapformat` iterates the array in order and uses the first key that returns HTTP 200 with parseable `title` + `content`. This is the 429-rate-limit workaround — keys are rotated by editing the array, not the script.

## Conventions

- Scripts are bash, not POSIX sh. `[[ … ]]`, `mapfile`, `local`-ish patterns, etc. are fine.
- File status is the synchronization contract: `status: raw` ⇒ input, `status: atomic` ⇒ done. The daemon uses this to avoid infinite loops; do not add other trigger signals without re-thinking that contract.
- The Ollama response is wrapped in the API's JSON envelope (`.message.content`), and the model is told to return *another* JSON object inside that string. `snapformat` peels both layers with `jq`. If you change the prompt's output format, the extraction lines (`jq -r '.message.content'`, then `jq -r '.title // empty'`) need to change in lockstep.

## Common commands

There is no build, no test suite, and no linter — this is a bash pipeline. The operations you actually need:

```bash
# Tail the daemon (the most useful debug surface)
journalctl --user -u snapnote-formatter.service -f

# Restart after editing any of the three scripts
systemctl --user restart snapnote-formatter.service

# Manually reformat a file (skips the daemon, calls Ollama directly)
~/.local/bin/snapformat "Some Raw Note.md"

# Manually trigger a capture from the current clipboard
echo "paste this" | wl-copy && ~/.local/bin/snapnote

# Confirm the symlink chain after a fresh clone or move
ls -la ~/.local/bin/snapnote ~/.local/bin/snapformat ~/.local/bin/snapnote-daemon \
       ~/.config/systemd/user/snapnote-formatter.service
```

## Secrets safety

`~/.config/snapnote/config.json` contains real Ollama Cloud API keys and is **outside the repo**. `config.example.json` is the template that *is* tracked. Before any commit that touches config, run the secrets check described in the [Secrets safety](#secrets-safety) section at the bottom of `README.md` — it will print nothing if clean.

## Things that are deliberately not in this repo

- `~/.config/snapnote/config.json` — real keys, no symlink
- `~/Work/personal_notes/snapnotes/` — generated notes, no symlink
- The Hyprland binding line itself (`~/.config/hypr/bindings.conf`) — that file is system-wide, edited in place
