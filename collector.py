# SnakeHUD collector: scans Claude Code transcripts + hook files, writes hud.json every 2s.
# Everything is scanned once a minute; in between only the active items, new hook files and new outbox folders.
# Sandbox: HUD_STATE = folder that holds sessions\ and stat\; HUD_MUTEX = another lock name (then the snake is never started).
import json, os, sys, time, glob, re, ctypes
HOME = os.path.expanduser("~")
BASE = os.path.dirname(os.path.abspath(__file__))
STATE = os.environ.get("HUD_STATE") or BASE
SESS = os.path.join(STATE, "sessions")
STAT = os.path.join(STATE, "stat")
ERRLOG = os.path.join(BASE, "collector.err")
MUTEX = os.environ.get("HUD_MUTEX", "")
SNAKE = os.path.join(BASE, "snake", "SnakeHud.exe")
SNAKE_MUTEX = "Local\\SnakeHud"
PASS_EVERY, FULL_EVERY = 2.0, 60.0
RECENT_SESSION, RECENT_TASK = 86400, 6 * 3600
CLAUDE_HOME = os.environ.get("HUD_CLAUDE_HOME") or HOME  # holds .claude, .claude-mfg, ...: one per config folder
OUT = os.environ.get("HUD_OUT", os.path.join(BASE, "hud.json"))
PROJ = os.environ.get("HUD_PROJ", os.path.join(HOME, ".claude", "projects"))
OUTBOX = os.environ.get("HUD_OUTBOX", os.path.join(BASE, "outbox"))
USAGE = os.environ.get("HUD_USAGE", os.path.join(HOME, ".claude", "usage-latest.json"))
ONCE = "--once" in sys.argv
AGY_BASE = 45000  # agy's own system prompt is ~45k tokens per run (from its conversation db size)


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


WARM = os.environ.get("HUD_WARM", os.path.join(BASE, "warm"))
_seenq = {}
MC = os.path.join(BASE, "model-cache.json")
_mc = read_json(MC) or {}
_pinfo = {}  # pid -> {"t": creation epoch, "task": task id from the parent agy-run command line or ""}
_cmd = {}    # pid -> command line, for the agy.exe processes already asked about
_ask = {"busy": False, "next": 0}


_names = {}  # pid -> is it agy.exe; forgotten on every full scan, because a pid can be used again


