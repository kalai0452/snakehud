# SnakeHUD Claude Code hook: one small state file per session. Never prints, never blocks.
# hooks.py copies this file to %LOCALAPPDATA%\SnakeHUD and it writes to sessions\ beside itself.
# Stored: session id, folder (cwd), transcript path, entrypoint, state, event name, time, the tool being
# waited on (name only), the program hosting the terminal (vscode, wt or unknown) and the first PROMPT_CHARS characters of the last typed prompt. Files older than
# KEEP_SECONDS are deleted.
import ctypes, json, os, re, sys, time
from ctypes import wintypes

BASE = os.path.dirname(os.path.abspath(__file__))
SESSIONS = os.path.join(BASE, "sessions")
ERRLOG = os.path.join(BASE, "hook_errors.log")
PROMPT_CHARS = 40
KEEP_SECONDS = 2 * 86400

ASKING_TOOLS = ("AskUserQuestion", "ExitPlanMode")
ASKING_NOTICES = ("permission_prompt", "elicitation_dialog", "elicitation_url_dialog", "agent_needs_input")
TOOL_DONE = ("PostToolUse", "PostToolUseFailure", "PostToolBatch", "ElicitationResult")


HOSTS = {"code.exe": "vscode", "code - insiders.exe": "vscode", "windowsterminal.exe": "wt"}


class ProcessEntry(ctypes.Structure):
    _fields_ = [("size", wintypes.DWORD), ("usage", wintypes.DWORD), ("pid", wintypes.DWORD), ("heap", ctypes.c_size_t),
                ("module", wintypes.DWORD), ("threads", wintypes.DWORD), ("parent", wintypes.DWORD),
                ("priority", ctypes.c_long), ("flags", wintypes.DWORD), ("exe", ctypes.c_wchar * 260)]


def processes():
    """{pid: (parent pid, program name)} of every running process."""
    k = ctypes.WinDLL("kernel32", use_last_error=True)
    k.CreateToolhelp32Snapshot.restype = wintypes.HANDLE
    k.Process32FirstW.argtypes = k.Process32NextW.argtypes = [wintypes.HANDLE, ctypes.POINTER(ProcessEntry)]
    k.CloseHandle.argtypes = [wintypes.HANDLE]
    snap = k.CreateToolhelp32Snapshot(2, 0)                 # TH32CS_SNAPPROCESS
    if snap == wintypes.HANDLE(-1).value:
        raise ctypes.WinError(ctypes.get_last_error())
    table, e = {}, ProcessEntry()
    e.size = ctypes.sizeof(e)
    more = k.Process32FirstW(snap, ctypes.byref(e))
    while more:
        table[e.pid] = (e.parent, e.exe)
        more = k.Process32NextW(snap, ctypes.byref(e))
    k.CloseHandle(snap)
    return table


def host_of(table, pid):
    """The nearest ancestor that owns the terminal's window: "vscode", "wt", else "" (unknown)."""
    seen = set()
    while pid in table and pid not in seen:
        seen.add(pid)
        pid, name = table[pid]
        if name.lower() in HOSTS:
            return HOSTS[name.lower()]
    return ""


def next_state(d, cur):
    """(state, tool waited on, agent waiting) after this event, or None to leave the file alone."""
    ev = d.get("hook_event_name", "")
    old = cur.get("status", "idle")
    tool, agent = d.get("tool_name") or "", d.get("agent_id") or ""
    if ev == "SessionStart":
        return None if d.get("source") == "compact" and cur else ("idle", "", "")
    if ev == "UserPromptSubmit":
        return "working", "", ""
    if ev == "PermissionRequest" or (ev == "PreToolUse" and tool in ASKING_TOOLS):
        return "attention", tool, agent
    if ev == "Elicitation":
        return "attention", "", agent
    if ev in TOOL_DONE:
        if agent and old in ("idle", "ended"):
            return None                      # a background subagent does not wake a finished turn
        if old == "attention":
            if agent != cur.get("wait_agent", ""):
                return None                  # someone else's tool finished, the question is still open
            if ev.startswith("PostToolUse") and cur.get("wait_tool") and tool != cur["wait_tool"]:
                return None                  # a parallel call finished, the question is still open
        if ev == "PostToolUseFailure" and d.get("is_interrupt"):
            return "idle", "", ""
        return "working", "", ""
    if ev == "Notification":
        kind = d.get("notification_type") or ("permission_prompt" if "permission" in str(d.get("message", "")).lower() else "")
        if kind in ASKING_NOTICES:
            return "attention", cur.get("wait_tool", ""), cur.get("wait_agent", "")
        if kind == "idle_prompt" and old != "idle":
            return "idle", "", ""
        return None
    if ev in ("Stop", "StopFailure", "Interrupt"):
        return "idle", "", ""
    if ev == "SessionEnd":
        return "ended", "", ""
    return None


def prune(now):
    for e in os.scandir(SESSIONS):
        try:
            if now - e.stat().st_mtime > KEEP_SECONDS:
                os.remove(e.path)
        except FileNotFoundError:
            pass                             # another hook removed it first


def main():
    d = json.loads(sys.stdin.buffer.read().decode("utf-8-sig", "replace"))
    sid = str(d.get("session_id") or "")
    if not re.fullmatch(r"[\w-]{1,100}", sid):
        return
    os.makedirs(SESSIONS, exist_ok=True)
    p = os.path.join(SESSIONS, sid + ".json")
    cur = {}
    try:
        with open(p, encoding="utf8") as f:
            cur = json.load(f)
    except (FileNotFoundError, ValueError):
        pass                                 # new session, or a half-written file that is replaced now
    ev, now = d.get("hook_event_name", ""), time.time()
    state = next_state(d, cur)
    if state is None:
        return
    cur.update({"id": sid, "status": state[0], "wait_tool": state[1], "wait_agent": state[2], "event": ev, "t": now,
                "cwd": d.get("cwd") or cur.get("cwd", ""), "transcript": d.get("transcript_path") or cur.get("transcript", ""),
                "entry": os.environ.get("CLAUDE_CODE_ENTRYPOINT") or cur.get("entry", "")})
    if ev in ("SessionStart", "UserPromptSubmit"):    # a resumed session may be in another terminal now
        cur["host"] = host_of(processes(), os.getpid())
    if ev == "UserPromptSubmit":
        text = re.sub(r"</?pasted_content[^>]*>", " ", str(d.get("prompt") or "")).strip()
        if text and not text.startswith("<"):    # "<...": task notifications and other injected prompts
            cur["prompt"] = " ".join(text.split())[:PROMPT_CHARS]
    if ev == "SessionEnd":
        cur.pop("prompt", None)
    tmp = "%s.%d.tmp" % (p, os.getpid())
    with open(tmp, "w", encoding="utf8") as f:
        json.dump(cur, f)
    for attempt in range(5):
        try:
            os.replace(tmp, p)
            break
        except PermissionError:              # the collector has the file open
            if attempt == 4:
                os.remove(tmp)
                raise
            time.sleep(0.05)
    if ev in ("SessionStart", "SessionEnd"):
        prune(now)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        # never block Claude: the traceback goes to hook_errors.log
        import traceback
        try:
            big = os.path.isfile(ERRLOG) and os.path.getsize(ERRLOG) > 100000
            with open(ERRLOG, "w" if big else "a", encoding="utf8") as f:
                f.write(time.strftime("%Y-%m-%d %H:%M:%S ") + traceback.format_exc() + "\n")
        except OSError as e:
            sys.stderr.write("SnakeHUD hook: cannot write %s: %s\n" % (ERRLOG, e))
