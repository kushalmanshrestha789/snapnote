# Future feature ideas for `snapnote`

A back-pocket brainstorm for the snapnote pipeline. Each idea is sized, ranked, and grouped by theme so it's easy to pick the next one (or three) to build. The "effort" and "impact" labels are relative to a single working evening, not enterprise timelines.

> Status key: 🟢 low effort · 🟡 medium effort · 🔴 high effort
> Impact key: ⭐ nice-to-have · ⭐⭐ solid value · ⭐⭐⭐ transformative

---

## How to use this doc

1. Skim the **Quick-pick** section if you want a ranked short list.
2. Read the **Themed clusters** if you want to build a coherent feature set.
3. Each idea is structured the same way: **What it is · Why it matters · How it would work · Trade-offs**.

The doc is intentionally exhaustive — some of these will turn out to be bad ideas in practice. The point is to have them written down before the next "what should I build next?" moment, so you can pick from a menu instead of starting from scratch.

---

## Quick-pick (top 7 by impact-to-effort)

These are the ones I'd actually build. The rest are interesting but lower-priority.

| # | Idea | Effort | Impact |
|---|---|---|---|
| 2 | Reclassify existing notes into the right folders | 🟢 | ⭐⭐ ✅ DONE |
| 3 | Wiki-link related atomic notes via ripgrep | 🟡 | ⭐⭐⭐ |
| 15 | "Teach it back" self-quiz mode | 🟡 | ⭐⭐⭐ |
| 9 | Generate Anki cards from atomic notes | 🟢 | ⭐⭐⭐ |
| 11 | Voice memo → atomic note (whisper-cpp) | 🟡 | ⭐⭐⭐ |
| 20 | Session start/end rituals | 🟢 | ⭐⭐ |
| 13 | Contradiction detector across notes | 🟢 | ⭐⭐ |

A natural MVP+1 sequence: **#2 → #9 → #15 → #20** (#2 ✅ DONE). That turns snapnote from "a note pipeline" into "a study OS" without writing a lot of code.

---

## Themed clusters

### A. Capture surface (how notes get in)

> Goal: make capturing frictionless across every modality and moment.

#### 1. Multi-source capture modes ⭐⭐ · 🟡

**What:** Add parallel keybindings that capture from different sources, not just the clipboard text.
- **Alt+Shift+Y** → capture the active window text (via `wl-paste` of a selection, or `grim` + `tesseract` for screenshot → OCR)
- **Alt+Ctrl+Y** → capture the clipboard image (`wl-paste --type image`) — save to `snapnotes/_images/` and link from the note
- **Alt+U** → capture last N lines of terminal scrollback (tmux/kitty buffer paste)

**Why:** a text-only capture is leaving ~80% of the value on the table for a study pipeline. Image→OCR is already half-built (`tesseract` is installed).

**How:** factor `snapnote` into a `snapnote-core` library that takes a content string and a source tag; the three new keybindings are thin wrappers that produce the string.

**Trade-offs:** image capture has a real cost in disk space and `tesseract` accuracy on handwritten/equation content. The OCR step should be optional and run async — the raw image goes to the vault immediately, and the OCR'd text is appended when ready.

#### 11. Voice memo → atomic note ⭐⭐⭐ · 🟡

**What:** **Alt+V** records audio until you press Enter or hit a 60s cap, pipes through `whisper-cpp`, then feeds the transcript through the existing `snapnote` pipeline.

**Why:** voice capture is the *fastest* capture mode. Walking, in lecture, in the shower — the keyboard isn't available. `whisper-cpp` is one `pacman -S` away, and `pw-record` is already on the system.

**How:** a new `snapnote-voice` script: `pw-record --target=alsa_input...` → `whisper-cpp -m ~/.local/share/whisper/ggml-base.en.bin -f /tmp/rec.wav` → feed transcript to `snapnote` via the same stdin path the core uses.

**Trade-offs:** model download (~150MB for `base.en`, ~1.5GB for `large-v3`). Accuracy on technical terms (math, code) is mediocre without a custom vocabulary. Worth it for the capture moment, even at 85% accuracy.

#### 12. Phone screenshot → atomic note ⭐⭐ · 🟡

**What:** if KDE Connect (or syncthing) is configured, phone screenshots auto-land in `~/Pictures/Phone/`. A `snapnote-watcher` runs OCR on new screenshots, classifies, formats, and embeds the image via `![[phone-2026-06-30-180532.png]]`.