def agy_pids(forget=False):
    """(agy.exe pids, all pids). EnumProcesses is cheap; the program's name is asked only for a pid not seen before."""
    k = ctypes.WinDLL("kernel32", use_last_error=True)
    k.OpenProcess.restype = ctypes.c_void_p
    k.CloseHandle.argtypes = [ctypes.c_void_p]
    k.QueryFullProcessImageNameW.argtypes = [ctypes.c_void_p, ctypes.c_uint32, ctypes.c_wchar_p, ctypes.POINTER(ctypes.c_uint32)]
    ids, got = (ctypes.c_uint32 * 8192)(), ctypes.c_uint32()
    if not k.K32EnumProcesses(ids, ctypes.sizeof(ids), ctypes.byref(got)):
        raise ctypes.WinError(ctypes.get_last_error())
    if forget:
        _names.clear()
    out, name = set(), ctypes.create_unicode_buffer(1024)
    every = set(ids[:got.value // 4])
    for pid in every:
        if pid not in _names:
            yes = False
            h = k.OpenProcess(0x1000, False, pid)  # QUERY_LIMITED_INFORMATION; refused for system processes, never agy
            if h:
                size = ctypes.c_uint32(len(name))
                if k.QueryFullProcessImageNameW(h, 0, name, ctypes.byref(size)):
                    yes = name.value.lower().endswith("\\agy.exe")
                k.CloseHandle(h)
            _names[pid] = yes
        if _names[pid]:
            out.add(str(pid))
    return out, every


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


def open_sessions(full, pids):
    """Ids of the sessions whose Claude process is alive. Claude Code writes <config>/sessions/<pid>.json for each
    open session; only pid, sessionId and procStart are read, and only .json files (never the .key files)."""
    if full or not _config:
        _config[:] = glob.glob(os.path.join(CLAUDE_HOME, ".claude*", "sessions"))
    if full:
        _started.clear()
    alive = set()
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
                alive.add(sid)
    return alive


def _query():
    """Command lines of agy.exe and its parent, asked of PowerShell only when a new agy.exe has appeared."""
    ps = ("$o=@(); Get-CimInstance Win32_Process -Filter \"Name='agy.exe'\" | ForEach-Object { "
          "$pp=Get-CimInstance Win32_Process -Filter ('ProcessId='+$_.ParentProcessId) -ErrorAction SilentlyContinue; "
          "$o += [pscustomobject]@{pid=[string]$_.ProcessId; cmd=[string]$_.CommandLine; "
          "t=[double](([datetimeoffset]$_.CreationDate).ToUnixTimeMilliseconds()/1000); pcmd=[string]$pp.CommandLine} }; "
          "ConvertTo-Json -InputObject @($o) -Compress")
    try:
        import subprocess
        r = subprocess.run(["powershell", "-NoProfile", "-Command", ps],
                           capture_output=True, text=True, timeout=25, creationflags=0x08000000)
        if r.returncode or not r.stdout.strip():
            raise RuntimeError("process query: exit %s %s" % (r.returncode, r.stderr.strip()[:200]))
        for o in json.loads(r.stdout):
            pc = o.get("pcmd") or ""
            m = re.search(r"-TaskId\s+'?\"?(\d+)", pc)
            mt = re.search(r"-Title\s+(?:'([^']*)'|\"([^\"]*)\")", pc)
            ms = re.search(r"-Session\s+'([^']*)'", pc)
            _pinfo[o["pid"]] = {"t": o["t"], "task": m.group(1) if m else "", "title": (mt.group(1) or mt.group(2) or "") if mt else "", "session": ms.group(1) if ms else ""}
            _cmd[o["pid"]] = o["cmd"] or ""
    except Exception as e:
        log("agy query", e)
    finally:
        _ask["next"] = time.time() + 6
        _ask["busy"] = False


_own = {}


def find_owner(pid, needle, paths):
    """Orphaned agy (launcher already exited): the Claude session whose transcript tail mentions this job's title / prompt start."""
    if pid in _own:
        return _own[pid]
    best, bt = "", 0
    if len(needle) >= 12:
        for sid, tp in paths.items():
            try:
                if not tp or not os.path.isfile(tp):
                    continue
                with open(tp, "rb") as f:
                    f.seek(max(0, os.path.getsize(tp) - 900000))
                    txt = f.read().decode("utf8", "ignore")
                    # only a line where the assistant WROTE the text (tool_use), not one that merely displayed it (tool_result)
                    if any(needle in ln and '"tool_use"' in ln and '"tool_result"' not in ln for ln in txt.splitlines()):
                        mt = os.path.getmtime(tp)
                        if mt > bt:
                            best, bt = sid, mt
            except OSError as e:
                log("owner search " + tp, e)
    _own[pid] = best
    return best


def agy_procs(alive):
    """agy.exe processes (pid, cmdline). A new one is looked up by a background thread, so the loop never blocks."""
    for d in (_cmd, _pinfo, _own):
        for pid in [p for p in d if p not in alive]:
            del d[pid]
    if alive - set(_cmd) and not _ask["busy"] and time.time() >= _ask["next"]:
        import threading
        _ask["busy"] = True
        threading.Thread(target=_query, daemon=True).start()
    return sorted(_cmd.items(), key=lambda kv: int(kv[0]))


def mdl(cmd):
    m = re.search(r"--model\s+(\S+)", cmd or "")
    return m.group(1) if m else ""


def _row(**k):
    r = {"session": "", "owner_sid": "", "prog": None, "est": AGY_BASE, "last": "", "elapsed": 0, "auth": False, "quota": False, "age": 0, "model": "", "kind": "warm", "log": ""}
    r.update(k)
    return r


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


def warm_rows(now, procs):
    rows = []
    stream_models = [mdl(c) for _, c in procs if "stream-json" in c]
    for base in glob.glob(os.path.join(WARM, "*")):
        if not os.path.isdir(base):
            continue
        bn = os.path.basename(base)
        acct = bn.upper() if len(bn) <= 2 else "W"
        alive = os.path.isfile(os.path.join(base, "ready"))
        cur = read_json(os.path.join(base, "current.json")) or {}
        model = cur.get("model") or (stream_models[0] if stream_models else "")
        for _, qf, qs in scan(os.path.join(base, "queue")):  # remember queued jobs: an unpatched worker's in-flight job stays visible
            j = read_json(qf, qs) or {}
            jid = str(j.get("id") or os.path.basename(qf)[:-5])
            if (bn, jid) not in _seenq:
                pr = re.sub(r"\s+", " ", str(j.get("prompt") or ""))[:60]
                _seenq[(bn, jid)] = {"title": j.get("title") or pr or "warm job", "owner": str(j.get("owner") or ""), "t": now, "log": j.get("log") or ""}
        done = {n[:-5]: (f, st) for n, f, st in scan(os.path.join(base, "done"))}
        running = set()
        if cur.get("id"):
            jid = str(cur["id"])
            running.add(jid)
            try:
                el = int(now - time.mktime(time.strptime(cur.get("started", ""), "%Y-%m-%dT%H:%M:%S")))
            except (ValueError, OverflowError) as e:
                log("warm start time", e)
                el = 0
            rows.append(_row(id="w" + jid, title=str(cur.get("title") or "warm job")[:60], acct=acct, owner_sid=cur.get("owner") or "", status="running",
                             elapsed=max(0, el), model=model, log=cur.get("log") or ""))
        for (b, jid), q in list(_seenq.items()):
            if b != bn or jid in done or jid in running or not alive or now - q["t"] > 1800:
                continue
            running.add(jid)
            rows.append(_row(id="w" + jid, title=str(q["title"])[:60], acct=acct, owner_sid=q["owner"], status="running", elapsed=int(now - q["t"]), model=model, log=q["log"]))
        for jid, (df, st) in sorted(done.items(), key=lambda kv: -kv[1][1].st_mtime)[:4]:
            mt = st.st_mtime
            if now - mt > 6 * 3600:
                continue
            j = read_json(df, st) or {}
            q = _seenq.get((bn, jid), {})
            ok = str(j.get("status")) == "SUCCESS"
            rows.append(_row(id="w" + jid, title=str(j.get("title") or q.get("title") or "warm job " + jid)[:60], acct=acct, owner_sid=q.get("owner", ""),
                             status="done" if ok else "failed", prog=1.0 if ok else None, elapsed=int(float(j.get("seconds") or 0)), age=int(now - mt), model=j.get("model") or model))
        if alive and not running:
            rows.append(_row(id="wk-" + bn, title="warm worker %s (waiting for jobs)" % bn, acct=acct, status="idle", est=0, age=99999, model=model, kind="worker"))
    return rows


def single_instance():
    if ONCE:
        return True
    k = ctypes.WinDLL("kernel32", use_last_error=True)
    k.CreateMutexW.restype = ctypes.c_void_p
    k.CreateMutexW(None, False, MUTEX or "Global\\TronHudCollector")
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


def words(s):
    return set(re.findall(r"[a-z0-9]{4,}", (s or "").lower()))


_paths = {}                                             # session id -> transcript written in the last day
_box = {"full": 0, "mtime": 0, "known": set(), "active": set(), "results": []}


def scan_transcripts(now):
    _paths.clear()
    for p in glob.glob(os.path.join(PROJ, "*", "*.jsonl")):
        try:
            if now - os.path.getmtime(p) <= RECENT_SESSION:
                _paths[os.path.basename(p)[:-6]] = p
        except OSError as e:
            log("transcript " + p, e)


def task_time(d):
    """When the task folder was last used (its log, else meta.json); None without meta.json."""
    try:
        meta = os.stat(os.path.join(d, "meta.json")).st_mtime
    except FileNotFoundError:
        return None
    try:
        return os.stat(os.path.join(d, "agy.log")).st_mtime
    except FileNotFoundError:
        return meta


def scan_outbox(now, full):
    """The task folders to look at: all recent ones on a full scan, in between those plus folders that are new."""
    try:
        mtime = os.stat(OUTBOX).st_mtime_ns
        if full or mtime != _box["mtime"]:
            dirs, results = set(), []
            with os.scandir(OUTBOX) as it:
                for e in it:
                    if e.is_dir():
                        dirs.add(e.name)
                    elif e.name.lower().startswith("result-") and e.name.lower().endswith(".md"):
                        results.append(e.name.lower())
            if full:
                active = set()
                for tid in dirs:
                    lm = task_time(os.path.join(OUTBOX, tid))
                    if lm is not None and now - lm <= RECENT_TASK:
                        active.add(tid)
            else:
                active = _box["active"] | (dirs - _box["known"])
            _box.update({"mtime": mtime, "known": dirs, "active": active, "results": results})
    except FileNotFoundError:
        return []
    except OSError as e:
        log("outbox", e)
    return sorted(_box["active"], key=str.lower)


_tails = {}


def log_tail(path, st):
    key = (st.st_mtime_ns, st.st_size)
    hit = _tails.get(path)
    if not hit or hit[0] != key:
        with open(path, "rb") as f:
            f.seek(max(0, st.st_size - 6000))
            hit = _tails[path] = (key, f.read().decode("utf8", "ignore"))
    return hit[1]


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
        agy, pids = agy_pids(full)
    except OSError as e:
        log("process snapshot", e)
        agy, pids = set(), set()
    running = open_sessions(full, pids)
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
        sj_any = read_json(os.path.join(STAT, sid + ".json")) or {}  # written by the status line
        ctx_pct = (sj_any.get("context_window") or {}).get("used_percentage")
        sj = sj_any if (fresh == 0 and out == 0) else None  # real tokens when no transcript is on disk
        if sj:
            cw = sj.get("context_window") or {}
            fresh = cw.get("total_input_tokens") or 0
            out = cw.get("total_output_tokens") or 0
            cu = cw.get("current_usage") or {}
            st["ctx"] = (cu.get("input_tokens") or 0) + (cu.get("cache_read_input_tokens") or 0) + (cu.get("cache_creation_input_tokens") or 0)
            if not st["model"]:
                st["model"] = sj.get("model") or ""
            if sj.get("t", 0) >= midnight:
                today_fresh += fresh
                today_out += out
        # a long job writes nothing for minutes: it is working as long as its Claude process is alive
        working = (hs == "working" and (age < 300 or sid in running)) or age < 10
        attention = hs == "attention" and "permission" in (h or {}).get("message", "").lower() and age < 3600
        cwd = st["cwd"] or (h or {}).get("cwd", "")
        low = cwd.lower()
        auto_run = (st["entry"] not in ("cli", "")) or "\\temp\\" in low or ("whatsapp" in low and (not h or (h.get("prompt") or "").startswith("You are")))
        proj_name = os.path.basename(cwd.rstrip("\\/")) or cwd
        hp = (h or {}).get("prompt", "")
        hp = "" if hp.startswith("<") else hp
        title = st["title"] or hp or st["first"] or (proj_name + " session")
        status = "attention" if attention else ("working" if working else "idle")
        event = (h or {}).get("event", "")
        finished = event == "Stop" or (event == "Notification" and "permission" not in (h or {}).get("message", "").lower())
        since = max(0, int(now - (h or {}).get("t", mt)))
        item = {"id": sid, "title": title[:70], "sub": (st["last"] or (h or {}).get("prompt", ""))[:90], "cwd": cwd,
                "proj": os.path.basename(cwd.rstrip("\\/")) or cwd, "status": status, "age": int(age),
                "model": st["model"].replace("claude-", ""), "fresh": fresh, "out": out, "cache": cr, "ctx": st.get("ctx", 0),
                "hooked": bool(h), "auto": auto_run, "entry": st["entry"],
                "ctx_pct": ctx_pct, "since": since, "finished": finished}
        (auto if auto_run else sessions).append(item)
    sessions.sort(key=lambda s: (s["status"] == "idle", s["age"]))
    auto = [a for a in auto if a["status"] != "idle"]
    anti, anti_est = [], 0
    procs = agy_procs(agy)
    claimed = set()
    for tid in scan_outbox(now, full):
        d = os.path.join(OUTBOX, tid)
        mp = os.path.join(d, "meta.json")
        lg = os.path.join(d, "agy.log")
        try:
            lm = task_time(d)
        except OSError as e:
            log("task " + tid, e)
            continue
        if lm is None or now - lm > RECENT_TASK:
            continue
        meta = read_json(mp) or {}
        try:
            st_ep = time.mktime(time.strptime(meta.get("started", ""), "%Y-%m-%dT%H:%M:%S"))
        except (ValueError, OverflowError, TypeError):
            st_ep = 0                       # no start time in meta.json
        cand = []
        live = False  # a running agy.exe belongs to this task: parent agy-run -TaskId, outbox path in cmdline, or started within 20s of the task
        for pid, c in procs:
            pi = _pinfo.get(pid, {})
            same_title = (not pi.get("title")) or pi["title"].strip().lower() == str(meta.get("title", "")).strip().lower()
            if (pi.get("task") == tid and same_title) or (st_ep and pid not in claimed and not pi.get("task") and abs(pi.get("t", 0) - st_ep) <= 20):
                cand.append(pid)
                live = True
        tail = ""
        try:
            tail = log_tail(lg, os.stat(lg))
        except FileNotFoundError:
            tail = ""
        except OSError as e:
            log("tail " + lg, e)
        m = re.search(r"agy exited code (\d+)", tail)
        res = [n for n, _, _ in scan(d, ".md") if n.lower().startswith("result")] + [n for n in _box["results"] if n.startswith("result-%s" % tid.lower())]
        if m:
            status = "done" if m.group(1) == "0" else "failed"
        elif res:
            status = "done"
        elif live or now - lm < 240:
            status = "running"
        else:
            status = "stalled"
        if status not in ("done", "failed"):
            claimed.update(cand)  # a finished task must not hide a live process that merely started at the same time
        prog = None
        pp = os.path.join(d, "progress.txt")
        if os.path.isfile(pp):
            mm = re.search(r"(\d+)\s*/\s*(\d+)", open(pp, encoding="utf8", errors="ignore").read())
            if mm and int(mm.group(2)):
                prog = min(1.0, int(mm.group(1)) / int(mm.group(2)))
        if status == "done":
            prog = 1.0
        size = 0
        for fn in ("brief.md", "agy.log"):
            try:
                size += os.path.getsize(os.path.join(d, fn))
            except OSError:
                pass
        est = AGY_BASE + size // 4
        anti_est += est
        last = ""
        for l in reversed(tail.splitlines()):
            l = re.sub(r"[\*`#]", "", l).strip()
            if len(l) > 15 and not re.search(r"CategoryInfo|FullyQualified|NativeCommand|^\+|b-inner|started task|agy exited", l):
                last = l[:90]
                break
        el = 0
        try:
            el = int((lm if status != "running" else now) - time.mktime(time.strptime(meta.get("started", ""), "%Y-%m-%dT%H:%M:%S")))
        except (ValueError, OverflowError, TypeError):
            pass  # no start time in meta.json: elapsed stays 0
        anti.append({"id": tid, "title": (meta.get("title") or "anti task")[:60], "acct": (meta.get("account") or "a").upper(),
                     "session": meta.get("session", ""), "owner_sid": meta.get("owner") or "", "status": status, "prog": prog, "est": est, "last": last, "elapsed": max(0, el),
                     "auth": bool(re.search(r"not logged into|UNAUTHENTICATED", tail)),
                     "quota": bool(re.search(r"RESOURCE_EXHAUSTED|quota", tail, re.I)), "age": int(now - lm),
                     "model": next((mdl(c) for _, c in procs if ("outbox\%s\\" % tid) in c), "") or meta.get("model") or _mc.get(tid, ""), "kind": "task", "log": ""})
        if anti[-1]["model"] and _mc.get(tid) != anti[-1]["model"]:
            _mc[tid] = anti[-1]["model"]
            try:
                with open(MC, "w") as f:
                    json.dump(_mc, f)
            except OSError as e:
                log("model cache", e)
    anti.extend(warm_rows(now, procs))
    for pid, c in procs:  # direct agy runs started outside agy-run / the warm worker
        if "stream-json" in c or pid in claimed:
            continue
        m = re.search(r'-p\s+"?([^"]{0,200})', c)
        if m:
            pi = _pinfo.get(pid, {})
            r = _row(id="p" + pid, title=(pi.get("title") or re.sub(r"\s+", " ", m.group(1)))[:60], acct="?", status="running", model=mdl(c), kind="raw")
            r["session"] = pi.get("session", "")
            r["owner_sid"] = find_owner(pid, (pi.get("title") or re.sub(r"\s+", " ", m.group(1))[:60]).strip(), paths)
            if pi.get("t"):
                r["elapsed"] = max(0, int(now - pi["t"]))
            anti.append(r)
    anti.sort(key=lambda a: (a["status"] not in ("running", "stalled"), a["age"]))
    for a in anti:
        aw = words(a["session"])
        best, bs = None, 0
        for s in sessions:
            sc = len(aw & words(s["title"] + " " + s["cwd"] + " " + s["sub"]))
            if sc > bs or (sc == bs and sc > 0 and best and s["age"] < best["age"]):
                best, bs = s, sc
        a["owner"] = best["id"] if best and bs > 0 else ""
        if a.get("owner_sid") and any(s["id"] == a["owner_sid"] for s in sessions + auto):
            a["owner"] = a["owner_sid"]  # exact owner stamped by agy-run.ps1
    usage = read_json(USAGE) or {}
    work = sum(1 for s in sessions + auto if s["status"] == "working") + sum(1 for a in anti if a["status"] == "running")
    return {"t": now, "usage": {"session": usage.get("session"), "week": usage.get("week"), "age": int(now - usage.get("t", now))},
            "sessions": sessions, "auto": auto, "anti": anti,
            "totals": {"fresh_today": today_fresh, "out_today": today_out, "anti_est": anti_est, "sessions": len(sessions), "working": work}}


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
