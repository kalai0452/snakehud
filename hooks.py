# Adds (or with "remove" takes out) the SnakeHUD session hooks in ~/.claude/settings.json. Backs the file up first.
import json, os, shutil, sys, time
S = os.path.expanduser("~/.claude/settings.json")
HOOK = os.path.join(os.path.dirname(os.path.abspath(__file__)), "session_hook.py").replace("\\", "/")
CMD = '"%s" "%s"' % (sys.executable.replace("\\", "/"), HOOK)
EVENTS = ["SessionStart", "UserPromptSubmit", "Stop", "SessionEnd", "Notification"]
remove = sys.argv[1:] == ["remove"]
cfg = {}
if os.path.exists(S):
    shutil.copyfile(S, S + ".bak-snakehud-" + time.strftime("%Y%m%d%H%M%S"))
    cfg = json.loads(open(S, encoding="utf-8-sig").read() or "{}")
hooks = cfg.setdefault("hooks", {})
for ev in EVENTS:
    arr = [g for g in hooks.get(ev, []) if not any(HOOK in h.get("command", "") for h in g.get("hooks", []))]
    if not remove:
        arr.append({"hooks": [{"type": "command", "command": CMD, "timeout": 5}]})
    if arr:
        hooks[ev] = arr
    else:
        hooks.pop(ev, None)
os.makedirs(os.path.dirname(S), exist_ok=True)
with open(S, "w", encoding="utf-8") as f:
    json.dump(cfg, f, indent=2)
print("SnakeHUD hooks", "removed" if remove else "added", "in", S)
