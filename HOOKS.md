# SnakeHUD hooks

How the snake knows what each Claude Code session is doing. Reference: <https://code.claude.com/docs/en/hooks>.

## Flow
Claude Code event -> `session_hook.py` writes `%LOCALAPPDATA%\SnakeHUD\sessions\<id>.json` -> `collector.py` (every 2 s) merges it with the transcript and Claude Code's own status -> `hud.json` -> the snake.

`hooks.py` copies the hook to `%LOCALAPPDATA%\SnakeHUD` and adds it to `$CLAUDE_CONFIG_DIR\settings.json` (else `~\.claude\settings.json`). Run it again after updating SnakeHUD: the hook that runs is the copy, not the file in this folder. With several config folders, run it once per folder; `hooks.py remove` cleans all of them.

## Never blocking
Exit code 2 from a hook blocks the prompt or keeps Claude from stopping. `python missing_file.py` exits 2. So each entry is exec form (`command` = python.exe, `args`, no Git Bash or PowerShell involved) with inline code that runs the file inside `try/except BaseException`. A missing file or a crash exits 0; a missing python.exe fails to start, which does not block. The hook prints nothing, because `UserPromptSubmit` output becomes context for Claude. Never set `onFailure: "block"`.

## Events and states
| Event | State | Why |
|---|---|---|
| SessionStart | idle (unchanged after compaction) | a session exists |
| UserPromptSubmit | working | |
| PermissionRequest | amber | fires at once; the Notification waits about 6 s |
| PreToolUse (AskUserQuestion, ExitPlanMode) | amber | a question, or a plan to approve |
| Elicitation | amber | an MCP server asks for input |
| Notification `permission_prompt`, `elicitation_dialog`, `elicitation_url_dialog`, `agent_needs_input` | amber | backstop, e.g. sandbox network requests |
| Notification `idle_prompt` | idle | backstop for a missed Stop |
| PostToolUse, PostToolUseFailure, PostToolBatch, ElicitationResult | working | the answer was given |
| Stop | idle, "done" | |
| StopFailure | idle | API error; Stop does not fire |
| Interrupt | idle | Esc; Stop does not fire. Claude Code 2.1.335 or later |
| SessionEnd | ended, prompt removed | |

While amber, a tool result only clears it if it comes from the same agent and the same tool, so a parallel call does not hide an open question. A background subagent's tools do not wake a finished turn.

### Claude Code's own status
No hook fires at the moment you approve a permission: `PostToolUse` comes only when the tool has finished. The collector therefore also reads `status` (`busy`, `waiting`, `idle`) and `waitingFor` from `<config>\sessions\<pid>.json` and takes it when it is newer than the last hook. The values are documented for `claude agents --json`; the file itself is not. Without it (file absent or without status): amber stays until the tool finishes, and lasts at most 1 h; "working" with no transcript writes ends after 5 minutes if the process is unknown, 1 h if it is alive.

### Person or automation
Decided by the entrypoint: `sdk-*`, `mcp` and `claude-code-github-action` are automation; `cli`, `claude-vscode`, `claude-desktop` and unknown values are normal sessions.

## What is stored
Per session: id, folder, transcript path, entrypoint, state, event name, time, the name of the tool being waited on, subagent id, the program hosting the terminal (`vscode`, `wt` or unknown, from the hook's parent processes), and the first 40 characters of the last typed prompt (removed when the session ends). No tool input, replies or notification text. Files older than 2 days are deleted when a session starts or ends; `hooks.py remove` deletes them all. `hud.json` (in the program folder) holds session titles: Claude Code's own, else up to 40 characters of a prompt. `STOP.cmd` and `hooks.py remove` delete it. Errors go to `hook_errors.log` (cleared at 100 KB).

## Test
`python tests\test_hooks.py` - uses a temporary home, so your settings are not touched.

To try by hand, point `USERPROFILE`, `CLAUDE_CONFIG_DIR` and `LOCALAPPDATA` at a temporary folder before running `hooks.py`, then start `claude --settings <temp>\.claude\settings.json` and look at the session files. `claude --debug` shows each hook run.

## Add a state
1. `session_hook.py`: add the event to `next_state`.
2. `hooks.py`: add it to `EVENTS`, with a matcher if only some tools or types matter.
3. `collector.py`: map it in `session_state`, and write it into `status` in `hud.json`.
4. `snake\Data.cs` (`State`, `StateOf`) and the drawing code: show it. The snake knows `attention`, `working` and the `finished` flag; other values count as idle.
5. Add a test.

## When Claude Code changes
| Change | What you see |
|---|---|
| An event is renamed or removed | that transition is lost; Claude Code warns `Unknown hook event` |
| Older Claude Code without an event (Interrupt) | the same warning; the status file covers Esc |
| Older Claude Code without `args` | hooks fail without blocking; only transcript and status are used |
| `notification_type` values or input field names change | amber missing or stuck |
| New tool that asks the user something | add it to `ASKING_TOOLS` and the PreToolUse matcher |
| `sessions\<pid>.json` changes | falls back to hooks alone (see above) |
| New entrypoint value | shown as a normal session; add it to `AUTO_ENTRIES` if scripted |
| Transcript format changes | titles and token counts wrong; states still work |

## Release checklist
- [ ] `python tests\test_hooks.py` passes
- [ ] Read the hooks page for changes to the events above, exit codes and exec form
- [ ] In a real session: prompt, approve a permission, a question, a plan, Esc; watch the colours
- [ ] The same once in VS Code and in the desktop app
- [ ] Rename the program folder: prompts still go through
- [ ] Install twice, then uninstall: only other people's hooks remain
- [ ] A non-English prompt shows correctly in the panel
