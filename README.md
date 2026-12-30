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

If the session is still open in another tab, `c` switches to that tab instead. On Windows you can do this from anywhere with Win+R.

**macOS (Ghostty)**

https://github.com/user-attachments/assets/466e6f04-b858-4759-959b-ec8ef2e2efe3

**Windows (Windows Terminal)**

https://github.com/user-attachments/assets/9ce8e687-f020-44bf-a6cf-50ec1701b627

## Install

### macOS and Linux

You need Python 3.8 or newer, zsh or bash, and Claude Code. There are no other dependencies.

```sh
git clone https://github.com/ianwitherow/claude-sessions.git
cd claude-sessions
./install.sh
```

Then open a new terminal.

### Windows

On Windows, `c` runs in WSL (Windows Subsystem for Linux), and works best in Windows Terminal. It finds sessions from Claude Code in WSL and from Claude Code for Windows (the one you run in PowerShell or Command Prompt), so you can use either or both.

1. If you don't have WSL yet, open PowerShell as administrator, run `wsl --install`, and restart when it asks. That installs Ubuntu, which comes with Python 3.
2. Open Ubuntu (or your WSL distribution) in Windows Terminal and run:

   ```sh
   git clone https://github.com/ianwitherow/claude-sessions.git
   cd claude-sessions
   ./install.sh
   ```

3. Open a new terminal tab and try `c`, or press Win+R and type `c` to see your open sessions.

