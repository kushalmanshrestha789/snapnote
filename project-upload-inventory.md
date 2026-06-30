# Project Upload Inventory (snapshot 2026-06-30)

Scanned `/home/cipher` (full home dir). Each entry is a top-level project (or
project root) that could plausibly be pushed to GitHub. Recommendation column
ranks by "is this worth uploading?" — `A` is "clean, original work, push soon",
`B` is "needs cleanup but worth it", `C` is "skip or local-only", `D` is "don't
push (vendor, secrets, or already on a different remote)".

## Strong candidates (worth pushing to `kushalmanshrestha789`)

| # | Path | Size | Git? | Remote | README | LICENSE | Notes | Rec. |
|---|---|---|---|---|---|---|---|---|
| 1 | `~/projects/llama-chat-gui` | 224K | yes | none | yes | no | Local GUI. Clean repo, no remote yet. | **A** |
| 2 | `~/projects/omarchy-tts-gui` | 16K | no | — | no | no | Tiny — possibly a stub. Worth peeking. | B |
| 3 | `~/Work/rin-guardian` | 324M | no | — | yes | no | Has README but 324M is suspicious — likely includes `node_modules` / model files. Needs a real scrub. | B |
| 4 | `~/Rin/guardian` | 281M | no | — | yes | no | Looks like a sibling of `Work/rin-guardian`. Same concern: 281M and no `.gitignore`. | B |
| 5 | `~/portfolio/kushalmanshrestha789.github.io` | 291M | yes | `kushalmanshrestha789/kushalmanshrestha789.github.io` | yes | no | **Already on GitHub.** Confirm what's uncommitted, push those. | A (sync) |
| 6 | `~/Rin/` (root) | 284M | no | — | partial (scattered `.md` notes) | no | A grab-bag: design docs, roadmaps, ideas, plus a `Rin/package.json` and `Rin/guardian/`. Almost certainly not safe to push as-is — likely contains session notes, prompts, secrets. | **D** (mine for sub-projects) |
| 7 | `~/Work/personal_notes/` | (large) | no | — | n/a | n/a | The Obsidian vault — `notes/snapnotes/` etc. **Never push** (personal data). | D |
| 8 | `~/clawd/` | 237M | yes | none | no | no | Has `.git` but no remote. Looks like a workspace / agent harness. Need to confirm what's in it. | B |
| 9 | `~/rin-assistant/` | 430M | yes | none | no | no | `.git` exists, no remote. Largest local repo. Probably agent / assistant data. | B |
| 10 | `~/projects/GourmetGrove-main` | 51M | no | — | yes | no | `-main` suffix = clone of someone else's repo. Confirm upstream before pushing. | C/D |
| 11 | `~/projects/Library-Management-System-main` | 120K | no | — | yes | no | Same — `-main` suffix, likely an academic clone. | C/D |
| 12 | `~/projects/Nested_tictactoe-main` | 124K | no | — | yes | no | Same — `-main` suffix, likely a clone. | C/D |
| 13 | `~/Frappe/` (the umbrella) | 467M | no | — | no | no | `my-bench/apps/frappe` is a git submodule pointing at the **upstream** `frappe/frappe` repo. The rest (`fresh-start`, `interviewer-bench`, `my-bench`) is local bench. | D (upstream) / B (local bench) |
| 14 | `~/Frappe/my-bench` | 467M | no | — | no | no | Local Frappe bench. `apps/frappe` is a submodule of the upstream repo. The `my-bench` *outer* dir is local work. | B (if cleaned) |
| 15 | `~/Frappe/fresh-start` | 4K | no | — | no | no | Empty / near-empty. | C |
| 16 | `~/Frappe/interviewer-bench` | 0 | no | — | no | no | Empty. | C |
| 17 | `~/Work/rin-harness-claude` | 96K | no | — | no | no | Small harness, same family as `Downloads/rin-harness`. | B |
| 18 | `~/Downloads/rin-harness` | 96K | no | — | no | no | Same as above. Possibly a duplicate / older version. | B |
| 19 | `~/mcp-gateway/` | 465M | yes | `docker/mcp-gateway` | yes | yes | **Already on GitHub** (Docker's repo). Local clone. | D (don't push — vendor) |
| 20 | `~/omarchy/` | 167M | yes | `basecamp/omarchy` | yes | yes | **Already on GitHub.** Local clone. | D (don't push — vendor) |
| 21 | `~/CrossMacro/` | 70M | yes | `alper-han/CrossMacro` | yes | yes | **Already on GitHub** (someone else's). Local clone. | D (don't push — vendor) |
| 22 | `~/.hermes/hermes-agent/` | 1.5G | yes | `NousResearch/hermes-agent` | yes | yes | **Already on GitHub** (Nous Research). Local clone. | D (don't push — vendor) |
| 23 | `~/projects/snapnote` | (small) | yes | `kushalmanshrestha789/snapnote` | yes | yes | **Already on GitHub.** v0.1.0 tagged, release pending. | A (release) |
| 24 | `~/projects/snapnote-windows` | (small) | yes | none | yes | yes | Stale local copy of the Windows port. **Vendor in was already done** — see [[snapnote-v0.1.0]]. | D (delete or archive) |

## Items that should NOT be pushed (secrets / personal / vendor)

- `~/Work/personal_notes/` — the entire Obsidian vault. Contains personal notes, study material, possibly API keys in `~/.config/snapnote/`.
- `~/.config/`, `~/.local/`, `~/.cache/` — application state, cache, secrets. Never push.
- `~/.npm-global/`, `~/.cargo/`, `~/.dotnet/`, `~/.gradle/`, `~/.wine/`, `~/.steam/`, `~/.kodi/` — tool caches.
- Any directory with `node_modules/`, `target/`, `dist/`, `build/`, `__pycache__/`, `.venv/`, `vendor/` at the project root — these belong in `.gitignore`.
- `~/omarchy/`, `~/mcp-gateway/`, `~/CrossMacro/`, `~/.hermes/hermes-agent/` — vendored clones, already on GitHub under someone else's account.

## Recommended next actions

In order of value-to-effort:

1. **Finish the snapnote v0.1.0 release** — one `gh release create` command, see [[snapnote-release-workflow]]. ~1 min.
2. **`projects/llama-chat-gui`** — clean, original, no remote. Initialize on GitHub, push. ~10 min including a README pass and LICENSE.
3. **`projects/omarchy-tts-gui`** — inspect first (16K is tiny — might be a stub or might be a complete tiny tool). 5 min.
4. **`portfolio/kushalmanshrestha789.github.io`** — see what `git status` shows. Push any uncommitted work. ~5 min.
5. **`Work/rin-guardian` / `Rin/guardian`** — figure out which is canonical, add a proper `.gitignore` (likely `node_modules`, `*.gguf`, etc.), push. ~30 min each.
6. **`clawd/`** and **`rin-assistant/`** — same: confirm content, add `.gitignore`, push. ~30 min each.
7. **`projects/GourmetGrove-main` etc.** — confirm these are academic clones with `-main` suffix. If so, link to upstream and skip. If they're your own work that you downloaded, push. ~10 min to confirm.
8. **`Frappe/my-bench`** — only push the *outer* bench config, never the `apps/frappe` submodule (it's a vendor clone of the upstream `frappe/frappe` repo). ~30 min including submodule setup.

## Blockers

- **GitHub account split** ([[github-account-split]]): `gh` CLI is on `cipherous000-sys`, not `kushalmanshrestha789`. For any action that creates a remote repo (`gh repo create`, `gh release create`), the user must either (a) add `cipherous000-sys` as a collaborator on `kushalmanshrestha789`, (b) re-auth `gh` with the owner's PAT, or (c) run the commands from a terminal where `gh` is on the right account.
- **No `.gitignore` in several candidates** — the 200-400M sizes on `Rin/`, `Work/rin-guardian`, `clawd/`, `rin-assistant/`, `Frappe/my-bench`, `portfolio/...`, `mcp-gateway/`, `omarchy/`, `CrossMacro/`, `hermes-agent/` are mostly `node_modules` / vendored deps. Push any of these and you'll publish hundreds of MB of someone else's code. Add a real `.gitignore` first.
