# SnakeHUD collector: scans Claude Code transcripts + hook files, writes hud.json every 2s.
# Everything is scanned once a minute; in between only the active items and new hook files.
# Sandbox: HUD_STATE = folder that holds sessions\; HUD_MUTEX = another lock name (then the snake is never started).
import json, os, sys, time, glob, ctypes
HOME = os.path.expanduser("~")
BASE = os.path.dirname(os.path.abspath(__file__))
# the same folder hooks.py installs the hook into
STATE = os.environ.get("HUD_STATE") or os.path.join(os.environ.get("LOCALAPPDATA") or os.path.join(HOME, "AppData", "Local"), "SnakeHUD")
SESS = os.path.join(STATE, "sessions")
ERRLOG = os.path.join(BASE, "collector.err")
MUTEX = os.environ.get("HUD_MUTEX", "")
SNAKE = os.path.join(BASE, "snake", "SnakeHud.exe")
SNAKE_MUTEX = "Local\\SnakeHud"
PASS_EVERY, FULL_EVERY = 2.0, 60.0
RECENT_SESSION = 86400
STUCK_SECONDS = 3600  # "working" with a silent transcript and no status from Claude Code: give up after this
CONFIG_DIR = os.environ.get("CLAUDE_CONFIG_DIR") or os.path.join(HOME, ".claude")
CLAUDE_HOME = os.environ.get("HUD_CLAUDE_HOME") or HOME  # holds .claude, .claude-x, ...: one per config folder
OUT = os.environ.get("HUD_OUT", os.path.join(BASE, "hud.json"))
PROJ = os.environ.get("HUD_PROJ", os.path.join(CONFIG_DIR, "projects"))
USAGE = os.environ.get("HUD_USAGE", os.path.join(CONFIG_DIR, "usage-latest.json"))
ONCE = "--once" in sys.argv
# entrypoints of scripted runs (claude -p, Agent SDK, CI); cli, claude-vscode, claude-desktop are a person
AUTO_ENTRIES = ("sdk-", "mcp", "claude-code-github-action")
WAITING_FOR_YOU = ("permission prompt", "input needed", "sandbox request", "worker request")


_logged = {}


def log(where, e):
    """collector.err; the same line at most once in 10 minutes."""
    line = "%s: %r" % (where, e)
    now = time.time()
    if now - _logged.get(line, 0) < 600:
        return
    _logged[line] = now
    try:
        with open(ERRLOG, "a", encoding="utf8") as f:
            f.write("%s %s\n" % (time.ctime(), line))
    except OSError as io:
        print("collector: cannot write collector.err: %s; %s" % (io, line), file=sys.stderr)


_jc = {}


def read_json(p, st=None):
    """A JSON file, parsed again only when its write time or size changed. None if missing or unreadable."""
    try:
        st = st or os.stat(p)
        key = (st.st_mtime_ns, st.st_size)
        hit = _jc.get(p)
        if hit and hit[0] == key:
            return hit[1]
        with open(p, encoding="utf-8-sig") as f:
            v = json.load(f)
        _jc[p] = (key, v)
        return v
    except FileNotFoundError:
        return None
    except (OSError, ValueError) as e:
        log("read " + p, e)
        return None


_started = {}  # pid -> creation time (FILETIME, as text); forgotten on every full scan
_config = []   # the config folders, listed on every full scan


def creation_time(pid):
    k = ctypes.WinDLL("kernel32", use_last_error=True)
    k.OpenProcess.restype = ctypes.c_void_p
    k.CloseHandle.argtypes = [ctypes.c_void_p]
    k.GetProcessTimes.argtypes = [ctypes.c_void_p] + [ctypes.POINTER(ctypes.c_uint64)] * 4
    h = k.OpenProcess(0x1000, False, pid)
    if not h:
        return ""
    t = [ctypes.c_uint64() for _ in range(4)]
    ok = k.GetProcessTimes(h, *[ctypes.byref(x) for x in t])
    k.CloseHandle(h)
    return str(t[0].value) if ok else ""