Besides the `c` command in WSL, the installer sets up the Win+R `c` command and its tray helper (see [below](#jumping-to-an-open-session-from-winr-windows)). It needs nothing else installed: it builds the helper with the C# compiler that comes with Windows.

It also adds `c` to PowerShell, by adding a line to your PowerShell profile. It works like the WSL one, using WSL to search, but the session resumes right in that PowerShell tab: a Claude Code for Windows session runs there directly, and a WSL one runs through `wsl.exe`. That's handy for resuming a session in an administrator window. One thing doesn't carry over: PowerShell drops a bare `--`, so `c words -- claude-args` only works in WSL. If PowerShell's execution policy blocks profile scripts, the installer says so and shows the command that allows them.

The installer copies the `claude-sessions` command to `~/.local/bin` and the `c` shell function to `~/.local/share/claude-sessions/`. It then adds one line to your `~/.zshrc` or `~/.bashrc` to load the function. `~/.local/bin` needs to be on your `PATH`; the installer tells you if it isn't. Set `BIN_DIR` or `SHARE_DIR` to install somewhere else.

If you already have a `c` command or alias (check with `type c`), rename the function in `claude-sessions.sh` before installing.

## Usage

| Command | What it does |
| --- | --- |
| `c parser` | Shows sessions that match "parser", best match first |
| `c csv import` | Several words: a session has to match all of them |
| `c csv import!` | Ends with `!`: skips the list and opens the best match straight away |
| `c` | Shows your most recent sessions |
| `c -l invoice` | Prints the list without the picker |
| `c -h` or `c ?` | Shows a short summary of the commands |
| `c -n 50 invoice` | Shows up to 50 results instead of 20 |
| `c foo -- --model sonnet` | Passes everything after `--` on to `claude` |

In the picker, use ↑/↓ or j/k to move, Enter to resume, 1-9 to pick an entry by number, and Esc or q to cancel.

`claude-sessions` also works on its own. It prints the chosen session's directory and ID, separated by a tab.

## Jumping to an open session from Win+R (Windows)

On Windows, the installer also sets up a `c` command for the Run box. Press Win+R and type what the session was about:

```
c csv parser
```

- If the best match is a session that's already open, Windows Terminal comes to the front with that session's tab selected.
- If a few open sessions match about as well as each other, a small list lets you choose one. Click one, or use ↑/↓, Enter or 1-9, and Esc to cancel.
- Otherwise, a new terminal window opens with the usual `c csv parser` picker, so you can resume an older session. Picking a session there that's already open switches to its tab and closes the window.

Type just `c` to list every open session. End with `!` (`c csv parser!`) to skip any list and go straight to the best match, whether it's open or not. Add `-a` (`c -a csv parser`) to skip open sessions and always open the picker.

The commands work here too: `c restore`, `c pins`, `c pin all` and `c ?` each open a terminal window and run there. After a reboot, Win+R `c restore` brings your pinned sessions back without opening a terminal first. Add `-s` (`c -s restore`) to search for one of these words instead.

The same switching happens in the terminal: when you pick a session marked **● open** in `c`, it goes to that session's tab instead of resuming it a second time.

Sessions from Claude Code for Windows are marked **Windows** in the list. Picking one that's closed resumes it in a new PowerShell tab. If a session is in a Windows Terminal window running as administrator, switching to it shows the Windows administrator prompt first: only a program running as administrator can bring an administrator window to the front.

A small helper runs in the tray and keeps WSL ready, so a jump takes a fraction of a second. Without it, each search takes a second or two longer. Left-click the tray icon to list your open sessions. The helper starts when you sign in to Windows.

The helper is `c.exe`, in `%LOCALAPPDATA%\Programs\claude-sessions`. The installer builds it from `windows/c.cs`. It finds tabs through Windows UI Automation, by the title Claude Code gives each tab. If two tabs have the same title, or something else changed a tab's title, it briefly sets a unique title on that session's terminal to find the tab, then puts the old title back. A session in a split pane that isn't focused can't be found this way. Set `SKIP_WINDOWS=1` when installing if you don't want the helper.

## Switching to an open session in Ghostty (macOS)

In Ghostty 1.3 or later, picking a session marked **● open** in `c` switches to the tab it's running in, instead of resuming it a second time. That works across windows, and for sessions in split panes too. With only one match, `c csv parser` switches straight there.

It uses Ghostty's AppleScript support, so there's nothing to set up. If macOS asks whether Ghostty may control Ghostty, allow it. It finds the tab by the title Claude Code gives it, and if two tabs have the same title, it briefly gives the session's terminal a unique title to tell them apart. Sessions running in another terminal app, in tmux or over ssh are resumed as before.

## Reopening sessions after a reboot

Type `/pin` in any Claude session you want back after a restart. After the reboot, run:

```sh
c restore
```

Each pinned session opens in its own new tab, in its original folder, already resumed. When you quit Claude in that tab, you're left at a shell in the same folder.

To get your windows back as well, give each pin a window number: `/pin 1` in the sessions that belong together in one window, `/pin 2` in the next window's, and so on. `c restore` opens each number as a new window, with its tabs in the order you pinned them. Sessions pinned without a number open as tabs in the window you run `c restore` from.

Or type `/pin all` in any session (or `c pin all` in a terminal). It pins every open session and numbers the windows they're in right now, keeping the tabs in order.

| Command | What it does |
| --- | --- |
| `/pin` | Pins the current session. `c restore` reopens it once, then unpins it |
| `/pin 2` | Pins it into window 2 |
| `/pin all` | Pins every open session, in the windows they're in now |
| `/pin sticky` | Keeps the session pinned after every restore (works with a number or `all` too) |
| `/unpin` | Unpins the current session |
| `c pins` | Lists pinned sessions, numbered |
| `c unpin 2` | Removes pin number 2 (a session ID or the start of one works too) |
| `c restore -n` | Shows what `c restore` would open, without opening anything |

Sessions that are already running are skipped, and so are sessions whose folder no longer exists. Pinned sessions show 📌 in search results. If you want to search for one of these command words, add `-s`, as in `c -s restore`.

`c restore` opens tabs in **Windows Terminal** (from WSL) and **Ghostty** (on macOS). Anywhere else, it prints the command for each session so you can paste them into tabs yourself.

On Windows, `/pin all` from WSL also pins sessions of Claude Code for Windows, and `c restore` reopens them in PowerShell tabs. Sessions that ran as administrator come back in a new administrator window, after Windows asks you to allow it (once per window). Everything else comes back in normal windows, even when `c restore` itself runs as administrator (say, through `wsl.exe` from an administrator PowerShell): it then hands the job to the tray helper. Windows doesn't let other programs see the tabs of an administrator window, only the one that's showing. So `/pin all` can't tell the order of the other tabs, or which of several administrator windows they were in. They come back in the first administrator window.

`/pin all` can't see split panes either, apart from the active pane of each tab. A session it can't place gets no window number, so it opens in the window you run `c restore` from.

The installer adds `/pin` and `/unpin` to `~/.claude/commands/`, and in WSL to Claude Code for Windows too (`%USERPROFILE%\.claude\commands`), where they run the same script through `wsl.exe`. Each one may run only its own `claude-sessions pin` or `claude-sessions unpin` command without asking. Set `SKIP_COMMANDS=1` when installing if you don't want them. Pins are kept in `~/.local/share/claude-sessions/pins.json`.

## How it finds sessions

It searches every session in `~/.claude/projects`: the session title (including names you set with `/rename`), the project directory, the git branch, your prompts and Claude's replies. Every word you type has to match somewhere. In WSL it also searches the sessions of Claude Code for Windows, in `%USERPROFILE%\.claude`.

Matches in the title or the directory name rank highest, especially a name you gave the session with `/rename`, and matches in Claude's replies rank lowest. A word that comes up a lot in a session counts for more, but only up to a point, so long sessions don't win just by being long. Recently used sessions get a boost, and ones from the last day get a little more. Each result shows a line of context from where your words matched.

Sessions marked **● open** are running in another terminal. In Ghostty on macOS, and in Windows Terminal with the Windows helper, picking one switches to its tab. Anywhere else, resuming one of those opens it a second time. **✗ dir missing** means the session's directory no longer exists.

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
