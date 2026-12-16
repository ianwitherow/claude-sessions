# claude-sessions

Find a past Claude Code session by what it was about, then resume it, without having to remember which directory you started it in. It's like [z](https://github.com/rupa/z), but for Claude sessions.

```
$ c parser
› 1 Fix CSV parser for quoted fields
     ~/projects/importer · 2d ago · 14 prompts
     the csv parser chokes on quoted fields that have commas in them. can you take a look?
  2 Config loader refactor
     ~/projects/api · feature/config · 2w ago · 9 prompts
     claude: …the parser now returns a typed config object instead of a plain dict…
  ↑↓ move · enter resume · 1-9 pick · esc cancel   1-2 of 2
```

Pick a session and `c` changes to that session's directory and runs `claude --resume` for you. If only one session matches, it opens that one straight away.

## Install

You need Python 3.8 or newer, zsh or bash, and Claude Code. There are no other dependencies.

```sh
git clone https://github.com/ianwitherow/claude-sessions.git
cd claude-sessions
./install.sh
```

Then open a new terminal.

The installer copies the `claude-sessions` command to `~/.local/bin` and the `c` shell function to `~/.local/share/claude-sessions/`. It then adds one line to your `~/.zshrc` or `~/.bashrc` to load the function. `~/.local/bin` needs to be on your `PATH`; the installer tells you if it isn't. Set `BIN_DIR` or `SHARE_DIR` to install somewhere else.

If you already have a `c` command or alias (check with `type c`), rename the function in `claude-sessions.sh` before installing.

## Usage

| Command | What it does |
| --- | --- |
| `c parser` | Shows sessions that match "parser", best match first |
| `c csv import` | Several words: a session has to match all of them |
| `c` | Shows your most recent sessions |
| `c -l invoice` | Prints the list without the picker |
| `c -n 50 invoice` | Shows up to 50 results instead of 20 |
| `c foo -- --model sonnet` | Passes everything after `--` on to `claude` |

In the picker, use ↑/↓ or j/k to move, Enter to resume, 1-9 to pick an entry by number, and Esc or q to cancel.

`claude-sessions` also works on its own. It prints the chosen session's directory and ID, separated by a tab.

## How it finds sessions

It searches every session in `~/.claude/projects`: the session title (including names you set with `/rename`), the project directory, the git branch, your prompts and Claude's replies. Every word you type has to match somewhere.

Matches in the title or the directory name rank highest, and matches in Claude's replies rank lowest. Recently used sessions get a boost. Each result shows a line of context from where your words matched.

Sessions marked **● open** are running in another terminal. Resuming one of those opens it a second time. **✗ dir missing** means the session's directory no longer exists.

## Good to know

- **Sessions get deleted.** It can only find sessions Claude Code still keeps. By default Claude Code deletes a session after 30 days without use. To keep them longer, set `cleanupPeriodDays` in `~/.claude/settings.json`, for example `"cleanupPeriodDays": 365`.
- **It's fast after the first run.** It keeps an index in `~/.cache/claude-sessions/index.json`. The first run reads all your session files, and after that it reads only what's new. You can delete the index at any time and it gets rebuilt.
- **It reads Claude Code's session files directly.** Their format isn't documented, so a Claude Code update could break the search until this tool is updated.
- **It only sees this machine.** Sessions from other computers aren't included.
- It respects `CLAUDE_CONFIG_DIR` if you've set it.

## Uninstall

Delete `~/.local/bin/claude-sessions`, `~/.local/share/claude-sessions` and `~/.cache/claude-sessions`, then remove the `source` line from your `~/.zshrc` or `~/.bashrc`.

## License

MIT
