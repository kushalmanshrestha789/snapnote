#!/usr/bin/env bash
# install.sh — one-shot installer for snapnote on Linux (Hyprland / Wayland).
# Idempotent: re-running should be a no-op for already-configured steps.
# Run from a clone of the repo:  ./install.sh
#
# What it does (mirror of windows/install.ps1, step-for-step):
#   1. preflight: every external tool the pipeline needs
#   2. create ~/.local/bin, ~/.config/snapnote, ~/Work/personal_notes/snapnotes
#   3. symlink the four scripts + classifier_prompt.txt into ~/.local/bin
#   4. bootstrap ~/.config/snapnote/config.json from config.example.json (if missing)
#   5. render the systemd user unit from systemd/snapnote-formatter.service.in
#   6. systemctl --user daemon-reload + enable
#   7. systemctl --user restart (so the user sees it work without logging out)
#   8. print the Hyprland binding line and day-to-day commands
#
# Does NOT edit ~/.config/hypr/bindings.conf. The installer prints the line.

set -euo pipefail

# --- Resolve paths ---
REPO="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
BIN_DIR="$HOME/.local/bin"
CONFIG_DIR="$HOME/.config/snapnote"
CONFIG_FILE="$CONFIG_DIR/config.json"
SYSTEMD_DIR="$HOME/.config/systemd/user"
UNIT_TEMPLATE="$REPO/systemd/snapnote-formatter.service.in"
UNIT_FILE="$SYSTEMD_DIR/snapnote-formatter.service"
VAULT_DIR="$HOME/Work/personal_notes/snapnotes"

# Tool → package map for the preflight
declare -A TOOL_PKG=(
    [wl-paste]=wl-clipboard
    [inotifywait]=inotify-tools
    [jq]=jq
    [curl]=curl
    [notify-send]=libnotify
    [zenity]=zenity
    [xdg-open]=xdg-utils
    [systemctl]=systemd
)

# Color helpers (auto-disable on non-tty)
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

info()  { printf "%s\n" "$*"; }
ok()    { printf "%s%s%s\n" "$C_GREEN"  "$*" "$C_RESET"; }
warn()  { printf "%s%s%s\n" "$C_YELLOW" "$*" "$C_RESET"; }
dim()   { printf "%s%s%s\n" "$C_GRAY"   "$*" "$C_RESET"; }
fail()  { printf "%s%s%s\n" "$C_RED"    "$*" "$C_RESET" >&2; }
banner(){ printf "\n%s=== %s ===%s\n" "$C_CYAN" "$*" "$C_RESET"; }

banner "snapnote Linux installer"
info "Repo:    $REPO"
info "User:    $USER"
info "Home:    $HOME"
info ""

# ---- Step 1: preflight tool check ----
banner "1/8 — preflight tool check"
missing=()
for tool in "${!TOOL_PKG[@]}"; do
    if command -v "$tool" >/dev/null 2>&1; then
        dim "  ok   $tool"
    else
        missing+=("$tool")
        warn "  miss $tool (package: ${TOOL_PKG[$tool]})"
    fi