**Why:** the phone has more moments worth capturing than the desktop. A study pipeline that lives only on the desktop catches ~30% of moments.

**How:** a new `snapnote-phone-watcher` daemon, similar to `snapnote-daemon` but watching `~/Pictures/Phone/` and using `tesseract` instead of `wl-paste`.

**Trade-offs:** the pipeline becomes four concurrent daemons (existing three + phone). Each one needs its own systemd unit. Maybe a single multi-watcher that handles image, audio, and text from different sources would scale better.

#### 6. Visual capture (screenshot → atomic note) ⭐⭐ · 🟡

**What:** **Alt+S** triggers `grim -g "$(slurp)"` to capture a region, then OCRs, then runs through the existing pipeline.

**Why:** lecture slides, diagrams, equations on screen. A study pipeline that doesn't handle images is incomplete.

**How:** a thin wrapper around the multi-source capture idea, specialized for screenshots. The slurp + grim combo is already standard in Hyprland setups.

**Trade-offs:** same OCR accuracy concerns as #11. The image is the *primary* artifact for visual notes — the OCR'd text is a fallback search index, not the canonical content.

---

### B. Recall & review (how notes get used)

> Goal: notes without review are a graveyard. These features turn the vault into a study surface.

#### 15. "Teach it back" self-quiz mode ⭐⭐⭐ · 🟡

**What:** **Alt+Shift+T** picks a random atomic note, hides the body, shows only the title. The user types their explanation. The original + their explanation get sent to the model: *"Compare the user's explanation to the canonical answer. Score 1–10 and identify specific gaps."*

Saves results to `~/Work/personal_notes/snapnotes/_quizzed/`.

**Why:** **active recall beats re-reading by 3–4x in retention studies.** This is the *actual study workflow*. The atomic notes are inputs to study; this is study.

**How:** a new `snapnote-quiz` script. Uses the same `~/.config/snapnote/config.json`. The prompt is structured: it returns a JSON object `{score, gaps: [...]}` so the result is parseable. Aggregated scores per note show progress over time.

**Trade-offs:** the model has to read both the original note and the user's answer — token cost is non-trivial. Could be optimized by only sending the section headers + a summary for the original, not the full body.

#### 9. Spaced-repetition card generation ⭐⭐⭐ · 🟢

**What:** `snapnote-cards <file-or-folder>` reads atomic notes, prompts the model: *"Extract 5–10 atomic Q&A pairs from this note in TSV: `front\tback\ttags`"*, appends to `~/Work/personal_notes/snapnotes/.cards.tsv`. A nightly cron imports into Anki.

**Why:** Anki is the gold standard for active recall. The atomic notes are *already* structured for this — they're literally one Q&A extraction away from being a deck.

**How:** a thin script that uses the existing model + a card-specific prompt. Anki's import is a TSV file, no API needed.

**Trade-offs:** quality control — bad cards are worse than no cards. The prompt should require the model to skip concepts that are too vague to be good cards (e.g. "list everything in section 3" is not a flashcard).

#### 4. Daily "study session" digest ⭐⭐ · 🟢

**What:** a daily systemd timer reads all notes modified today, sends to the model: *"Find the 5 most important concepts across these notes, write a 1-page summary and a 5-question self-quiz"*, saves to `~/Work/personal_notes/snapnotes/_daily/YYYY-MM-DD.md`.

**Why:** the *practice* layer. The atomic notes are raw material; the daily digest is the practice.

**How:** a new `snapnote-digest` script + a systemd timer (`snapnote-digest.timer` running at, say, 9pm daily).

**Trade-offs:** daily digests are noisy if the day was light. Could be made conditional on "≥3 notes modified today".

#### 10. "Last week vs. this week" diff ⭐⭐ · 🟢

**What:** **Alt+Shift+W** looks at notes modified in the last 7 days, sends to the model: *"Compare what I learned this week vs. existing notes. Flag any new concepts that contradict or refine existing understanding."*

Saves to `~/Work/personal_notes/snapnotes/_diffs/YYYY-WNN.md`.

**Why:** catches the "I forgot I already knew this" problem. Surfaces contradictions you'd never notice by hand.

**How:** a small script that uses `find -mtime -7` to gather the notes and a focused prompt.

**Trade-offs:** the diff is a *summary* of the model's reading, not a literal diff. The wording "refines" vs. "contradicts" is subjective. Worth accepting some noise for the signal.

#### 20. Session start / end rituals ⭐⭐ · 🟢

