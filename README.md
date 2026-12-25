# SnakeHUD

A small snake on your Windows screen that shows what your Claude Code sessions are doing.
Each named band is a session. An amber band means that session is waiting for you. When all are done, it curls up in a corner.
Clicks pass straight through it.

**[Try it in your browser](https://kalai0452.github.io/snakehud/play.html)** &nbsp; **[Download](https://github.com/kalai0452/snakehud/archive/refs/heads/main.zip)**

## Two ways to use it
The installer asks which one:
- **Claude watcher**: the bands are your Claude Code sessions, and the snake comes out when one needs you. Needs Python and Claude Code.
- **Just a pet**: a snake that roams your screen and moves away from the mouse. Needs only Windows. Nothing of yours is read or changed.

Run `INSTALL.cmd` again to switch.

## You need
- Windows 10 or 11 (64-bit)
- [Python 3](https://www.python.org/downloads/), with "Add to PATH" ticked
- [Claude Code](https://claude.com/claude-code)

## Install
1. Download the ZIP and unzip it somewhere you will keep it.
2. Double-click `INSTALL.cmd`. Windows may warn about a downloaded file; it is a few lines, read it first if you like.

It builds the program with the C# compiler that ships with Windows, adds session hooks to your Claude Code settings (your old file is backed up beside it; `CLAUDE_CONFIG_DIR` is honoured), starts the snake, and asks whether to start it with Windows. After downloading a newer version, run `INSTALL.cmd` again.

## Use
The snake rests in a corner until a session needs you, then comes out and beeps. If you do not answer, it beeps again twice, 3 minutes apart.

**Rest until needed** is a setting of its own: switch it in the panel (**Out**: Until needed / Always) or from the icon by the clock. **Move** only picks how it moves once it is out. The same icon switches the sound and reminders off, sets start with Windows, and quits.

| Keys | Does |
|---|---|
| Ctrl+Shift+H | Panel: your sessions, snake type, size, how it moves. Drag it anywhere |
| Ctrl+Alt+Shift+J | Show all |
| Ctrl+Alt+Shift+M | Change how it moves: Roam, Edges, Coil |

Double-click a session in the panel to jump to it:

| Session in | What happens |
|---|---|
| Windows Terminal | its tab, if exactly one is named with the session's title, or failing that its folder name |
| VS Code (Claude extension or built-in terminal) | the window, only if exactly one is titled with the session's folder name; the tab or terminal inside is not selected |
| Claude desktop app | no jump, the panel says so |
| Other terminals | not supported |

If it cannot tell which window is right, nothing moves and the panel says why.

The panel has **Mouse: Dodge or Ignore**, and **Turn snake off**. Start it again from the Start menu (search SnakeHUD) or `START.cmd`.

`START.cmd` starts it, `STOP.cmd` stops it, `UNINSTALL.cmd` removes the hooks and the start-up entry. Moving or deleting the folder does not block Claude Code.

## Privacy
- It sends nothing over the network.
- It reads Claude Code's session files on your PC to show titles and token counts.
- For each session it saves, in `%LOCALAPPDATA%\SnakeHUD`: the folder, the transcript file's path, where it runs, its state, the name of a tool waiting for permission, and **the first 40 characters of your last prompt**. These files are deleted after 2 days.
- While it runs, `hud.json` in the program folder holds your session titles. A title is the one Claude Code gave the session, or until it has one, the first 40 characters of a prompt. `STOP.cmd`, Quit and `UNINSTALL.cmd` delete the file.
- The snake shows up in screenshots and screen sharing, with your session titles on it. Set `"hide_from_capture": true` in `hud-settings.json` to hide it.

How the hooks work and how to maintain them: [HOOKS.md](HOOKS.md).

SnakeHUD is not made by or affiliated with Anthropic.

## Changing it
Open an issue and ask first. See [CONTRIBUTING.md](CONTRIBUTING.md).

## The browser copy
`web/` compiles the same `snake/*.cs` files to WebAssembly. Build with the .NET 10 SDK: `dotnet publish -c Release -o out` inside `web/`, then copy `out/wwwroot` into `docs/`.
