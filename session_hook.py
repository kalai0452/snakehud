# Claude Code hook: registers EVERY session with the Tron HUD. Never blocks, never prints.
import sys, json, os, time
try:
    d = json.load(sys.stdin)
    sid = d.get("session_id") or ""
    if sid:
        ev = d.get("hook_event_name", "")
        base = os.path.join(os.path.dirname(os.path.abspath(__file__)), "sessions")
        os.makedirs(base, exist_ok=True)
        p = os.path.join(base, sid + ".json")
        try:
            cur = json.load(open(p, encoding="utf8"))
        except Exception:
            cur = {}
        status = {"SessionStart": "idle", "UserPromptSubmit": "working", "Stop": "idle",
                  "SessionEnd": "ended", "Notification": "attention"}.get(ev, cur.get("status", "idle"))
        cur.update({"id": sid, "cwd": d.get("cwd", cur.get("cwd", "")), "transcript": d.get("transcript_path", cur.get("transcript", "")),
                    "status": status, "event": ev, "t": time.time(), "ppid": os.getppid()})
        if ev == "UserPromptSubmit":
            pr = (d.get("prompt") or "").strip()
            if pr and not pr.startswith("<"):  # skip task-notification / system-injected prompts
                cur["prompt"] = pr[:160]
        if ev == "Notification":
            cur["message"] = (d.get("message") or "")[:160]
        tmp = p + ".tmp"
        json.dump(cur, open(tmp, "w", encoding="utf8"))
        os.replace(tmp, p)
except Exception:
    # fail loud but never block Claude: append the traceback to hook_errors.log
    import traceback
    try:
        with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "hook_errors.log"), "a", encoding="utf8") as f:
            f.write(time.strftime("%Y-%m-%d %H:%M:%S ") + traceback.format_exc() + chr(10))
    except OSError as e:
        print("tron session_hook: cannot write log: %s" % e, file=sys.stderr)
sys.exit(0)
