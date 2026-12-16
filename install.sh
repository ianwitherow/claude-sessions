#!/bin/sh
# Installs claude-sessions and the `c` shell function for the current user.
#   BIN_DIR    where the claude-sessions command goes (default ~/.local/bin)
#   SHARE_DIR  where the shell function goes (default ~/.local/share/claude-sessions)
#   SKIP_COMMANDS=1  don't install the /pin and /unpin slash commands
set -e

here=$(cd "$(dirname "$0")" && pwd)
bin=${BIN_DIR:-$HOME/.local/bin}
share=${SHARE_DIR:-$HOME/.local/share/claude-sessions}

if ! command -v python3 >/dev/null 2>&1; then
  echo "claude-sessions needs python3 (3.8 or newer), which wasn't found." >&2
  exit 1
fi

mkdir -p "$bin" "$share"
cp "$here/claude-sessions" "$bin/claude-sessions"
chmod +x "$bin/claude-sessions"
cp "$here/claude-sessions.sh" "$share/claude-sessions.sh"
echo "Installed $bin/claude-sessions"
echo "Installed $share/claude-sessions.sh"

if [ -z "${SKIP_COMMANDS:-}" ]; then
  cmds=${CLAUDE_CONFIG_DIR:-$HOME/.claude}/commands
  mkdir -p "$cmds"
  for name in pin unpin; do
    target=$cmds/$name.md
    if [ -f "$target" ] && ! grep -q "claude-sessions" "$target"; then
      echo "Skipped /$name: $target already exists and isn't from claude-sessions"
      continue
    fi
    sed "s|@CLAUDE_SESSIONS@|$bin/claude-sessions|g" "$here/commands/$name.md" > "$target"
    echo "Installed the /$name command ($target)"
  done
fi

case $(basename "${SHELL:-}") in
  zsh) rc=$HOME/.zshrc ;;
  bash) rc=$HOME/.bashrc ;;
  *) rc= ;;
esac
line="source \"$share/claude-sessions.sh\""
if [ -z "$rc" ]; then
  echo "Add this line to your shell's startup file: $line"
elif grep -qF "$share/claude-sessions.sh" "$rc" 2>/dev/null; then
  echo "$rc already loads the c function"
else
  printf '\n# c - find and resume Claude Code sessions\n%s\n' "$line" >> "$rc"
  echo "Added the c function to $rc"
fi

case ":$PATH:" in
  *":$bin:"*) ;;
  *) echo "Note: $bin isn't on your PATH yet. Add it, or c won't find claude-sessions." ;;
esac
echo "Open a new terminal (or source $rc) and try: c"
