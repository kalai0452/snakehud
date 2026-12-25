# Tests for the hook, the installer and the state rules. Standard library only; everything runs in a temporary home.
#   python tests\test_hooks.py
import json, os, shutil, subprocess, sys, tempfile, time, unittest

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OTHER = {"type": "command", "command": '"C:/x/python.exe" "C:/tools/mine/session_hook.py"', "timeout": 5}


class Base(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.mkdtemp()
        self.addCleanup(shutil.rmtree, self.tmp, True)
        self.cfg = os.path.join(self.tmp, "home", ".claude")
        self.state = os.path.join(self.tmp, "local", "SnakeHUD")
        self.settings = os.path.join(self.cfg, "settings.json")
        home = os.path.join(self.tmp, "home")
        self.env = dict(os.environ, USERPROFILE=home, HOME=home, CLAUDE_CONFIG_DIR=self.cfg,
                        LOCALAPPDATA=os.path.join(self.tmp, "local"))
        self.env.pop("CLAUDE_CODE_ENTRYPOINT", None)
        self.env.pop("HUD_STATE", None)

    def copy_repo(self, name):
        folder = os.path.join(self.tmp, name)
        os.makedirs(folder)
        for f in ("hooks.py", "session_hook.py", "collector.py"):
            shutil.copy(os.path.join(REPO, f), folder)
        return folder

    def run_hooks(self, folder, *args, code=0):
        r = subprocess.run([sys.executable, os.path.join(folder, "hooks.py"), *args], env=self.env, capture_output=True, text=True)
        self.assertEqual(r.returncode, code, r.stdout + r.stderr)

    def read(self):
        with open(self.settings, encoding="utf8") as f:
            return json.load(f)

    def handlers(self, event="UserPromptSubmit"):
        return [h for g in self.read().get("hooks", {}).get(event, []) for h in g["hooks"]]

    def fire(self, payload):
        """Runs the installed handler exactly as Claude Code's exec form does."""
        h = [h for h in self.handlers("Stop") if h.get("args")][0]
        r = subprocess.run([h["command"], *h["args"]], input=json.dumps(payload, ensure_ascii=False).encode("utf-8"),
                           env=self.env, capture_output=True, timeout=30)
        self.assertEqual((r.returncode, r.stdout), (0, b""), r.stderr)

    def session(self, sid="s1"):
        with open(os.path.join(self.state, "sessions", sid + ".json"), encoding="utf8") as f:
            return json.load(f)

    def event(self, name, **more):
        self.fire(dict({"session_id": "s1", "hook_event_name": name, "cwd": "C:/p"}, **more))
        return self.session()["status"]


class Install(Base):
    def test_install_twice_moved_folder_and_uninstall(self):
        os.makedirs(self.cfg)
        old = self.copy_repo("snakehud-main")
        dead = '"C:/py/python.exe" "D:/gone/SnakeHUD-old/session_hook.py"'
        legacy = '"C:/py/python.exe" "%s/session_hook.py"' % old.replace("\\", "/")
        mine = {"model": "x", "hooks": {"Stop": [{"hooks": [OTHER, {"type": "command", "command": dead}]}],
                                        "UserPromptSubmit": [{"hooks": [{"type": "command", "command": legacy}]}]}}
        with open(self.settings, "w", encoding="utf8") as f:
            json.dump(mine, f)
        self.run_hooks(old)
        new = self.copy_repo("renamed")
        self.run_hooks(new)
        self.assertEqual(len(self.handlers()), 1)
        self.assertEqual(len(self.handlers("Stop")), 2)
        self.assertIn(OTHER, self.handlers("Stop"))
        shutil.rmtree(old)
        shutil.rmtree(new)
        self.assertEqual(self.event("UserPromptSubmit", prompt="hi"), "working")
        third = self.copy_repo("third")
        for name in ("hud.json", "hud.json.tmp"):
            open(os.path.join(third, name), "w").close()
        self.run_hooks(third, "remove")
        self.assertEqual(self.read(), {"model": "x", "hooks": {"Stop": [{"hooks": [OTHER]}]}})
        self.assertFalse(os.path.exists(os.path.join(self.state, "session_hook.py")))
        self.assertEqual([n for n in os.listdir(third) if n.startswith("hud.")], [])

    def test_remove_covers_every_config_folder(self):
        a = self.copy_repo("a")
        self.run_hooks(a)
        first = self.settings
        self.env["CLAUDE_CONFIG_DIR"] = self.cfg + "-work"
        self.run_hooks(a)
        self.run_hooks(a, "remove")
        for path in (first, os.path.join(self.cfg + "-work", "settings.json")):
            with open(path, encoding="utf8") as f:
                self.assertEqual(json.load(f), {})

    def test_missing_hook_file_never_blocks(self):
        self.run_hooks(self.copy_repo("a"))
        os.remove(os.path.join(self.state, "session_hook.py"))
        self.fire({"session_id": "s1", "hook_event_name": "Stop"})

    def test_bad_input_never_blocks(self):
        self.run_hooks(self.copy_repo("a"))
        for payload in ([1], "text", {}, {"session_id": "../../x", "hook_event_name": "Stop"}):
            self.fire(payload)

    def test_broken_settings_left_alone(self):
        os.makedirs(self.cfg)
        with open(self.settings, "w") as f:
            f.write("{ broken")
        self.run_hooks(self.copy_repo("a"), code=1)
        with open(self.settings) as f:
            self.assertEqual(f.read(), "{ broken")


class States(Base):
    def setUp(self):
        super().setUp()
        self.run_hooks(self.copy_repo("a"))

    def test_permission_approved(self):
        self.assertEqual(self.event("SessionStart", source="startup"), "idle")
        self.assertEqual(self.event("UserPromptSubmit", prompt="go"), "working")
        self.assertEqual(self.event("PermissionRequest", tool_name="Bash"), "attention")
        self.assertEqual(self.event("PostToolUse", tool_name="Read"), "attention")   # parallel call
        self.assertEqual(self.event("PostToolUse", tool_name="Bash"), "working")
        self.assertEqual(self.event("Stop"), "idle")
        self.assertEqual(self.event("PostToolUse", tool_name="Bash", agent_id="bg"), "idle")

    def test_questions_plans_interrupt_failure_end(self):
        for tool in ("AskUserQuestion", "ExitPlanMode"):
            self.assertEqual(self.event("PreToolUse", tool_name=tool), "attention")
            self.assertEqual(self.event("PostToolUse", tool_name=tool), "working")
        self.assertEqual(self.event("Elicitation"), "attention")
        self.assertEqual(self.event("ElicitationResult"), "working")
        self.assertEqual(self.event("Notification", notification_type="permission_prompt"), "attention")
        self.assertEqual(self.event("PostToolBatch"), "working")
        for end in ("Interrupt", "StopFailure"):
            self.event("UserPromptSubmit", prompt="go")
            self.assertEqual(self.event(end), "idle")
        self.event("UserPromptSubmit", prompt="go")
        self.assertEqual(self.event("SessionStart", source="compact"), "working")
        self.assertEqual(self.event("Notification", notification_type="idle_prompt"), "idle")
        self.assertEqual(self.event("SessionEnd"), "ended")
        self.assertNotIn("prompt", self.session())

    def test_prompt_utf8_short_and_old_files_deleted(self):
        text = "\u0ba4\u0bae\u0bbf\u0bb4\u0bcd \u65e5\u672c\u8a9e \U0001F40D " + "x" * 300
        self.event("UserPromptSubmit", prompt=text)
        self.assertEqual(self.session()["prompt"], text[:40])
        old = os.path.join(self.state, "sessions", "old.json")
        with open(old, "w") as f:
            f.write("{}")
        os.utime(old, (time.time() - 3 * 86400,) * 2)
        self.event("SessionStart", source="startup")
        self.assertFalse(os.path.exists(old))


class Host(unittest.TestCase):
    def test_nearest_ancestor_wins(self):
        sys.path.insert(0, REPO)
        import session_hook
        t = {1: (0, "explorer.exe"), 2: (1, "Code.exe"), 3: (2, "pwsh.exe"), 4: (3, "claude.exe"), 5: (4, "python.exe"),
             6: (2, "WindowsTerminal.exe"), 7: (6, "python.exe"), 8: (1, "python.exe")}
        self.assertEqual([session_hook.host_of(t, p) for p in (5, 7, 8)], ["vscode", "wt", ""])
        self.assertIn(os.getpid(), session_hook.processes())


class Collector(Base):
    def test_state_rules_and_hud(self):
        out = os.path.join(self.tmp, "hud.json")
        proj = os.path.join(self.cfg, "projects", "p")
        os.makedirs(proj)
        for sid, entry in (("vs", "claude-vscode"), ("app", "claude-desktop"), ("auto", "sdk-cli")):
            with open(os.path.join(proj, sid + ".jsonl"), "w", encoding="utf8") as f:
                f.write(json.dumps({"type": "user", "entrypoint": entry, "cwd": "C:/p", "message": {"content": "hi"}}) + "\n")
        env = dict(self.env, HUD_OUT=out, HUD_MUTEX="t")
        for k in ("HUD_PROJ", "HUD_CLAUDE_HOME", "HUD_USAGE"):
            env.pop(k, None)
        subprocess.run([sys.executable, os.path.join(REPO, "collector.py"), "--once"], env=env, check=True)
        with open(out, encoding="utf8") as f:
            d = json.load(f)
        self.assertEqual({s["id"] for s in d["sessions"]}, {"vs", "app"})
        self.assertEqual(d["anti"], [])
        self.assertTrue(all("sub" not in s for s in d["sessions"]))

        sys.path.insert(0, REPO)
        import collector
        now = time.time()
        state = lambda hs, reg, ago=5: collector.session_state({"status": hs, "t": now - ago}, reg, now - ago, now)[0]
        self.assertEqual(state("attention", ("busy", "", now)), "working")      # approved, tool still running
        self.assertEqual(state("working", ("idle", "", now)), "idle")           # Esc without a hook
        self.assertEqual(state("working", ("waiting", "permission prompt", now)), "attention")
        self.assertEqual(state("idle", ("waiting", "dialog open", now)), "idle")
        self.assertEqual(state("working", None, 400), "idle")
        self.assertEqual(state("working", ("busy", "", now - 9000), 9000), "working")
        self.assertEqual(state("working", ("", "", 0), 4000), "idle")


if __name__ == "__main__":
    unittest.main()