done
if [ ${#missing[@]} -gt 0 ]; then
    fail ""
    fail "Missing required tools: ${missing[*]}"
    fail "Install them (Arch example):"
    for t in "${missing[@]}"; do
        printf "  sudo pacman -S %s\n" "${TOOL_PKG[$t]}" >&2
    done
    fail ""
    fail "Re-run this script after installing the missing tools."
    exit 1
fi
ok "All required tools present."

# ---- Step 2: create directories ----
banner "2/8 — create directories"
for d in "$BIN_DIR" "$CONFIG_DIR" "$VAULT_DIR" "$SYSTEMD_DIR"; do
    if [ -d "$d" ]; then
        dim "  exists $d"
    else
        mkdir -p "$d"
        ok "  created $d"
    fi
done

# ---- Step 3: symlink the scripts + classifier prompt ----
banner "3/8 — symlink scripts under $BIN_DIR"
LINK_NAMES=(snapnote snapclassify snapformat snapnote-daemon snapnote-cards snapnote-cards-ui snapnote-quiz snapnote-voice snaplink snapnote-dashboard classifier_prompt.txt)
for name in "${LINK_NAMES[@]}"; do
    src="$REPO/$name"
    link="$BIN_DIR/$name"
    if [ ! -e "$src" ]; then
        fail "  source missing in repo: $src"
        exit 1
    fi
    if [ -L "$link" ] && [ "$(readlink -f "$link")" = "$(readlink -f "$src")" ]; then
        dim "  ok    $name (already linked)"
    elif [ -e "$link" ] && [ ! -L "$link" ]; then
        fail "  $link exists and is a regular file — refusing to clobber."
        fail "  Remove it manually: rm $link"
        exit 1
    else
        rm -f "$link"
        ln -s "$src" "$link"
        ok "  linked $name -> $src"
    fi
done

# ---- Step 4: bootstrap config.json from the example ----
banner "4/8 — bootstrap config.json"
if [ -f "$CONFIG_FILE" ]; then
    dim "  exists $CONFIG_FILE (left unchanged)"
else
    cp "$REPO/config.example.json" "$CONFIG_FILE"
    warn "  created $CONFIG_FILE — please add your Ollama Cloud API key"
fi

# ---- Step 5: render the systemd user unit from the template ----
banner "5/8 — render systemd user unit"
if [ ! -f "$UNIT_TEMPLATE" ]; then
    fail "  template missing: $UNIT_TEMPLATE"
    exit 1
fi
sed "s|__HOME__|${HOME}|g" "$UNIT_TEMPLATE" > "$UNIT_FILE"
chmod 0644 "$UNIT_FILE"
ok "  rendered $UNIT_FILE"

# ---- Step 6: daemon-reload + enable ----
banner "6/8 — enable systemd user service"
systemctl --user daemon-reload
if systemctl --user is-enabled --quiet snapnote-formatter.service 2>/dev/null; then
    ok "  already enabled: snapnote-formatter.service"
else
    systemctl --user enable snapnote-formatter.service
    ok "  enabled: snapnote-formatter.service"
fi

# ---- Step 7: (re)start so the user sees it work without logging out ----
banner "7/8 — (re)start the service"
systemctl --user restart snapnote-formatter.service
sleep 0.3
if systemctl --user is-active --quiet snapnote-formatter.service; then
    ok "  active: snapnote-formatter.service"
else
    warn "  service did not reach 'active' state. Check:"
    warn "    systemctl --user status snapnote-formatter.service"
    warn "    journalctl --user -u snapnote-formatter.service -n 50"
fi

# ---- Step 8: print the Hyprland binding line + day-to-day commands ----
banner "8/8 — finish"
printf "\n"
printf "%sAdd these lines to %s%s/.config/hypr/bindings.conf%s:%s\n" \
    "$C_YELLOW" "$C_YELLOW" "$HOME" "$C_RESET" "$C_RESET"
printf "\n"
printf "    %sbind%s = ALT, Y, exec, %s%s/.local/bin/snapnote%s\n" \
    "$C_GREEN" "$C_RESET" "$C_CYAN" "$HOME" "$C_RESET"
printf "    %sbind%s = ALT_SHIFT, T, exec, %s%s/.local/bin/snapnote-quiz%s\n" \
    "$C_GREEN" "$C_RESET" "$C_CYAN" "$HOME" "$C_RESET"
printf "    %sbind%s = ALT, V, exec, %s%s/.local/bin/snapnote-voice%s\n" \
    "$C_GREEN" "$C_RESET" "$C_CYAN" "$HOME" "$C_RESET"
printf "\n"
printf "Then reload Hyprland with: %shyprctl reload%s\n" "$C_CYAN" "$C_RESET"
printf "\n"
ok "=== install complete ==="
printf "\n"
printf "Next steps:\n"
printf "  1. Edit %s to add your Ollama Cloud API key.\n" "$CONFIG_FILE"
printf "  2. Add the %s line above to ~/.config/hypr/bindings.conf and run %shyprctl reload%s.\n" \
    "bind = ALT, Y, exec, ~/.local/bin/snapnote" "$C_CYAN" "$C_RESET"
printf "  3. Press Alt+Y to capture the current clipboard.\n"
printf "\n"
printf "Day-to-day commands:\n"
printf "  - Tail the daemon:    %sjournalctl --user -u snapnote-formatter.service -f%s\n" \
    "$C_CYAN" "$C_RESET"
printf "  - Restart daemon:     %ssystemctl --user restart snapnote-formatter.service%s\n" \
    "$C_CYAN" "$C_RESET"
printf "  - Manual reformat:    %s~/.local/bin/snapformat \"<note>.md\"%s\n" \
    "$C_CYAN" "$C_RESET"
printf "  - Verify wiring:      %sls -la ~/.local/bin/snapnote* ~/.config/systemd/user/snapnote-formatter.service%s\n" \
    "$C_CYAN" "$C_RESET"
printf "\n"
