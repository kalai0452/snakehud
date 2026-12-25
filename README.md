# SnakeHUD

A small snake on your Windows screen that shows what your Claude Code sessions are doing.
Each named band is a session. An amber band means that session is waiting for you. When all are done, it curls up in a corner.
Clicks pass straight through it.

**[Try it in your browser](https://kalai0452.github.io/snakehud/play.html)** &nbsp; **[Download](https://github.com/kalai0452/snakehud/archive/refs/heads/main.zip)**

## You need
- Windows 10 or 11 (64-bit)
- [Python 3](https://www.python.org/downloads/), with "Add to PATH" ticked
- [Claude Code](https://claude.com/claude-code)

## Install
1. Download the ZIP and unzip it somewhere you will keep it.
2. Double-click `INSTALL.cmd`. Windows may warn about a downloaded file; it is a few lines, read it first if you like.

It builds the program with the C# compiler that ships with Windows, adds session hooks to your Claude Code settings (your old file is backed up beside it; `CLAUDE_CONFIG_DIR` is honoured), starts the snake, and asks whether to start it with Windows. After downloading a newer version, run `INSTALL.cmd` again.

## Use
The snake rests in a corner until a session needs you, then comes out and beeps. The icon by the clock switches this and the sound off, sets start with Windows, and quits.

| Keys | Does |
|---|---|
| Ctrl+Alt+Shift+H | Panel: your sessions, snake type, size, how it moves. Drag it anywhere |
| Ctrl+Alt+Shift+J | Show all |
| Ctrl+Alt+Shift+M | Change how it moves: Roam, Edges, Coil |

Double-click a session in the panel to jump to its tab (Windows Terminal only).

`START.cmd` starts it, `STOP.cmd` stops it, `UNINSTALL.cmd` removes the hooks and the start-up entry. Moving or deleting the folder does not block Claude Code.

## Privacy
- It sends nothing over the network.
- It reads Claude Code's session files on your PC to show titles and token counts.
- For each session it saves, in `%LOCALAPPDATA%\SnakeHUD`: the folder, the transcript file's path, where it runs, its state, the name of a tool waiting for permission, and **the first 90 characters of your last prompt**. These files are deleted after 2 days.
- The snake shows up in screenshots and screen sharing, with your session titles on it. Set `"hide_from_capture": true` in `hud-settings.json` to hide it.

How the hooks work and how to maintain them: [HOOKS.md](HOOKS.md).

SnakeHUD is not made by or affiliated with Anthropic.

## Changing it
Open an issue and ask first. See [CONTRIBUTING.md](CONTRIBUTING.md).

## The browser copy
`web/` compiles the same `snake/*.cs` files to WebAssembly. Build with the .NET 10 SDK: `dotnet publish -c Release -o out` inside `web/`, then copy `out/wwwroot` into `docs/`.
