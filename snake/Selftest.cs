// --selftest: the rules on made-up data, the full-screen decision and the name contrast.
// --fullscreen-check: the real detection against two windows of our own (about a second on screen, all but invisible).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace SnakeHud
{
    static class Selftest
    {
        static int passed, failed;

        static void Check(string what, bool ok)
        {
            if (ok) passed++;
            else { failed++; Console.WriteLine("FAIL " + what); }
        }

        static Session S(string id, string title, string status, double since, bool finished, double ctx)
        {
            Session s = new Session();
            s.Id = id; s.Title = title; s.Status = status; s.Since = since; s.Finished = finished; s.Ctx = ctx; s.Sub = ""; s.Proj = "p";
            return s;
        }

        static AntiTask A(string id, string title, string status, double age, string owner)
        {
            AntiTask a = new AntiTask();
            a.Id = id; a.Title = title; a.Status = status; a.Age = age; a.Owner = owner; a.Kind = "task"; a.Last = ""; a.Acct = "A"; a.Log = "";
            return a;
        }

        static string Names(List<Band> l)
        {
            List<string> n = new List<string>();
            foreach (Band b in l) n.Add(b.Name);
            return string.Join("|", n.ToArray());
        }

        static Model M(params Session[] s)
        {
            Model m = new Model();
            m.T = 1000;
            m.Sessions.AddRange(s);
            return m;
        }

        static void Rules()
        {
            Board b = new Board();
            Model m = M(S("1", "BOM generation follow-up", "working", 5, false, 20));
            List<Band> l = b.Bands(m, 1000);
            Check("1 short name, working", Names(l) == "BOM" && l[0].State == State.Working);
            m.Sessions.Add(S("2", "BOM generation other", "working", 5, false, 20));
            Check("1 same name twice", Names(b.Bands(m, 1000)) == "BOM|BOM 2");
            m.Sessions.Reverse();
            Check("1 bands and names keep their place", Names(b.Bands(m, 1000)) == "BOM|BOM 2");

            m.Sessions.Add(S("3", "CAM", "attention", 3, false, 0));
            l = b.Bands(m, 1000);
            Check("2 needs you goes first", l[0].Name == "CAM needs you" && l[0].State == State.Needs);

            m = M(S("1", "CAM", "idle", 30, true, 0), S("2", "Old", "idle", Cfg.DoneSeconds + 1, true, 0), S("3", "Idle", "idle", 5, false, 0));
            l = new Board().Bands(m, 1000);
            Check("3 finished 1 minute, idle not shown", Names(l) == "CAM" && l[0].State == State.Done);

            m = M(S("1", "Tron HUD", "working", 1, false, 0), S("2", "CAM", "working", 1, false, 0));
            m.Tasks.Add(A("7", "a task", "running", 1, "1"));
            m.Tasks.Add(A("8", "loose task", "running", 1, ""));
            Check("4 task behind its owner, loose before the tail", Names(new Board().Bands(m, 1000)) == "Tron HUD|#7|CAM|#8");
            m.Tasks.Clear();
            m.Tasks.Add(A("7", "a task", "done", 30, "1"));
            m.Tasks.Add(A("8", "old done", "done", Cfg.AntiDoneSeconds + 1, "1"));
            l = new Board().Bands(m, 1000);
            Check("4 done task green for 1 minute", Names(l) == "Tron HUD|#7|CAM" && l[1].State == State.Done);
            m.Tasks.Clear();
            m.Tasks.Add(A("9", "bad", "failed", 100, "1"));
            m.Tasks.Add(A("10", "older", "stalled", Cfg.FailedSeconds + 1, ""));
            b = new Board();
            l = b.Bands(m, 1000);
            Check("4 failed shown 30 minutes", Names(l) == "! 9 failed|Tron HUD|CAM" && l[0].State == State.Failed);
            b.MarkSeen(m);
            Check("4 failed leaves once the panel was opened", Names(b.Bands(m, 1000)) == "Tron HUD|CAM");
            m.Tasks[0].Status = "running"; b.Bands(m, 1000); m.Tasks[0].Status = "failed";
            Check("4 a re-used task may fail again", Names(b.Bands(m, 1000)).StartsWith("! 9 failed"));

            m = M(S("1", "Tron HUD", "working", 1, false, 0));
            m.Tasks.Add(A("7", "keepalive ping", "running", 1, "1"));
            m.Tasks.Add(A("8", "warm worker b", "idle", 1, ""));
            Check("5 keepalive and idle workers stay off", Names(new Board().Bands(m, 1000)) == "Tron HUD");

            double[] pct = { -1, 45, 100 };
            List<Band> fat = new Board().Bands(M(S("1", "a", "working", 1, false, pct[0]), S("2", "b", "working", 1, false, pct[1]), S("3", "c", "working", 1, false, pct[2])), 1000);
            Check("6 fullness", fat[0].Ctx == 0 && Math.Abs(fat[1].Ctx - 0.45) < 1e-9 && fat[2].Ctx == 1);
            using (TextPainter text = new TextPainter())
            {
                List<Band> one = new List<Band>(); one.Add(new Band("BOM", State.Working, 0.45));
                List<Band> two = new List<Band>(); two.Add(new Band("BOM", State.Working, 1));
                List<Band> none = new List<Band>(); none.Add(new Band("BOM", State.Working, 0));
                Body x = new Body(one, text), y = new Body(two, text), z = new Body(none, text);
                double mid = (x.Spans[0].S0 + x.Spans[0].S1) / 2;
                Check("6 normal to 45%, swollen at 100%", x.Half(mid) == z.Half(mid) && y.Half(mid) > x.Half(mid) + 2);
            }

            m = M(S("1", "w1", "working", 1, false, 0), S("2", "w2", "working", 1, false, 0), S("3", "w3", "working", 1, false, 0), S("4", "w4", "working", 1, false, 0),
                S("5", "d1", "idle", 1, true, 0), S("6", "d2", "idle", 1, true, 0), S("7", "n1", "attention", 1, false, 0));
            m.Tasks.Add(A("9", "bad", "failed", 1, ""));
            l = new Board().Bands(m, 1000);
            Check("7 six bands, most important first, then +2", l.Count == 7 && l[0].Name == "n1 needs you" && l[1].State == State.Failed
                && l[6].Name == "+2" && l[6].State == State.More && !Names(l).Contains("d1"));

            l = new Board().Bands(M(S("1", "a", "working", 1, false, 0)), 1000 + Cfg.StaleSeconds + 1);
            Check("8 old data is 'no data'", l.Count == 1 && l[0].Name == "! no data" && l[0].State == State.Failed);
            Check("signature follows name, state and fullness", Board.Signature(l) == Board.Signature(Board.NoData())
                && Board.Signature(fat) != Board.Signature(l));
        }

        static void FullScreenRule()
        {
            Screen s = new Screen(); s.Left = 1920; s.Top = 0; s.Width = 2560; s.Height = 1440;
            Native.RECT whole = new Native.RECT(); whole.Left = 1920; whole.Top = 0; whole.Right = 4480; whole.Bottom = 1440;
            Native.RECT maxed = whole; maxed.Left = 1912; maxed.Top = -8; maxed.Right = 4488; maxed.Bottom = 1448;
            Native.RECT small = whole; small.Bottom = 1392;
            Check("14 borderless over the whole monitor", FullScreen.Decide(whole, s, false, false));
            Check("14 maximised window with a caption", !FullScreen.Decide(maxed, s, true, true));
            Check("14 video full-screen keeping its caption style", FullScreen.Decide(whole, s, true, false));
            Check("14 window short of the taskbar", !FullScreen.Decide(small, s, false, false));
        }

        // a real panel window, far off screen: drag it by its header, then a press that hardly moves
        static void Drag()
        {
            Model m = M(S("1", "Tron HUD", "working", 360, false, 24));
            Screen screen = Screen.Pick(null);
            int dropX = 0, dropY = 0, drops = 0;
            using (Panel p = new Panel(screen, false, -30000, PanelContent.From(m, 1000, false), 300, 200))
            {
                p.Dropped = delegate(int x, int y) { dropX = x; dropY = y; drops++; };
                Func<int, int, IntPtr> at = (x, y) => new IntPtr((y << 16) | (x & 0xFFFF));
                Native.SendMessageW(p.Handle, 0x201, new IntPtr(1), at(40, 10));
                Native.SendMessageW(p.Handle, 0x200, new IntPtr(1), at(42, 11));
                Native.SendMessageW(p.Handle, 0x202, IntPtr.Zero, at(42, 11));
                Check("panel: a click is not a drag", drops == 0);
                Native.SendMessageW(p.Handle, 0x201, new IntPtr(1), at(40, 10));
                Native.SendMessageW(p.Handle, 0x200, new IntPtr(1), at(140, 60));
                Native.SendMessageW(p.Handle, 0x202, IntPtr.Zero, at(40, 10));
                Native.RECT r;
                Native.GetWindowRect(p.Handle, out r);
                Check("panel: dragged by 100, 50 and remembered", drops == 1 && dropX == 400 && dropY == 250 && r.Left == 400 - 30000 && r.Top == 250);
            }
        }

        static void KeysAndPanel()
        {
            bool latch = false;
            unchecked
            {
                Check("keys: one press held is one action", App.Pressed((short)0x8001, true, ref latch) && !App.Pressed((short)0x8000, true, ref latch));
                Check("keys: released", !App.Pressed(0, true, ref latch) && !latch);
                Check("keys: a tap between two looks counts", App.Pressed(1, true, ref latch) && !latch);
                Check("keys: no Ctrl+Shift, nothing", !App.Pressed((short)0x8001, false, ref latch));
            }
            Model m = M(S("1", "Tron HUD", "working", 360, false, 24), S("2", "CAM", "idle", 30, true, 30), S("3", "Old", "idle", 9000, false, -1));
            m.Sessions[2].Age = 3600;
            m.Tasks.Add(A("7", "nested", "running", 1, "1"));
            m.Tasks.Add(A("8", "bad", "failed", 4000, ""));
            m.Tasks.Add(A("9", "keepalive", "running", 1, ""));
            m.Tasks.Add(A("10", "old done", "done", 900, ""));
            PanelContent h = PanelContent.From(m, 1000, false), j = PanelContent.From(m, 1000, true);
            Check("panel headline", h.Headline == "1 working, 0 waiting for you");
            Check("panel H: working, finished, their tasks, failed, keepalive", h.Rows.Count == 5 && h.Rows[1].Nested && h.Rows[0].Right == "working 6 min");
            Check("panel J: also idle sessions and finished tasks", j.Rows.Count == 7);
            Check("panel: old data is no data", PanelContent.From(m, 1000 + Cfg.StaleSeconds + 1, false).Headline == "no data");
            Check("quoting", Actions.Quote("a \"b\" c\\") == "\"a \\\"b\\\" c\\\\\"");
        }

        static double Lum(uint p)
        {
            double sum = 0;
            double[] weight = { 0.0722, 0.7152, 0.2126 };
            for (int i = 0; i < 3; i++)
            {
                double c = ((p >> (8 * i)) & 255) / 255.0;
                sum += weight[i] * (c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
            }
            return sum;
        }

        static double Median(List<double> v) { v.Sort(); return v[v.Count / 2]; }

        // ink against the scales next to the letters (up to 3 texels away), on the baked skin, at scaling k
        static double Contrast(SnakeKind kind, State state, string name, int version, double k)
        {
            using (TextPainter text = new TextPainter())
            {
                List<Band> bands = new List<Band>(); bands.Add(new Band(name, state, 0));
                Body body = new Body(bands, text, kind);
                double r = 2 * k;
                Skin skin = new Skin(body, text, r, true);
                Span b = body.Spans[0];
                int i0 = (int)Math.Round((b.S0 + Cfg.SkinEnd) * r), w = Math.Max(1, (int)((b.S1 - b.S0) * r));
                double x0 = (w - b.TextWidth * r) / 2 + (state == State.Done ? Cfg.TickWidth * r : 0);
                float[] mask = text.Mask(name, r, w, skin.H, x0, skin.H / 2.0 + 0.35 * r);
                List<double> ink = new List<double>(), back = new List<double>();
                for (int j = 3; j < skin.H - 3; j++)
                    for (int i = 3; i < w - 3; i++)
                    {
                        int si = version == Skin.Left ? i : w - 1 - i, sj = version == Skin.Left ? j : skin.H - 1 - j;
                        uint p = skin.Ver[version][sj * skin.W + i0 + si];
                        if ((p >> 24) < 250) continue;
                        if (mask[j * w + i] > 0.9) { ink.Add(Lum(p)); continue; }
                        if (mask[j * w + i] > 0.02) continue;
                        bool near = false;
                        for (int y = -3; y <= 3 && !near; y++)
                            for (int x = -3; x <= 3 && !near; x++) near = mask[(j + y) * w + i + x] > 0.5;
                        if (near) back.Add(Lum(p));
                    }
                double a = Median(ink), c = Median(back);
                return (Math.Max(a, c) + 0.05) / (Math.Min(a, c) + 0.05);
            }
        }

        static string N(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        // the mean colour (CIE Lab) of a baked band without its name
        static double[] Lab(SnakeKind kind, State state, double k)
        {
            using (TextPainter text = new TextPainter())
            {
                List<Band> bands = new List<Band>(); bands.Add(new Band("          ", state, 0));
                Body body = new Body(bands, text, kind);
                Skin skin = new Skin(body, text, 2 * k, true);
                Span b = body.Spans[0];
                double r = 0, g = 0, bl = 0, n = 0;
                for (int i = (int)((b.S0 + Cfg.SkinEnd + 3) * skin.R); i < (int)((b.S1 + Cfg.SkinEnd - 3) * skin.R); i++)
                    for (int j = (int)((Cfg.SkinHalf - 4.5) * skin.R); j < (int)((Cfg.SkinHalf + 4.5) * skin.R); j++)
                    {
                        uint p = skin.Ver[Skin.Plain][j * skin.W + i];
                        r += Linear(p >> 16); g += Linear(p >> 8); bl += Linear(p); n++;
                    }
                r /= n; g /= n; bl /= n;
                double x = F((0.4124 * r + 0.3576 * g + 0.1805 * bl) / 0.9505), y = F(0.2126 * r + 0.7152 * g + 0.0722 * bl),
                    z = F((0.0193 * r + 0.1192 * g + 0.9505 * bl) / 1.089);
                return new double[] { 116 * y - 16, 500 * (x - y), 200 * (y - z) };
            }
        }

        static double Linear(uint channel) { double c = (channel & 255) / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        static double F(double t) { return t > 0.008856 ? Math.Pow(t, 1.0 / 3) : 7.787 * t + 16.0 / 116; }

        // the panel's size and names rows: steps, ends, back to usual; letters never wider than the body
        static void SizeSteps()
        {
            Check("steps go by ten", Cfg.Stepped(100, 1, 60, 150) == 110 && Cfg.Stepped(100, -1, 60, 150) == 90);
            Check("steps from an odd size reach the next ten", Cfg.Stepped(147, 1, 60, 150) == 150 && Cfg.Stepped(147, -1, 60, 150) == 140 && Cfg.Stepped(67, -1, 60, 150) == 60);
            Check("steps stop at the ends and go back to usual", Cfg.Stepped(150, 1, 60, 150) == 150 && Cfg.Stepped(60, -1, 60, 150) == 60 && Cfg.Stepped(130, 0, 60, 150) == 100);
            Check("sizes by name, by number, and nonsense", Cfg.Percent("small") == 67 && Cfg.Percent("medium") == 100 && Cfg.Percent(120.0) == 120 && Cfg.Percent("80") == 80 && Cfg.Percent("huge") == -1);
            foreach (bool coil in new[] { false, true })
            {
                int[] seen = new int[10];
                List<Choice> all = Choice.Layout(true, coil);
                foreach (Choice a in all)
                {
                    seen[a.Row]++;
                    foreach (Choice b in all)
                        if ((a.Row != b.Row || a.Index != b.Index) && a.Box.IntersectsWith(b.Box)) seen[a.Row] = -99;
                    if (a.Box.Bottom > Choice.HeightOf(true, coil) - (Cfg.PanelChoiceLine - 4) || a.Box.Right > Cfg.PanelWidth) seen[a.Row] = -99;   // the hint's line stays free
                }
                Check("panel rows do not overlap and fit, coil=" + coil, seen[Choice.Toggle] == 2 && seen[Choice.Mouse] == 2 && seen[Choice.Snake] == Skins.All.Length && seen[Choice.Size] == 3
                    && seen[Choice.Names] == 3 && seen[Choice.Move] == 3 && seen[Choice.Brain] == 3 && seen[Choice.Motion] == 2 && seen[Choice.Calm] == 2 && seen[Choice.Corner] == (coil ? 4 : 0));
            }
            Check("folded panel is the toggle and the off button", Choice.Layout(false, true).Count == 2 && Choice.HeightOf(false, true) < 40);
            string[] hints = new string[12];
            Cfg.PanelWayHints.CopyTo(hints, 0); Cfg.BrainHints.CopyTo(hints, 3); Cfg.MotionHints.CopyTo(hints, 6); Cfg.CalmHints.CopyTo(hints, 8); Cfg.MouseHints.CopyTo(hints, 10);
            foreach (string hint in hints) { int words = hint.Split(' ').Length; Check("hint of 5 to 8 words: " + hint, words >= 5 && words <= 8); }
            using (TextPainter small = new TextPainter(Cfg.NamesMin), usual = new TextPainter(), big = new TextPainter(Cfg.NamesMax))
                Check("names get wider and narrower", small.Width("Tron HUD") < usual.Width("Tron HUD") * 0.75 && big.Width("Tron HUD") > usual.Width("Tron HUD") * 1.25);
        }

        static void Alerts()
        {
            Nudge n = new Nudge();
            List<string> a = new List<string>(new string[] { "a" }), b = new List<string>(new string[] { "b" });
            Check("sound when a session starts waiting, not again at once", n.Due(a, 0) && !n.Due(a, 2));
            Check("sound when another takes its place", n.Due(b, 4));
            double e = Cfg.RemindEvery;
            Check("reminders are limited", !n.Due(b, 3 + e) && n.Due(b, 4 + e) && n.Due(b, 4 + 2 * e) && !n.Due(b, 4 + 9 * e));
            string[] t = { "a.py - shop - Visual Studio Code", "shop - other - Visual Studio Code", "shop - Mozilla Firefox" };
            Check("VS Code window by folder", Focus.VsCodeMatch(t, "shop") == 0 && Focus.VsCodeMatch(t, "gone") == -1);
            string[] tabs = { "Fix the BOM", "shop", "shop server" };
            Check("terminal tab by title", Focus.TabMatch(tabs, "fix the bom", "shop", false) == 0);
            Check("no title match: no folder guess outside Windows Terminal", Focus.TabMatch(tabs, "Other", "server", false) == -1);
            Check("terminal tab by folder only when one fits", Focus.TabMatch(tabs, "Other", "server", true) == 2 && Focus.TabMatch(tabs, "Other", "shop", true) == -1);
            Check("VS Code: two windows fit, no guess", Focus.VsCodeMatch(new string[] { t[0], t[0] }, "shop") == -1);
        }

        // move, size and skin are changed one at a time; every other key stays
        static void SettingsFile()
        {
            string path = Path.Combine(Path.GetTempPath(), "snake-selftest-" + Process.GetCurrentProcess().Id + ".json");
            try
            {
                File.WriteAllText(path, "{ \"y\": 60, \"x\": 4150, \"compact\": false, \"mini\": true, \"scale\": 0.9, \"ghost\": 0.68, \"note\": \"a \\\"b\\\"\" }");
                Settings.Save(path, "move", "top");
                Settings.Save(path, "size", "large");
                Settings.Save(path, "skin", "viper");
                Dictionary<string, object> d = (Dictionary<string, object>)Json.Parse(File.ReadAllText(path));
                Check("settings keep the old keys", object.Equals(d["x"], 4150.0) && object.Equals(d["y"], 60.0) && object.Equals(d["scale"], 0.9)
                    && object.Equals(d["ghost"], 0.68) && object.Equals(d["compact"], false) && object.Equals(d["mini"], true) && object.Equals(d["note"], "a \"b\""));
                Settings s = Settings.Load(path);
                Check("settings round trip move, size, skin", s.Way == Way.Top && s.Size == 147 && s.Names == 100 && s.Skin == "viper" && s.X == 4150);
                Settings.Save(path, "size", 130.0);
                Settings.Save(path, "names", 80.0);
                s = Settings.Load(path);
                Check("settings round trip sizes in percent", s.Size == 130 && s.Names == 80 && s.Skin == "viper" && s.X == 4150);
                Check("settings leave no temporary file", !File.Exists(path + ".tmp"));
            }
            finally { File.Delete(path); }
        }

        public static int Run(Options o)
        {
            Rules();
            FullScreenRule();
            KeysAndPanel();
            Drag();
            SizeSteps();
            State[] states = { State.Working, State.Needs, State.Done, State.Anti, State.Failed, State.More };
            string[] names = { "Tron HUD", "BOM needs you", "CAM", "#1641", "! 1636 failed", "+2" };
            double scale = o.Scale > 0 ? o.Scale : 1.5;
            foreach (SnakeKind kind in Skins.All)
            {
                string line = "skin " + kind.Key + ": name contrast (target 4.5)";
                for (int i = 0; i < states.Length; i++)
                {
                    double worst = 99;
                    foreach (double k in new double[] { scale, scale * 1.2 })      // top edge, and roaming at medium
                        worst = Math.Min(worst, Math.Min(Contrast(kind, states[i], names[i], Skin.Left, k), Contrast(kind, states[i], names[i], Skin.Right, k)));
                    line += " " + states[i] + "=" + N(worst);
                    Check("contrast " + kind.Key + " " + states[i], worst >= 4.5);
                }
                line += " | working is away from (target 25)";
                double[] working = Lab(kind, State.Working, scale);
                foreach (State other in new State[] { State.Needs, State.Done, State.Anti, State.Failed })
                {
                    if (kind.OneColour && other != State.Needs) continue;
                    double[] q = Lab(kind, other, scale);
                    double d = Math.Sqrt(Math.Pow(working[0] - q[0], 2) + Math.Pow(working[1] - q[1], 2) + Math.Pow(working[2] - q[2], 2));
                    line += " " + other + "=" + N(d);
                    Check("colour " + kind.Key + " working / " + other, d >= 25);
                }
                Console.WriteLine(line);
            }
            SettingsFile();
            Alerts();
            Console.WriteLine("SELFTEST passed=" + passed + " failed=" + failed);
            return failed == 0 ? 0 : 2;
        }

        static IntPtr Probe(int style, int ex, int x, int y, int w, int h)
        {
            IntPtr hwnd = Native.CreateWindowExW(ex, "Static", "Snake HUD probe", style, x, y, w, h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (hwnd == IntPtr.Zero) throw new InvalidOperationException("probe window failed");
            Native.SetLayeredWindowAttributes(hwnd, 0, 3, 2);            // opacity 0.01
            Native.ShowWindow(hwnd, Native.SW_SHOWNOACTIVATE);
            return hwnd;
        }

        static void Pump(int ms)
        {
            Stopwatch clock = Stopwatch.StartNew();
            Native.MSG msg;
            while (clock.ElapsedMilliseconds < ms)
            {
                while (Native.PeekMessageW(out msg, IntPtr.Zero, 0, 0, 1)) { Native.TranslateMessage(ref msg); Native.DispatchMessageW(ref msg); }
                Thread.Sleep(15);
            }
        }

        public static int FullScreenCheck(Options o)
        {
            Screen s = Screen.Pick(Settings.Load(Path.Combine(o.BaseDir, Cfg.SettingsFile)).X);
            int ex = Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
            bool before = FullScreen.On(s, IntPtr.Zero);
            IntPtr full = Probe(Native.WS_POPUP, ex, s.Left, s.Top, s.Width, s.Height);
            Pump(500);
            bool seen = FullScreen.On(s, IntPtr.Zero);
            Native.DestroyWindow(full);
            IntPtr normal = Probe(0x00CF0000, ex, s.Left + s.Width / 4, s.Top + s.Height / 4, s.Width / 2, s.Height / 2);    // overlapped window
            Pump(500);
            bool wrong = FullScreen.On(s, IntPtr.Zero);
            Native.DestroyWindow(normal);
            Console.WriteLine("before=" + before + " borderless_full_screen_detected=" + seen + " normal_window_detected=" + wrong
                + " " + (seen && !wrong ? "PASS" : "FAIL"));
            return seen && !wrong ? 0 : 2;
        }
    }
}