**What:** two keybinds.
- **Alt+Shift+0** (start) — reads the last N notes, generates a "today's review queue": 3 notes to revisit, 1 to expand, 1 to quiz on
- **Alt+Shift+9** (end) — summarizes what you captured today, suggests tags, shows the new "topic count" in the wayback

**Why:** the ritual is what makes the system *used*, not just populated. Two keybinds; huge mindset shift.

**How:** two scripts that read the recent vault state and call the model with a "morning briefing" / "evening review" prompt.

**Trade-offs:** the start ritual needs to be fast (<2s) or it won't be used. End ritual can be slower since it's offline.

#### 16. "Show me where I learned this" trace ⭐ · 🟢

**What:** `snapnote-trace <concept>` does `rg` across the vault and shows every note that mentions the concept, with surrounding paragraph + a timeline of when you first encountered it.

**Why:** instant value, almost no code. Also useful for exam prep — "have I seen this recently?".

**How:** a one-liner around `rg` with date-sorted output and a small `awk` for context windows.

**Trade-offs:** the model could also do this with a "summarize the learning trajectory" prompt, but `rg` is instant and free. Use the model for the *summary*, `rg` for the *search*.

---

### C. Vault hygiene (keeping the knowledge base clean)

> Goal: a knowledge base that doesn't rot.

#### 2. Backfill / re-classify existing notes ⭐⭐ · 🟢 ✅ DONE

**What:** `snapnote-reclassify` walks the vault, picks every file with `status: atomic` or `status: raw`, calls `snapclassify` (already built!), and if the suggested folder differs from the current location, prompts *Move X → Y?* and moves the file in one step.

**Why:** instant cleanup of the existing mess (the "I see you are in a mischievous.md" and "The Kleene star" at root are obvious misroutes). Uses infrastructure you already have. 30-line script.

**How:** `find` + `for` loop + `snapclassify` + `zenity --question` per move.

**Trade-offs:** should be a one-shot command, not a daemon. Run it once after install, then optionally on demand.

#### 3. Wiki-style link generation between related notes ⭐⭐⭐ · 🟡

**What:** after `snapformat` writes an atomic note, `rg` the new concepts across the vault (filenames and H1 headings), and for each match append `[[Related: <other-note-title>]]` to a `## Related` section.

**Why:** Obsidian's killer feature is the link graph. Without links, atomic notes are just a pile of files. This makes the graph actually work.

**How:** post-format hook. The model already extracts a title — the script can extract *concepts* by the same `rg` approach, no extra AI call needed.

**Trade-offs:** too many links clutter notes. Threshold: only link notes that share ≥2 concepts, or have ≥1 concept in the title.

#### 13. Atomic-note contradiction detector ⭐⭐ · 🟢

**What:** after writing a new atomic note, `rg` the new concepts across the vault. For each match with substantial overlap, append a `## Possibly conflicts with` section. The model decides if it's a real conflict or just topical overlap.

**Why:** knowledge bases rot silently. A contradiction detector is a small ask of the model and prevents long-term drift.

**How:** post-format hook that calls the model with: *"Given this new note and these existing notes that mention the same concepts, identify any contradictions or refinements."*

**Trade-offs:** the model might over-flag trivial overlap. A scoring threshold (only flag if confidence >0.7) helps.

#### 5. Conflict-aware renames ⭐ · 🟢

**What:** the current filename logic is `head -n 1 | tr -dc alnum | cut -c 1-30`. Two clips starting with the same first 30 chars silently overwrite each other. Fix: check if the file exists; if so, append ` (2)`, ` (3)`, etc.

**Why:** silent data loss is the worst kind. Cheap to prevent.

**How:** 5-line patch to `snapnote`. The classifier step would also benefit from a timestamp suffix on the title.

**Trade-offs:** none. This is a clear win.

---

### D. Intelligence (making the AI smarter / more reliable)

> Goal: the AI should learn from your patterns and degrade gracefully.

#### 7. Smart folder inference from history ⭐⭐ · 🟡

**What:** augment the `snapclassify` prompt with a "subject distribution from last 30 days" header. So the model knows "you've been studying DSA heavily, so DSA is more likely than DBMS for ambiguous notes."

**Why:** better classification for borderline content with no extra API call. The summary stats are a local computation.

**How:** `find -mtime -30 ...` + `sort | uniq -c` to count per-folder notes, then prepend to the prompt.

**Trade-offs:** the model may overweight recent topics too much. A small cap (max weight = 2x the most common) prevents this.

