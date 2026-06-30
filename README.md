# snapnote

Clipboard → Obsidian "Atomic Note" pipeline, bound to **Alt+Y** on Hyprland.

```
Alt+Y
  │
  ▼
snapnote             captures wl-paste, writes raw .md
  │
  ▼
~/Work/personal_notes/snapnotes/   (status: raw)
  │
  │  inotifywait CLOSE_WRITE
  ▼
snapnote-daemon       systemd --user watcher
  │
  ▼
snapformat            POST → Ollama Cloud (gpt-oss:120b)
  │
  ▼
Same .md, overwritten  (status: atomic)
```

Three bash scripts, one systemd unit, one JSON config (the config holds API keys and lives outside this repo).

## Quick reference

| What | Path |
|---|---|
| Capture script (Alt+Y) | `snapnote` (symlinked from `~/.local/bin/snapnote`) |
| Watcher daemon | `snapnote-daemon` (run by `systemd/snapnote-formatter.service`) |
| AI classifier | `snapclassify` (uses `classifier_prompt.txt`) |
| AI formatter | `snapformat` |
| Real config / API keys | `~/.config/snapnote/config.json` (gitignored outside repo) |
| Config template | `config.example.json` |
| Output vault | `~/Work/personal_notes/snapnotes/` |
| Hyprland binding | `bind = ALT, Y, exec, ~/.local/bin/snapnote` in `~/.config/hypr/bindings.conf` |

## How it works

1. `snapnote` runs `wl-paste`, derives a filename from the first line of the clipboard (≤30 chars, alnum/space/`.`/`_`/`-`).
2. `snapclassify` sends the content to the Ollama API with a closed-list prompt of the existing `snapnotes/` subfolders. The AI returns one folder name (or `root`).
3. `snapnote` shows a `zenity` dialog: the user can accept the suggested folder, pick a different one, create a new folder on the spot, or cancel. Cancel → no file written.
4. The file is written into the chosen subfolder with `status: raw` frontmatter.
5. `snapnote-daemon` runs as a systemd user service. It uses `inotifywait -m -r -e close_write --include '\.md$'` on the vault (recursive so it sees subfolders) and, for every `.md` whose contents include `status: raw`, shells out to `snapformat`. The `status: raw` marker is the loop-breaker.
6. `snapformat` POSTs the raw content to the Ollama Cloud API with a "high-precision educational architect" prompt that demands a Study-Guide layout (numbered sections, `where` blocks for math, comparison tables, Key Points, Memory Trick, LaTeX). The model is told to return a JSON object `{title, content}`; `snapformat` peels both layers (the API envelope and the model's JSON) with `jq` and overwrites the same file with `status: atomic`.

## API key rotation

`config.json` contains a JSON array `api_keys`. `snapformat` iterates the array in order and uses the first key that returns HTTP 200 with parseable `title` and `content`. To rotate or add a key, edit the array — the script does not need to be touched. This pattern is the rate-limit (HTTP 429) workaround.

## Setup (fresh machine)

```bash
git clone <repo-url> ~/projects/snapnote
cd ~/projects/snapnote

# Restore the runtime symlinks
ln -sf "$(pwd)/snapnote"            ~/.local/bin/snapnote
ln -sf "$(pwd)/snapformat"          ~/.local/bin/snapformat
ln -sf "$(pwd)/snapnote-daemon"     ~/.local/bin/snapnote-daemon
ln -sf "$(pwd)/snapclassify"        ~/.local/bin/snapclassify
ln -sf "$(pwd)/systemd/snapnote-formatter.service" \
                                    ~/.config/systemd/user/snapnote-formatter.service
ln -sf "$(pwd)/docs/system_documentation.md"        \
                                    ~/.config/snapnote/system_documentation.md

# Create your real config from the template and fill in API keys
mkdir -p ~/.config/snapnote
cp config.example.json ~/.config/snapnote/config.json
$EDITOR ~/.config/snapnote/config.json

# Start the daemon
systemctl --user daemon-reload
systemctl --user enable --now snapnote-formatter.service
```

Add the Hyprland binding (one line in `~/.config/hypr/bindings.conf`):
```
bind = ALT, Y, exec, /home/<you>/.local/bin/snapnote
```

## Day-to-day commands

```bash
# Tail the daemon (best debug surface)
journalctl --user -u snapnote-formatter.service -f

# Restart after editing a script
systemctl --user restart snapnote-formatter.service

# Manually reformat a file (skips the daemon)
~/.local/bin/snapformat "Some Raw Note.md"

# Manually trigger a capture
echo "paste this" | wl-copy && ~/.local/bin/snapnote
```

## Required system tools

- `wl-clipboard` (`wl-paste`)
- `inotify-tools` (`inotifywait`)
- `jq`
- `curl`
- `libnotify` (`notify-send`)
- `zenity` (optional, for the open-in-Obsidian prompt)
- `xdg-open`
- An Ollama Cloud API key (or swap the URL/model in `config.json` for another OpenAI-compatible endpoint)

## Maintenance

- **Update API keys:** `~/.config/snapnote/config.json`
- **Tweak the prompt:** edit the `PROMPT="..."` block at the top of `snapformat` and `systemctl --user restart snapnote-formatter.service` is *not* required (the daemon doesn't cache the script body), but the in-flight `snapformat` call will still use the old version of the file until it finishes.
- **Change the layout rules:** the prompt and the `jq` extraction are coupled — see the note in `CLAUDE.md`.

## Secrets safety

`config.json` holds real Ollama Cloud API keys and lives at `~/.config/snapnote/config.json` (outside the repo). `config.example.json` is the placeholder template. Before every commit, verify no real keys leaked into the tracked tree:

```bash
cd ~/projects/snapnote
git diff --cached
# or, for the whole tree regardless of staging:
git grep -i 'ollama.*api' -- ':!README.md' ':!CLAUDE.md' ':!docs/*'   # the docs legitimately mention the API; just confirm the only matches are in those files
```

Then visually scan the diff for any hex-string of 32+ characters that could be a key. If something looks wrong, `git reset` the staging area and edit the file before re-adding.
