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

## Jumping to an open session from Win+R (Windows Terminal and WSL)

If you run Claude in WSL inside Windows Terminal, the installer also sets up a `c` command for the Windows Run box. Press Win+R and type what the session was about:

```
c csv parser
```

- If the best match is a session that's already open, Windows Terminal comes to the front with that session's tab selected.
- If a few open sessions match about as well as each other, a small list lets you choose one. Use ↑/↓, Enter or 1-9, and Esc to cancel.
- Otherwise, a new terminal window opens with the usual `c csv parser` picker, so you can resume an older session. Picking a session there that's already open switches to its tab and closes the window.

Type just `c` to list every open session. Add `-a` (`c -a csv parser`) to skip open sessions and always open the picker.

The same switching happens in the terminal: when you pick a session marked **● open** in `c`, it goes to that session's tab instead of resuming it a second time.

A small helper runs in the tray and keeps WSL ready, so a jump takes a fraction of a second. Without it, each search takes a second or two longer. Left-click the tray icon to list your open sessions. The helper starts when you sign in to Windows.

The helper is `c.exe`, in `%LOCALAPPDATA%\Programs\claude-sessions`. The installer builds it from `windows/c.cs` with the C# compiler that comes with Windows, so there's nothing else to install. It finds tabs through Windows UI Automation, by the title Claude Code gives each tab. If two tabs have the same title, or something else changed a tab's title, it briefly sets a unique title on that session's terminal to find the tab, then puts the old title back. A session in a split pane that isn't focused can't be found this way. Set `SKIP_WINDOWS=1` when installing if you don't want the helper.

## Reopening sessions after a reboot

Type `/pin` in any Claude session you want back after a restart. After the reboot, run:

```sh
c restore
```

Each pinned session opens in its own new tab, in its original folder, already resumed. When you quit Claude in that tab, you're left at a shell in the same folder.

| Command | What it does |
| --- | --- |
| `/pin` | Pins the current session. `c restore` reopens it once, then unpins it |
| `/pin sticky` | Keeps the session pinned after every restore |
| `/unpin` | Unpins the current session |
| `c pins` | Lists pinned sessions, numbered |
| `c unpin 2` | Removes pin number 2 (a session ID or the start of one works too) |
| `c restore -n` | Shows what `c restore` would open, without opening anything |

Sessions that are already running are skipped, and so are sessions whose folder no longer exists. Pinned sessions show 📌 in search results. If you want to search for one of these command words, add `-s`, as in `c -s restore`.

`c restore` opens tabs in **Windows Terminal** (from WSL) and **Ghostty** (on macOS). Anywhere else, it prints the command for each session so you can paste them into tabs yourself.

The installer adds `/pin` and `/unpin` to `~/.claude/commands/`. Each one may run only its own `claude-sessions pin` or `claude-sessions unpin` command without asking. Set `SKIP_COMMANDS=1` when installing if you don't want them. Pins are kept in `~/.local/share/claude-sessions/pins.json`.

## How it finds sessions

It searches every session in `~/.claude/projects`: the session title (including names you set with `/rename`), the project directory, the git branch, your prompts and Claude's replies. Every word you type has to match somewhere.

Matches in the title or the directory name rank highest, and matches in Claude's replies rank lowest. Recently used sessions get a boost. Each result shows a line of context from where your words matched.

Sessions marked **● open** are running in another terminal. With the Windows helper, picking one switches to its tab. Anywhere else, resuming one of those opens it a second time. **✗ dir missing** means the session's directory no longer exists.

## Good to know

- **Sessions get deleted.** It can only find sessions Claude Code still keeps. By default Claude Code deletes a session after 30 days without use. To keep them longer, set `cleanupPeriodDays` in `~/.claude/settings.json`, for example `"cleanupPeriodDays": 365`.
- **It's fast after the first run.** It keeps an index in `~/.cache/claude-sessions/index.json`. The first run reads all your session files, and after that it reads only what's new. You can delete the index at any time and it gets rebuilt.
- **It reads Claude Code's session files directly.** Their format isn't documented, so a Claude Code update could break the search until this tool is updated.
- **It only sees this machine.** Sessions from other computers aren't included.
- It respects `CLAUDE_CONFIG_DIR` if you've set it.

## Uninstall

Delete `~/.local/bin/claude-sessions`, `~/.local/share/claude-sessions`, `~/.cache/claude-sessions`, `~/.claude/commands/pin.md` and `~/.claude/commands/unpin.md`. Then remove the `source` line from your `~/.zshrc` or `~/.bashrc`.

If you installed the Windows helper, quit it from its tray icon. Then run these in a Windows command prompt:

```
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\App Paths\c.exe" /f
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v claude-sessions /f
rmdir /s /q "%LOCALAPPDATA%\Programs\claude-sessions"
```

## License

MIT
