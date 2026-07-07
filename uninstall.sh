#!/usr/bin/env bash
# uninstall.sh — reverse of install.sh.
# Stops the service, removes the wiring, never touches the user's config or vault.
# Run from a clone of the repo:  ./uninstall.sh

set -euo pipefail

# Best-effort mode: every destructive op is guarded so the script cleans up as
# much as it can even if a piece of state is already missing.
trap 'true' ERR

REPO="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
BIN_DIR="$HOME/.local/bin"
CONFIG_DIR="$HOME/.config/snapnote"
SYSTEMD_DIR="$HOME/.config/systemd/user"
UNIT_FILE="$SYSTEMD_DIR/snapnote-formatter.service"
VAULT_DIR="$HOME/Work/personal_notes/snapnotes"

# Color helpers
if [ -t 1 ]; then
    C_GREEN=$'\033[0;32m'
    C_YELLOW=$'\033[0;33m'
    C_GRAY=$'\033[0;90m'
    C_CYAN=$'\033[0;36m'
    C_RED=$'\033[0;31m'
    C_RESET=$'\033[0m'
else
    C_GREEN=""; C_YELLOW=""; C_GRAY=""; C_CYAN=""; C_RED=""; C_RESET=""
fi

ok()    { printf "%s%s%s\n" "$C_GREEN"  "$*" "$C_RESET"; }
warn()  { printf "%s%s%s\n" "$C_YELLOW" "$*" "$C_RESET"; }
dim()   { printf "%s%s%s\n" "$C_GRAY"   "$*" "$C_RESET"; }
fail()  { printf "%s%s%s\n" "$C_RED"    "$*" "$C_RESET" >&2; }
banner(){ printf "\n%s=== %s ===%s\n" "$C_CYAN" "$*" "$C_RESET"; }

banner "snapnote uninstaller"

# ---- Step 1: stop and disable the service ----
banner "1/4 — stop and disable systemd user service"
if command -v systemctl >/dev/null 2>&1; then
    if systemctl --user disable --now snapnote-formatter.service 2>/dev/null; then
        ok "  stopped + disabled snapnote-formatter.service"
    else
        dim "  service was not registered (already gone)"
    fi
else
    warn "  systemctl not available — skipping service teardown"
fi

# ---- Step 2: remove the rendered systemd unit + daemon-reload ----
banner "2/4 — remove rendered systemd unit"
if [ -L "$UNIT_FILE" ] || [ -f "$UNIT_FILE" ]; then
    rm -f "$UNIT_FILE"
    ok "  removed $UNIT_FILE"
else
    dim "  $UNIT_FILE not present"
fi
if command -v systemctl >/dev/null 2>&1; then
    systemctl --user daemon-reload 2>/dev/null || true
    systemctl --user reset-failed snapnote-formatter.service 2>/dev/null || true
    dim "  daemon-reload + reset-failed done"
fi

# ---- Step 3: remove the ~/.local/bin symlinks (only if they point into $REPO) ----
banner "3/4 — remove ~/.local/bin symlinks"
LINK_NAMES=(snapnote snapclassify snapformat snapnote-daemon snapnote-cards snapnote-cards-ui snapnote-quiz snapnote-voice snaplink snapnote-dashboard classifier_prompt.txt)
for name in "${LINK_NAMES[@]}"; do
    link="$BIN_DIR/$name"
    if [ -L "$link" ]; then
        target="$(readlink -f "$link")"
        if [[ "$target" == "$REPO"/* ]]; then
            rm -f "$link"
            ok "  removed $link"
        else
            warn "  left in place: $link -> $target (not a snapnote symlink)"
        fi
    elif [ -e "$link" ]; then
        warn "  left in place: $link (regular file — refusing to clobber)"
    else
        dim "  $link not present"
    fi
done

# ---- Step 4: print preserved-files block + manual steps + optional empty-dir cleanup ----
banner "4/4 — preserved state and manual steps"
ok "Preserved (not touched by this script):"
printf "  - Config:  %s\n" "$CONFIG_DIR/config.json"
printf "  - Vault:   %s/\n" "$VAULT_DIR"
printf "\n"
warn "Manual step:"
printf "  Remove the snapnote %s line from ~/.config/hypr/bindings.conf\n" \
    "bind = ALT, Y, exec, ..."
printf "  (search for: bind = ALT, Y, exec,)\n"
printf "\n"

# Optional: clean up empty parent dirs
read -rp "Also remove the empty parent dirs ~/.config/snapnote and ~/Work/personal_notes/snapnotes if empty? [y/N] " ans
if [[ "$ans" =~ ^[Yy]$ ]]; then
    if [ -d "$CONFIG_DIR" ] && [ -z "$(find "$CONFIG_DIR" -mindepth 1 2>/dev/null)" ]; then
        rmdir "$CONFIG_DIR" 2>/dev/null && ok "  removed empty $CONFIG_DIR" || dim "  could not remove $CONFIG_DIR"
    else
        dim "  $CONFIG_DIR is not empty — left in place"
    fi
    if [ -d "$VAULT_DIR" ] && [ -z "$(find "$VAULT_DIR" -mindepth 1 2>/dev/null)" ]; then
        # Only remove the leaf, never the personal_notes parent
        rmdir "$VAULT_DIR" 2>/dev/null && ok "  removed empty $VAULT_DIR" || dim "  could not remove $VAULT_DIR"
    else
        dim "  $VAULT_DIR is not empty — left in place"
    fi
else
    dim "  skipped empty-dir cleanup"
fi

printf "\n"
ok "=== uninstall complete ==="
printf "Re-run %s./install.sh%s from a fresh clone to restore the wiring.\n" "$C_CYAN" "$C_RESET"
printf "Your config and notes were not touched.\n"
printf "\n"