#### 14. Local-only model fallback ⭐⭐ · 🟡

**What:** if all 4 API keys return non-200, try a local `ollama serve` model (e.g. `llama3.2:3b` or `qwen2.5:7b`) at `http://localhost:11434`. A config flag `local_fallback: true` controls this.

**Why:** a pipeline that fails silently is broken. A pipeline that degrades to "weaker but works" is robust.

**How:** wrap the existing `for KEY` loop with a `for BACKEND` loop after it. Each backend has its own key-rotation logic.

**Trade-offs:** the local model is much weaker. Quality of formatting will drop noticeably. Better than nothing during a quota outage, but the user should know (`notify-send "Snapnote: using local fallback (lower quality)"`).

#### 8. Pomodoro / capture attribution ⭐ · 🟢

**What:** add frontmatter to every capture:
```yaml
captured_at: 2026-06-30 18:05
day_of_week: Tuesday
session_id: morning-deep-work
```

If you integrate a pomodoro timer, you can filter by session — "show me everything I learned during morning deep work this week".

**Why:** cheap to add, surprisingly useful for retrospective.

**How:** a small env-var-based session_id that's set by a `snapnote-session start` command and unset by `snapnote-session stop`. The frontmatter is added at write time.

**Trade-offs:** the session_id is opt-in. If you don't start a session, the field is absent (not "none"). The pomodoro integration is a separate project.

---

### E. Reading & search (the missing read-side)

> Goal: capture is half the loop. Reading is the other half.

#### 19. "AI-deduct" mode: search before capture ⭐⭐ · 🟢

**What:** **Alt+Q** types (or speaks) a query, e.g. "what did I learn about B+ trees?" — the model searches the vault, summarizes the relevant notes, and offers to write a *new* note that synthesizes them.

**Why:** a poor-man's RAG over your own notes. No vector DB needed — `rg` + Ollama is enough. Notes without retrieval are a write-only graveyard.

**How:** `rg '<query>'` over the vault, gather the top 5–10 most relevant snippets (or H1 matches), send to the model with: *"Synthesize these notes on '<query>' into a single summary note."*

**Trade-offs:** `rg` is keyword-based, not semantic. A query like "what was the thing about memory" won't find "RAM allocation". A future enhancement would be embedding-based retrieval, but that's a much bigger project.

#### 16. Trace (covered above in Section B)

#### 17. Hot-reload config without restarting the daemon ⭐ · 🟢

**What:** the daemon reads the config once. If you rotate API keys, you have to `systemctl --user restart snapnote-formatter.service`. Fix: re-read `config.json` on every format call (it's small).

**Why:** small QoL, but you *will* hit it.

**How:** remove the read-once optimization. The file is <1KB; the read cost is negligible.

**Trade-offs:** none. Strictly better.

---

## Out of scope (recorded for completeness)

These are ideas that *sound* good but probably aren't worth building for this project:

- **Vector embeddings / RAG with a real vector DB** — too much infrastructure for a single-user note system. `rg` covers 80% of the value.
- **Mobile app** — KDE Connect / syncthing + the phone-watcher daemon (#12) is the lightweight version. A native app is a different product.
- **Multi-user / shared vault** — this is a personal tool. The Obsidian sync layer handles sharing if needed.
- **PDF export** — `pandoc` isn't installed and the use case is unclear. The Obsidian-side "Export to PDF" plugin is good enough.
- **Custom fine-tuned model** — `gpt-oss:120b` is already strong enough; a fine-tune is months of work for marginal gains.
- **Real-time collaborative capture** — beyond scope for a single-user pipeline.

---

## Suggested build order

If you want a coherent MVP+1 path that turns snapnote from "a note pipeline" into "a study OS", the natural sequence is:

1. **#2 reclassify** (1 evening) — instant cleanup, proves the classifier ✅ DONE
2. **#9 Anki cards** (1 evening) — closes the loop: notes → recall
3. **#15 teach-it-back** (1–2 evenings) — the *actual* study workflow
4. **#20 session rituals** (1 evening) — makes the system *habit-forming*
5. **#11 voice capture** (2 evenings) — fills the biggest capture gap
6. **#3 wiki-links** (2 evenings) — makes the graph work
7. **#13 contradiction detector** (1 evening) — keeps the vault from rotting

After that, snapnote is genuinely a study OS. The remaining ideas (multi-source capture, phone capture, dedup, etc.) are quality-of-life extensions on top of a working core.
