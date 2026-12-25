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
2. Double-click `INSTALL.cmd`. Windows may warn about a downloaded file; read the file first if you like, it is a few lines.

It builds the program with the C# compiler that ships with Windows, adds session hooks to `~/.claude/settings.json` (your old file is backed up beside it), and starts the snake.

## Use
| Keys | Does |
|---|---|
| Ctrl+Shift+H | Panel: your sessions, snake type, size, how it moves. Drag it anywhere |
| Ctrl+Shift+J | Show all |
| Ctrl+Shift+M | Change how it moves: Roam, Edges, Coil |

`START.cmd` starts it again after a restart, `STOP.cmd` stops it, `UNINSTALL.cmd` removes the hooks.

## Privacy
It reads Claude Code's session files on your PC to show names and token counts. It sends nothing over the network.

SnakeHUD is not made by or affiliated with Anthropic.

## Changing it
Open an issue and ask first. See [CONTRIBUTING.md](CONTRIBUTING.md).

## The browser copy
`web/` compiles the same `snake/*.cs` files to WebAssembly. Build with the .NET 10 SDK: `dotnet publish -c Release -o out` inside `web/`, then copy `out/wwwroot` into `docs/`.
