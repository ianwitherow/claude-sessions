#!/bin/sh
# Installs claude-sessions and the `c` shell function for the current user.
#   BIN_DIR    where the claude-sessions command goes (default ~/.local/bin)
#   SHARE_DIR  where the shell function goes (default ~/.local/share/claude-sessions)
#   SKIP_COMMANDS=1  don't install the /pin and /unpin slash commands
#   SKIP_WINDOWS=1   in WSL, don't set up the Win+R `c` command and its tray helper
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

  # In WSL, Claude Code for Windows gets them too. They run this same script
  # through wsl.exe. The extra / at the front stops Git Bash, which Claude
  # Code for Windows runs commands in, from turning the path into a Windows one.
  if [ -n "${WSL_DISTRO_NAME:-}" ]; then
    set -- /mnt/c/Users/*/.claude/projects
    if [ $# -eq 1 ] && [ -d "$1" ]; then
      wincmds=$(dirname "$1")/commands
      mkdir -p "$wincmds"
      for name in pin unpin; do
        target=$wincmds/$name.md
        if [ -f "$target" ] && ! grep -q "claude-sessions" "$target"; then
          echo "Skipped /$name for Claude Code for Windows: $target already exists and isn't from claude-sessions"
          continue
        fi
        sed "s|@CLAUDE_SESSIONS@|wsl.exe -d $WSL_DISTRO_NAME -e /$bin/claude-sessions|g" "$here/commands/$name.md" > "$target"
        echo "Installed the /$name command for Claude Code for Windows ($target)"
      done
    fi
  fi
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

# WSL: build the Windows helper, so Win+R `c <words>` can jump to the Windows
# Terminal tab a session is open in. It uses the C# compiler that comes with
# Windows, registers `c` for the Run box, and starts a tray helper at login.
if [ -n "${WSL_DISTRO_NAME:-}" ] && [ -z "${SKIP_WINDOWS:-}" ]; then
  net='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
  csc=$(wslpath -u "$net\\csc.exe" 2>/dev/null || true)
  appdata=$(cd /mnt/c 2>/dev/null && cmd.exe /d /c 'echo %LOCALAPPDATA%' 2>/dev/null | tr -d '\r' || true)
  if [ ! -f "$csc" ] || [ -z "$appdata" ]; then
    echo "Skipped the Windows helper: couldn't find Windows' C# compiler or your AppData folder"
  else
    win="$appdata\\Programs\\claude-sessions"
    dir=$(wslpath -u "$win")
    mkdir -p "$dir"
    cp "$here/windows/c.cs" "$dir/c.cs"
    if ! out=$(cd "$dir" && "$csc" /nologo /target:winexe /optimize /out:c.new.exe \
        "/r:$net\\WPF\\UIAutomationClient.dll" "/r:$net\\WPF\\UIAutomationTypes.dll" c.cs 2>&1); then
      echo "$out"
      echo "Skipped the Windows helper: it didn't build"
    else
      # the running tray helper holds c.exe open, so close it first
      [ -f "$dir/c.exe" ] && (cd "$dir" && ./c.exe --quit) || true
      tries=0
      until mv -f "$dir/c.new.exe" "$dir/c.exe" 2>/dev/null; do
        tries=$((tries + 1))
        if [ "$tries" -gt 20 ]; then printf "Couldn't replace %s: is it still running?\\n" "$win\\c.exe" >&2; exit 1; fi
        sleep 0.25
      done
      {
        echo "# written by claude-sessions' install.sh"
        echo "distro=$WSL_DISTRO_NAME"
        echo "shell=${SHELL:-/bin/bash}"
        echo "script=$bin/claude-sessions"
        [ -n "${WT_PROFILE_ID:-}" ] && echo "profile=$WT_PROFILE_ID"
        for var in CLAUDE_CONFIG_DIR XDG_CACHE_HOME XDG_DATA_HOME; do
          eval "val=\${$var:-}"
          [ -n "$val" ] && echo "env=$var=$val"
        done
        true
      } > "$dir/c.ini"
      (cd /mnt/c && reg.exe add 'HKCU\Software\Microsoft\Windows\CurrentVersion\App Paths\c.exe' /ve /d "$win\\c.exe" /f >/dev/null)
      (cd /mnt/c && reg.exe add 'HKCU\Software\Microsoft\Windows\CurrentVersion\Run' /v claude-sessions /d "\"$win\\c.exe\" --tray" /f >/dev/null)
      (cd "$dir" && ./c.exe --start)
      printf 'Installed the Windows helper (%s) and started it in the tray\n' "$win\\c.exe"
      echo "  Press Win+R and type: c <words>"
    fi
  fi
fi

case ":$PATH:" in
  *":$bin:"*) ;;
  *) echo "Note: $bin isn't on your PATH yet. Add it, or c won't find claude-sessions." ;;
esac
echo "Open a new terminal (or source $rc) and try: c"
