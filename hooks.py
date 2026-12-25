# Adds (or with "remove" takes out) the SnakeHUD session hooks in Claude Code's settings.json
# ($CLAUDE_CONFIG_DIR, else ~/.claude). Backs the file up first and never touches other hooks.
# A SnakeHUD hook can never block Claude: it runs python directly (no shell), and the inline code
# swallows everything, so a moved or deleted file ends with exit code 0.
import json, os, re, shutil, sys, time

# ---- CONFIG ----
HERE = os.path.dirname(os.path.abspath(__file__))
STATE = os.path.join(os.environ.get("LOCALAPPDATA") or os.path.expanduser("~/AppData/Local"), "SnakeHUD")
HOOK = os.path.join(STATE, "session_hook.py")
INSTALLED = os.path.join(STATE, "installed.json")    # settings files we wrote to, so "remove" finds them all
MARK = "SnakeHUD-hook"
TIMEOUT = 5
EVENTS = {                                           # event -> matcher ("" = all)
    "SessionStart": "", "UserPromptSubmit": "", "PreToolUse": "AskUserQuestion|ExitPlanMode",
    "PermissionRequest": "", "PostToolUse": "", "PostToolUseFailure": "", "PostToolBatch": "",
    "Elicitation": "", "ElicitationResult": "", "Notification": "", "Stop": "", "StopFailure": "",
    "Interrupt": "", "SessionEnd": "",
}
OLD_COMMAND = re.compile(r'^"[^"]*python[^"/\\]*" "(.+)[/\\]session_hook\.py"$', re.I)


def settings_path():
    home = os.environ.get("CLAUDE_CONFIG_DIR") or os.path.expanduser("~/.claude")
    return os.path.abspath(os.path.join(home, "settings.json"))


def entry():
    exe = getattr(sys, "_base_executable", "") or sys.executable
    code = ("try:\n import runpy; runpy.run_path(%r, run_name='__main__')\n"
            "except BaseException:\n pass\n# %s" % (HOOK.replace("\\", "/"), MARK))
    return {"type": "command", "command": exe.replace("\\", "/"), "args": ["-I", "-S", "-c", code], "timeout": TIMEOUT}


def is_ours(h):
    """A hook written by this or an earlier SnakeHUD, from any folder."""
    if any(MARK in str(a) for a in h.get("args") or []):
        return True
    m = OLD_COMMAND.match(str(h.get("command", "")))
    if not m:
        return False
    folder = m.group(1)
    if "snakehud" in folder.lower() or os.path.normcase(os.path.abspath(folder)) == os.path.normcase(HERE):
        return True
    try:
        with open(os.path.join(folder, "hooks.py"), encoding="utf8", errors="replace") as f:
            return "SnakeHUD" in f.read()
    except OSError:
        return False


def read_settings(path):
    if not os.path.exists(path):
        return {}
    with open(path, encoding="utf-8-sig") as f:
        cfg = json.loads(f.read() or "{}")
    if not isinstance(cfg, dict) or not isinstance(cfg.get("hooks", {}), dict):
        raise ValueError("not a settings object")
    return cfg


def change(path, add):
    cfg = read_settings(path)
    before = json.dumps(cfg, sort_keys=True)
    hooks = cfg.get("hooks", {})
    for ev in list(hooks):
        groups, touched = [], False
        for g in hooks[ev]:
            mine = [h for h in g.get("hooks", []) if is_ours(h)]
            if mine:
                touched = True
                rest = [h for h in g["hooks"] if h not in mine]
                if rest:
                    groups.append(dict(g, hooks=rest))
            else:
                groups.append(g)
        if touched:
            if groups:
                hooks[ev] = groups
            else:
                del hooks[ev]
    if add:
        for ev, matcher in EVENTS.items():
            group = {"matcher": matcher} if matcher else {}
            group["hooks"] = [entry()]
            hooks.setdefault(ev, []).append(group)
    if hooks:
        cfg["hooks"] = hooks
    else:
        cfg.pop("hooks", None)
    if json.dumps(cfg, sort_keys=True) == before:
        return False
    real = os.path.realpath(path)
    os.makedirs(os.path.dirname(real), exist_ok=True)
    if os.path.exists(real):
        shutil.copyfile(real, real + ".bak-snakehud-" + time.strftime("%Y%m%d%H%M%S"))
    with open(real + ".tmp", "w", encoding="utf-8") as f:
        json.dump(cfg, f, indent=2, ensure_ascii=False)
    os.replace(real + ".tmp", real)
    return True


def installed():
    try:
        with open(INSTALLED, encoding="utf8") as f:
            return [p for p in json.load(f) if isinstance(p, str)]
    except FileNotFoundError:
        return []
    except ValueError as e:
        print("Ignoring unreadable %s: %s" % (INSTALLED, e))
        return []


def main(argv):
    remove = argv == ["remove"]
    if argv and not remove:
        print("usage: hooks.py [remove]")
        return 2
    current = settings_path()
    # session files that earlier versions kept beside the program (they hold prompt text)
    shutil.rmtree(os.path.join(HERE, "sessions"), ignore_errors=True)
    if not remove:
        os.makedirs(STATE, exist_ok=True)
        shutil.copyfile(os.path.join(HERE, "session_hook.py"), HOOK)
    paths = list(dict.fromkeys([current] + installed())) if remove else [current]
    failed = []
    for path in paths:
        try:
            if change(path, not remove):
                print("SnakeHUD hooks", "removed from" if remove else "added to", path)
            else:
                print("Nothing to change in", path)
        except (OSError, ValueError, TypeError, AttributeError) as e:
            print("NOT changed, cannot process %s: %s" % (path, e))
            failed.append(path)
    if failed:
        return 1
    if remove:
        shutil.rmtree(os.path.join(STATE, "sessions"), ignore_errors=True)
        # hud.json holds session titles
        for p in (HOOK, INSTALLED, os.path.join(STATE, "hook_errors.log"), os.path.join(HERE, "hud.json"), os.path.join(HERE, "hud.json.tmp")):
            if os.path.exists(p):
                os.remove(p)
    else:
        known = list(dict.fromkeys(installed() + [current]))    # read before the file is opened for writing
        with open(INSTALLED, "w", encoding="utf8") as f:
            json.dump(known, f)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
