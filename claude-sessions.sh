# c - find a past Claude Code session from anywhere, cd to its directory and resume it.
# Like z, but for sessions. Works in zsh and bash. Needs claude-sessions on your PATH.
#
#   c parser                 pick from sessions matching "parser" (opens it if only one matches)
#   c csv import             every word has to match (title, path, branch, prompts, replies)
#   c                        pick from the most recent sessions
#   c -l invoice             just print the ranked list
#   c -h  or  c ?            show a short summary of the commands
#   c foo -- --model sonnet  anything after -- goes to claude
#   c pins                   list sessions pinned with /pin
#   c pin all                pin every open session, remembering its window
#   c restore                reopen pinned sessions in new tabs and windows (-n to preview)
#   c unpin 2                remove a pin by its number in `c pins`
#   c -s restore             search for a word that's also a command
#
# Picker keys: up/down or j/k, enter to resume, 1-9 to pick directly, esc or q to cancel.
# Picking a session that's already open in a Windows Terminal tab switches to
# that tab instead (needs the Windows helper, which install.sh sets up in WSL).
function c {
  case ${1:-} in
    pin|unpin|pins|restore) claude-sessions "$@"; return ;;
  esac

  local words=() extra=() rest=0 list=0 arg sel dir id
  for arg in "$@"; do
    if [ "$rest" = 1 ]; then
      extra+=("$arg")
    elif [ "$arg" = "--" ]; then
      rest=1
    else
      case $arg in -l|--list|-h|--help|'?') list=1 ;; esac
      words+=("$arg")
    fi
  done

  if [ "$list" = 1 ]; then
    claude-sessions "${words[@]}"
    return
  fi

  sel=$(claude-sessions "${words[@]}") || return
  [ -n "$sel" ] || return 0  # it was already open, so we switched to its tab
  dir=${sel%%$'\t'*}
  id=${sel##*$'\t'}
  if [ ! -d "$dir" ]; then
    echo "c: $dir no longer exists" >&2
    return 1
  fi
  cd -- "$dir" && claude --resume "$id" "${extra[@]}"
}

# Its words are never file names, so don't let zsh expand ? or * in them
# (`c ?` would otherwise fail with "no matches found").
if [ -n "${ZSH_VERSION:-}" ]; then
  alias c='noglob c'
fi