def all_pids():
    k = ctypes.WinDLL("kernel32", use_last_error=True)
    ids, got = (ctypes.c_uint32 * 8192)(), ctypes.c_uint32()
    if not k.K32EnumProcesses(ids, ctypes.sizeof(ids), ctypes.byref(got)):
        raise ctypes.WinError(ctypes.get_last_error())
    return set(ids[:got.value // 4])


def open_sessions(full, pids, more=()):
    """{session id: (status, waitingFor, when)} of the sessions whose Claude process is alive. Claude Code writes
    <config>/sessions/<pid>.json for each open session; only .json files are read (never the .key files).
    more: config folders seen in hook files."""
    if full or not _config:
        found = glob.glob(os.path.join(CLAUDE_HOME, ".claude*", "sessions"))
        found += [os.path.join(c, "sessions") for c in [CONFIG_DIR, *more]]
        _config[:] = sorted({os.path.normcase(os.path.abspath(f)) for f in found})
    if full:
        _started.clear()
    alive = {}
    for folder in _config:
        for _, path, st in scan(folder):
            j = read_json(path, st)
            if not isinstance(j, dict):
                continue
            pid, sid, start = j.get("pid"), j.get("sessionId"), str(j.get("procStart") or "")
            if not sid or not isinstance(pid, int) or pid not in pids:
                continue
            if pid not in _started:
                _started[pid] = creation_time(pid)
            if start and _started[pid] == start:  # a pid can be used again by another program
                when = j.get("statusUpdatedAt")
                alive[sid] = (str(j.get("status") or ""), str(j.get("waitingFor") or ""), when / 1000 if isinstance(when, (int, float)) else 0)
    return alive


def scan(folder, suffix=".json"):
    """(name, path, stat) for the files of a folder, sorted by name."""
    try:
        with os.scandir(folder) as it:
            return sorted((e.name, e.path, e.stat()) for e in it if e.name.lower().endswith(suffix) and not e.name.startswith("."))
    except FileNotFoundError:
        return []
    except OSError as e:
        log("list " + folder, e)
        return []


def single_instance():
    if ONCE:
        return True
    k = ctypes.WinDLL("kernel32", use_last_error=True)
    k.CreateMutexW.restype = ctypes.c_void_p
    k.CreateMutexW(None, False, MUTEX or "Local\\SnakeHudCollector")
    return ctypes.get_last_error() != 183


files = {}


def parse_ts(s):
    try:
        return time.mktime(time.strptime(s[:19], "%Y-%m-%dT%H:%M:%S")) - time.timezone
    except Exception:
        return 0


def update_file(path):
    st = files.setdefault(path, {"off": 0, "msgs": {}, "title": "", "first": "", "last": "", "cwd": "", "model": "", "entry": ""})
    try:
        size = os.path.getsize(path)
    except OSError:
        return st
    if size < st["off"]:
        st.update({"off": 0, "msgs": {}})
        st.pop("sum", None)
    if size == st["off"]:
        return st
    with open(path, "rb") as f:
        f.seek(st["off"])
        data = f.read()
    cut = data.rfind(b"\n")
    if cut < 0:
        return st
    st["off"] += cut + 1
    st.pop("sum", None)
    for line in data[:cut].split(b"\n"):
        if not line.strip():
            continue
        try:
            o = json.loads(line)
        except Exception:
            continue
        t = o.get("type")
        if t == "assistant":
            m = o.get("message") or {}
            u = m.get("usage")
            if u:
                mid = m.get("id") or o.get("uuid")
                st["msgs"][mid] = (parse_ts(o.get("timestamp", "")), u.get("input_tokens", 0) or 0, u.get("output_tokens", 0) or 0,
                                   u.get("cache_read_input_tokens", 0) or 0, u.get("cache_creation_input_tokens", 0) or 0)
                st["ctx"] = (u.get("input_tokens", 0) or 0) + (u.get("cache_read_input_tokens", 0) or 0) + (u.get("cache_creation_input_tokens", 0) or 0)
            if m.get("model"):
                st["model"] = m["model"]
            if o.get("cwd"):
                st["cwd"] = o["cwd"]
        elif t == "ai-title" and o.get("aiTitle"):
            st["title"] = o["aiTitle"]
        elif t == "last-prompt" and o.get("lastPrompt"):
            st["last"] = str(o["lastPrompt"])[:140]
        elif t == "user":
            if o.get("entrypoint"):
                st["entry"] = o["entrypoint"]
            if o.get("cwd") and not st["cwd"]:
                st["cwd"] = o["cwd"]
            c = (o.get("message") or {}).get("content")
            if not st["first"] and isinstance(c, str) and c.strip() and not c.lstrip().startswith("<") and not o.get("isMeta"):
                st["first"] = c.strip()[:140]
    return st


def totals(st, midnight):
    """fresh, out, cache read, today's fresh, today's out."""
    hit = st.get("sum")
    if not hit or hit[0] != midnight:
        v = st["msgs"].values()
        hit = st["sum"] = (midnight, (sum(m[1] + m[4] for m in v), sum(m[2] for m in v), sum(m[3] for m in v),
                                      sum(m[1] + m[4] for m in v if m[0] >= midnight), sum(m[2] for m in v if m[0] >= midnight)))
    return hit[1]


_paths = {}                                             # session id -> transcript written in the last day
_box = {"full": 0}


def config_of(transcript):
    """<config>/projects/<folder>/<id>.jsonl -> <config>, else ""."""
    projects = os.path.dirname(os.path.dirname(transcript or ""))
    return os.path.dirname(projects) if os.path.basename(projects).lower() == "projects" else ""


def session_state(h, reg, mt, now):
    """(attention | working | idle, since when) from the hook file, Claude Code's own status and the transcript time.
    Claude Code's status wins when it is newer than the last hook: it sees an approval or Esc that no hook reports."""
    hs, t = (h or {}).get("status", ""), (h or {}).get("t", 0)
    rs, why, rt = reg or ("", "", 0)
    if rs == "waiting" and why in WAITING_FOR_YOU and rt >= t - 2:
        return "attention", rt or t
    if rs == "busy" and (rt > t + 1 or not h):
        return "working", rt or mt
    if rs == "idle" and rt > t + 1:
        return "idle", rt
    if hs == "attention" and (reg is not None or now - t < STUCK_SECONDS):
        return "attention", t
    if hs == "working":
        quiet = now - max(mt, t)
        if rs == "busy" or quiet < (STUCK_SECONDS if reg is not None else 300):
            return "working", t
    if not h and now - mt < 10 and rs != "idle":
        return "working", mt
    return "idle", t or mt


def scan_transcripts(now):
    _paths.clear()
    for p in glob.glob(os.path.join(PROJ, "*", "*.jsonl")):
        try:
            if now - os.path.getmtime(p) <= RECENT_SESSION:
                _paths[os.path.basename(p)[:-6]] = p
        except OSError as e:
            log("transcript " + p, e)


def build():
    now = time.time()
    full = now - _box["full"] >= FULL_EVERY
    if full:
        _box["full"] = now
        scan_transcripts(now)
    hooks = {}
    for _, p, ps in scan(SESS):
        j = read_json(p, ps)
        if j and j.get("id"):
            hooks[j["id"]] = j
    sessions, auto, today_fresh, today_out = [], [], 0, 0
    try:
        pids = all_pids()
    except OSError as e:
        log("process snapshot", e)
        pids = set()
    running = open_sessions(full, pids, {c for c in (config_of(h.get("transcript")) for h in hooks.values()) if c})
    midnight = time.mktime(time.strptime(time.strftime("%Y-%m-%d"), "%Y-%m-%d"))
    paths = dict(_paths)
    for hid, hh in hooks.items():
        tp = hh.get("transcript") or ""
        if hid not in paths and (full or now - hh.get("t", 0) <= RECENT_SESSION):
            paths[hid] = tp if tp and os.path.isfile(tp) else ""
            if paths[hid] and now - os.path.getmtime(tp) <= RECENT_SESSION:
                _paths[hid] = tp
    for sid, p in paths.items():
        try:
            mt = os.path.getmtime(p) if p else hooks[sid].get("t", 0)
        except (OSError, KeyError):
            continue
        h = hooks.get(sid)
        age = now - mt
        if age > 86400:
            continue
        hs = (h or {}).get("status", "")
        ended = hs == "ended" and mt <= (h or {}).get("t", 0) + 5
        if ended:
            continue
        if not h and age > 3 * 3600:
            continue
        if h and age > 12 * 3600:
            continue
        st = update_file(p) if p else {"msgs": {}, "title": "", "first": "", "last": "", "cwd": "", "model": "", "entry": ""}
        fresh, out, cr, day_fresh, day_out = totals(st, midnight)
        today_fresh += day_fresh
        today_out += day_out
        # a long job writes nothing for minutes: the hooks and Claude Code's own status decide, not the file time
        status, changed = session_state(h, running.get(sid), mt, now)
        cwd = st["cwd"] or (h or {}).get("cwd", "")
        entry = st["entry"] or (h or {}).get("entry", "")
        auto_run = entry.startswith(AUTO_ENTRIES)
        proj_name = os.path.basename(cwd.rstrip("\\/")) or cwd
        hp = (h or {}).get("prompt", "")
        hp = "" if hp.startswith("<") else hp
        title = st["title"] or hp or st["first"] or (proj_name + " session")
        finished = status == "idle" and (h or {}).get("event", "") in ("Stop", "Notification")
        since = max(0, int(now - changed))
        item = {"id": sid, "title": title[:70], "sub": (st["last"] or (h or {}).get("prompt", ""))[:90], "cwd": cwd,
                "proj": os.path.basename(cwd.rstrip("\\/")) or cwd, "status": status, "age": int(age),
                "model": st["model"].replace("claude-", ""), "fresh": fresh, "out": out, "cache": cr, "ctx": st.get("ctx", 0),
                "hooked": bool(h), "auto": auto_run, "entry": entry,
                "ctx_pct": None, "since": since, "finished": finished}
        (auto if auto_run else sessions).append(item)
    sessions.sort(key=lambda s: (s["status"] == "idle", s["age"]))
    auto = [a for a in auto if a["status"] != "idle"]
    usage = read_json(USAGE) or {}
    work = sum(1 for s in sessions + auto if s["status"] == "working")
    # "anti" stays as an empty list: the snake's reader (snake\Data.cs) knows the key
    return {"t": now, "usage": {"session": usage.get("session"), "week": usage.get("week"), "age": int(now - usage.get("t", now))},
            "sessions": sessions, "auto": auto, "anti": [],
            "totals": {"fresh_today": today_fresh, "out_today": today_out, "anti_est": 0, "sessions": len(sessions), "working": work}}


_snake = {"started": 0, "seen": 0, "quick": 0}


def snake_running():
    k = ctypes.WinDLL("kernel32")
    k.OpenMutexW.restype = ctypes.c_void_p
    k.CloseHandle.argtypes = [ctypes.c_void_p]
    h = k.OpenMutexW(0x00100000, False, SNAKE_MUTEX)  # SYNCHRONIZE
    if h:
        k.CloseHandle(h)
    return bool(h)


def keep_snake():
    """Start the snake if it is not there: at most every 30 s, and give up after 5 quick deaths in a row."""
    now = time.time()
    if snake_running():
        _snake["seen"] = now
        return
    if now - _snake["started"] < 30 or _snake["quick"] >= 5:
        return
    if _snake["started"]:
        _snake["quick"] = _snake["quick"] + 1 if _snake["seen"] - _snake["started"] < 60 else 0
        if _snake["quick"] >= 5:
            log("snake", "died 5 times soon after its start, not started again (see crash.log)")
            return
    _snake["started"] = now
    if not os.path.isfile(SNAKE):
        log("snake", "missing " + SNAKE)
        return
    import subprocess
    subprocess.Popen([SNAKE], cwd=BASE, close_fds=True)


def write(d):
    tmp = OUT + ".tmp"
    with open(tmp, "w", encoding="utf8") as f:
        json.dump(d, f)
    for i in range(5):
        try:
            os.replace(tmp, OUT)
            return
        except PermissionError:
            if i == 4:
                raise
            time.sleep(0.2)


def main():
    if not single_instance():
        return
    while True:
        start = time.time()
        try:
            write(build())
        except Exception as e:
            log("pass", e)
        if ONCE:
            return
        if not MUTEX:
            try:
                keep_snake()
            except OSError as e:
                log("snake start", e)
        time.sleep(max(0.2, PASS_EVERY - (time.time() - start)))


if __name__ == "__main__":
    main()
