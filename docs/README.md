# Documentation index

`snapnote` is a clipboard-to-Obsidian pipeline that ships on two platforms. This index points at the docs that cover each platform and each cross-cutting topic.

## Per-platform

- **[system_documentation.md](system_documentation.md)** — Linux / Hyprland implementation deep-dive. Bash scripts, `wl-paste` / `wl-copy`, `inotifywait`, `zenity` four-button dialog, systemd user unit, Obsidian `obsidian://` URI scheme, classification prompt tuning. The wiring itself is created by [`../install.sh`](../install.sh) at the repo root.
- **[../windows/docs/windows-port-notes.md](../windows/docs/windows-port-notes.md)** — Windows 10/11 implementation deep-dive. PowerShell + AutoHotkey v2, WinForms custom folder picker, `FileSystemWatcher` defenses, Task Scheduler vs NSSM, BurntToast fallback, AHK `#UseHook` rationale. The wiring itself is created by [`../windows/install.ps1`](../windows/install.ps1).

## Cross-platform

- **[future_features.md](future_features.md)** — 20 prioritized feature ideas, with a suggested build order. Read this before adding anything new; the rule is feature parity — a new behavior must be added to both platforms, not one.

## Where to start

- **I just want to use it** → [../README.md](../README.md) (top-level, dual-platform overview) → pick your platform → follow its install guide.
- **I want to understand the design** → start with the platform doc for your OS, then read the future features doc to see where the project is heading.
- **I'm going to add a feature** → read the platform-specific doc for the platform you'll edit first, then the other platform's CLAUDE.md to see what the parallel implementation needs. Both platforms must change in the same release.
