// Snake HUD: entry point, command line and the main loop.
//   SnakeHud.exe                       live (reads ..\hud.json)
//   --hud <file>  --test               other input; no single-instance lock, writes only inside its own folder.
//                                      The file's own time counts as "now"; --live-clock uses the real clock.
//   --frames <dir> --scene <name|all>  pictures without a window (--scale 1.5 to force a screen scaling)
//   --bench <seconds>                  off-screen run that prints memory, processor use and GDI handles
//   --cursor <file>                    scripted cursor          --dodge   simulate it and time the dodges (with --bench: in real time)
//   --focus <title> <proj> [--dry]     select that terminal tab (the child a double-click starts)
//   --panel <seconds>                  with --bench: open and close the details panel that often
//   --move roam|top|still, --size small|medium|large|<percent>, --names <percent>, --skin <name>, --settings <file>    test switches
//   --show <seconds>                   still snake on screen for the click and capture checks (--solid, --capturable)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace SnakeHud
{
    class Options
    {
        public string Hud, Frames, Scene = "all", CursorFile, FocusTitle, FocusProj, Move, SkinName, SizeName, SettingsPath;
        public bool Dry, InTerminal, LiveClock, Test, Dodge, Solid, Capturable, Selftest, FullScreenCheck, Roamcheck, Vipercheck, Fly, Cpg, Cpgcheck;
        public string Ref;
        public int Names = Cfg.Usual;
        public double Bench, Show, Scale, Width, PanelCycle;
        public string ExeDir, BaseDir;

        // a mistyped choice stops the program instead of running a check with the wrong snake
        static string Known(string value, string[] keys, string name)
        {
            if (Array.IndexOf(keys, value) < 0) throw new ArgumentException(name + " \"" + value + "\": use " + string.Join(", ", keys));
            return value;
        }

        static string InRange(string value, int min, int max, string name)
        {
            int p = Cfg.Percent(value);
            if (p < min || p > max) throw new ArgumentException(name + " \"" + value + "\": use " + min + ".." + max + " percent");
            return value;
        }

        public static Options Parse(string[] args)
        {
            Options o = new Options();
            o.ExeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            o.BaseDir = Path.GetDirectoryName(o.ExeDir);
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (a == "--hud") o.Hud = Path.GetFullPath(args[++i]);
                else if (a == "--test") o.Test = true;
                else if (a == "--frames") o.Frames = Path.GetFullPath(args[++i]);
                else if (a == "--scene") o.Scene = args[++i];
                else if (a == "--cursor") o.CursorFile = Path.GetFullPath(args[++i]);
                else if (a == "--live-clock") o.LiveClock = true;
                else if (a == "--focus") { o.FocusTitle = args[++i]; o.FocusProj = args[++i]; }
                else if (a == "--dry") o.Dry = true;
                else if (a == "--in-terminal") o.InTerminal = true;
                else if (a == "--move") o.Move = Known(args[++i], Cfg.WayKeys, a);
                else if (a == "--skin") o.SkinName = args[++i];
                else if (a == "--size") o.SizeName = InRange(args[++i], Cfg.SizeMin, Cfg.SizeMax, a);
                else if (a == "--names") o.Names = Cfg.Percent(InRange(args[++i], Cfg.NamesMin, Cfg.NamesMax, a));
                else if (a == "--settings") o.SettingsPath = Path.GetFullPath(args[++i]);
                else if (a == "--panel") o.PanelCycle = double.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--dodge") o.Dodge = true;
                else if (a == "--selftest") o.Selftest = true;
                else if (a == "--roamcheck") o.Roamcheck = true;
                else if (a == "--fly") o.Fly = true;
                else if (a == "--cpg") o.Cpg = true;
                else if (a == "--cpgcheck") o.Cpgcheck = true;
                else if (a == "--vipercheck") o.Vipercheck = true;
                else if (a == "--ref") o.Ref = Path.GetFullPath(args[++i]);
                else if (a == "--fullscreen-check") o.FullScreenCheck = true;
                else if (a == "--solid") o.Solid = true;
                else if (a == "--capturable") o.Capturable = true;
                else if (a == "--bench") o.Bench = double.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--show") o.Show = double.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--scale") o.Scale = double.Parse(args[++i], CultureInfo.InvariantCulture);
                else if (a == "--width") o.Width = double.Parse(args[++i], CultureInfo.InvariantCulture);
                else throw new ArgumentException("unknown switch " + a);
            }
            if (o.Frames != null || o.Bench > 0 || o.Show > 0 || o.Dodge || o.Selftest || o.FullScreenCheck || o.Roamcheck || o.Vipercheck || o.Cpgcheck) o.Test = true;
            if (o.SettingsPath == null) o.SettingsPath = Path.Combine(o.BaseDir, Cfg.SettingsFile);
            if (o.Hud == null) o.Hud = Path.Combine(o.BaseDir, Cfg.HudFile);
            return o;
        }

        public string CrashFile { get { return Path.Combine(Test ? ExeDir : BaseDir, Cfg.CrashFile); } }
    }

    static class Program
    {
        static Options options;

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                options = Options.Parse(args);
                if (options.FocusTitle != null) return Focus.Run(options.FocusTitle, options.FocusProj, options.InTerminal, options.Dry);
                if (options.Frames != null) return Frames.Run(options);
                if (options.Selftest) return Selftest.Run(options);
                if (options.Roamcheck) return RoamCheck.Run(options);
                if (options.Cpgcheck) return CpgCheck.Run();
                if (options.Vipercheck) return ViperCheck.Run(options);
                if (options.FullScreenCheck) return Selftest.FullScreenCheck(options);
                if (options.Dodge && options.Bench <= 0) return Checks.Dodge(options);
                bool created = true;
                Mutex mutex = null;
                if (!options.Test)
                {
                    mutex = new Mutex(true, Cfg.MutexName, out created);
                    if (!created) return 0;
                }
                using (mutex)
                {
                    if (options.Show > 0) return Checks.Show(options);
                    return new App(options).Run();
                }
            }
            catch (Exception e)
            {
                Log("main", e);
                return 1;
            }
        }

        // errors are never swallowed: crash.log, stderr and (in the running snake) a black "! error" band
        public static void Log(string where, Exception e)
        {
            string text = DateTime.Now.ToString("s") + " [" + where + "] " + e.GetType().FullName + ": " + e.Message + "\r\n" + e.StackTrace + "\r\n";
            Console.Error.WriteLine(text);
            if (options == null) return;
            try { File.AppendAllText(options.CrashFile, text); }
            catch (Exception io) { Console.Error.WriteLine("crash.log could not be written: " + io.Message); }
        }
    }

    class App
    {
        readonly Options options;
        readonly Settings settings;
        Screen screen;
        SnakeWindow window;
        Skin skin;
        Snake snake;
        readonly Renderer renderer = new Renderer();
        List<Band> bands;
        CursorScript script;
        readonly Stopwatch clock = Stopwatch.StartNew();
        int shiftX;
        long frames;
        int errors;
        double lastError = -1e9, errorUntil, nextData, nextCollector, nextSnake, nextSweep;
        readonly Board board = new Board();
        Model model;
        DateTime written;
        string signature;
        bool stale = true;
        Panel panel;
        double nextKeys, nextToggle;
        readonly bool[] latched = new bool[3];

        public App(Options o)
        {
            options = o;
            settings = Settings.Load(o.SettingsPath);
            if (settings.Pet) { settings.Calm = false; Choice.Pet = true; }        // nothing to wait for
            // "top edge" and "still" are no longer offered: a saved one becomes roaming
            if (Array.IndexOf(Cfg.PanelWays, (int)settings.Way) < 0) settings.Way = Way.Roam;
            if (o.Move != null) settings.Way = (Way)Array.IndexOf(Cfg.WayKeys, o.Move);
            if (o.SizeName != null) settings.Size = Cfg.Percent(o.SizeName);
            if (o.Names != Cfg.Usual) settings.Names = o.Names;
            if (o.SkinName != null) settings.Skin = o.SkinName;
            if (o.Fly) settings.Brain = 1;
            if (o.Cpg) settings.Brain = 2;
            if (settings.Skin != null && Skins.Index(settings.Skin) < 0)
                Program.Log("settings", new FormatException("hud-settings.json: unknown skin \"" + settings.Skin + "\", using milk"));
        }

        double Now { get { return clock.Elapsed.TotalSeconds; } }

        Cursor ReadCursor(double now)
        {
            if (script != null) return script.At(now - scriptStart, snake);
            if (!settings.Dodge) return new Cursor();             // "Ignore": it does not see the mouse
            Native.POINT p;
            bool ok = Native.GetCursorPos(out p);
            if (!ok || options.Bench > 0) return new Cursor();        // the bench ignores the real mouse
            if (!(snake.Spanning || snake.Crossing) && (p.X < screen.Left || p.X >= screen.Left + screen.Width || p.Y < screen.Top || p.Y >= screen.Top + screen.Height)) return new Cursor();
            return new Cursor((p.X - screen.Left) / screen.Scale, (p.Y - screen.Top) / screen.Scale);
        }

        double scriptStart;

        // a choice made by key or in the panel; a test run without the live clock writes nothing
        void Remember(string key, object value)
        {
            if (options.Test && !options.LiveClock) return;
            try { Settings.Save(options.SettingsPath, key, value); }
            catch (Exception e) { Program.Log("settings", e); if (panel != null) panel.Note("not saved, see crash.log"); }
        }

        void Choose(Way way)
        {
            settings.Way = way;
            snake.Way = Wanted;                       // while it rests, the new way waits until a session needs it
            nextSnake = 0;
            Remember("move", Cfg.WayKeys[(int)way]);
        }

        void UseBrain()
        {
            if (snake == null) return;
            snake.Cpg = settings.Brain == 2 ? new Cpg(Environment.TickCount) : null;
            snake.Corner = settings.Corner;
            snake.Smooth = settings.Smooth;
            try { snake.Fly = settings.Brain == 1 ? Brain.Load(Environment.TickCount) : null; }
            catch (Exception e) { snake.Fly = null; Program.Log("brain", e); if (panel != null) panel.Note("fly brain not loaded, see crash.log"); }
        }

        // the skin is baked for the screen's scaling and, while the snake is out, for its size
        double SkinR { get { return screen.Scale * (snake != null && (snake.Out && !snake.GoingHome) ? Math.Max(2, 1.3 * snake.Size) : 2); } }
        double bakedR;
        bool Painted { get { return Cfg.NaturalNamesOnBody || !(snake.Body.Kind.Natural && snake.Out); } }

        void Bake()
        {
            using (TextPainter text = new TextPainter(settings.Names))
            {
                bakedR = SkinR;
                skin = new Skin(snake.Body, text, bakedR, bands.Count > 0, Painted);
            }
            nextSnake = 0;
            redraw = true;
            GC.Collect();                                             // the bake's work arrays
        }
        bool redraw;

        void Area()
        {
            Gates.Area(snake, screen);
            if (screens == null) screens = Screen.All();
            OpenGates();
        }

        List<Screen> screens;

        // the ways to the screens beside this one; shut while something is full-screen over there
        void OpenGates()
        {
            Screen left = Gates.Beside(screen, screens, -1), right = Gates.Beside(screen, screens, 1);
            if (left != null && FullScreen.On(left, window.Handle)) left = null;
            if (right != null && FullScreen.On(right, window.Handle)) right = null;
            Gates.Open(snake, screen, left, right);
        }

        void Cross(double now)
        {
            Screen to = Gates.Beside(screen, screens, snake.Through);
            if (to == null) { snake.Crossing = false; return; }
            Gates.Hand(snake, screen, to, now);
            screen = to;
            OpenGates();
        }

        static double UnixNow { get { return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; } }

        // Reads the file only when it was written again; the bands are worked out every time, because ages run out.
        void Refresh(double now)
        {
            nextData = now + Cfg.DataEvery;
            if (now < errorUntil) return;
            if (settings.Pet)
            {
                // nameless bands of the usual length: no collector, no files read
                List<Band> pet = new List<Band>();
                for (int i = 0; i < 3; i++) pet.Add(new Band("            ", State.Working, 0));
                Show(pet);
                return;
            }
            bool news = false, was = stale;
            if (!File.Exists(options.Hud)) { model = null; written = DateTime.MinValue; }
            else
            {
                DateTime stamp = File.GetLastWriteTimeUtc(options.Hud);
                if (model == null || stamp != written)
                {
                    model = null;                                    // a file that cannot be read is never replaced by old data
                    model = Data.Load(options.Hud);
                    written = stamp;
                    news = true;
                }
            }
            double clockNow = options.Test && !options.LiveClock && model != null ? model.T : UnixNow;
            stale = model == null || clockNow - model.T > Cfg.StaleSeconds;
            if (stale && !options.Test) StartCollector(now);
            List<Band> list;
            if (stale) list = now < Cfg.StaleSeconds ? new List<Band>() : Board.NoData();    // just started: the sleeping head
            else list = board.Bands(model, clockNow);
            Show(list);
            if (!stale) Alert(now);
            if (panel != null && (news || stale != was)) FillPanel(panel.All);
        }

        double ClockNow { get { return options.Test && !options.LiveClock && model != null ? model.T : UnixNow; } }

        PanelContent Content(bool all)
        {
            board.MarkSeen(model);                                       // what the panel lists has been seen
            PanelContent c = PanelContent.From(model, ClockNow, all, Kind);
            c.Open = settingsOpen;
            if (settings.Pet) c.Headline = "Just a pet";
            c.Picked = new int[] { Math.Max(0, Skins.Index(settings.Skin)), settings.Size, (int)settings.Way, settings.Names, settings.Brain, settings.Corner, 0, settings.Smooth ? 1 : 0, settings.Calm ? 1 : 0, settings.Dodge ? 1 : 0 };
            return c;
        }

        void FillPanel(bool all) { panel.Set(Content(all)); }

        bool settingsOpen;

        void OpenPanel(bool all)
        {
            settingsOpen = true;                                         // opens with the snake's settings showing
            panel = new Panel(screen, settings.HideFromCapture && !options.Capturable, shiftX, Content(all), (int?)settings.PanelX, (int?)settings.PanelY);
            panel.Dropped = delegate(int x, int y)
            {
                settings.PanelX = x; settings.PanelY = y;
                Remember("panel_x", (double)x); Remember("panel_y", (double)y);
            };
            panel.DoubleClick = Act;
            panel.Clicked = Pick;
            nextData = 0;                                                // seen failures leave the snake at once
        }

        void ClosePanel()
        {
            panel.Dispose();
            panel = null;
            GC.Collect();
        }

        Process jump;                                                    // the --focus child, until it has answered

        void JumpAnswer()
        {
            if (!jump.HasExited) return;
            string why = Focus.Why(jump.ExitCode);
            jump.Dispose();
            jump = null;
            if (why != null && panel != null) panel.Note(why);
        }

        void Act(Row r)
        {
            if (r.Session != null)
            {
                if (jump != null) jump.Dispose();
                panel.Note(Actions.FocusSession(r.Session, out jump));
            }
            else if (r.Task != null && !Actions.OpenLog(r.Task, options.BaseDir)) panel.Note("no log for this task");
        }

        // once per press: the low bit catches a press that came and went between two looks
        public static bool Pressed(short state, bool chord, ref bool latch)
        {
            bool fire = chord && state != 0 && !latch;
            if (fire) latch = true;
            if ((state & 0x8000) == 0) latch = false;
            return fire;
        }

        // Ctrl+Shift+H is looked at, not claimed: the app in front keeps the key too
        void PanelKey()
        {
            bool chord = (Native.GetAsyncKeyState(0x11) & 0x8000) != 0 && (Native.GetAsyncKeyState(0x10) & 0x8000) != 0;
            if (Pressed(Native.GetAsyncKeyState(Cfg.KeyPanel), chord, ref latched[0])) Hotkey(0);
        }

        // stop.ps1 ends the snake and its collector; START.cmd or the Start menu brings them back
        void TurnOff()
        {
            try
            {
                ProcessStartInfo p = new ProcessStartInfo("powershell", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(options.BaseDir, "stop.ps1") + "\"");
                p.UseShellExecute = false; p.CreateNoWindow = true;
                using (Process.Start(p)) { }
            }
            catch (System.ComponentModel.Win32Exception e) { Program.Log("turn off", e); panel.Note("could not stop, use STOP.cmd"); }
        }

        void Hotkey(int id)
        {
            if (id == 0)
            {
                if (panel != null) ClosePanel(); else OpenPanel(false);
            }
            else if (id == 1)
            {
                if (panel == null) OpenPanel(true);
                else if (!panel.All) FillPanel(true);
                else ClosePanel();
            }
            else
            {
                Choose((Way)Cfg.PanelWays[(Array.IndexOf(Cfg.PanelWays, (int)settings.Way) + 1) % Cfg.PanelWays.Length]);
                if (panel != null) FillPanel(panel.All);
            }
        }

        // calm: curled in its corner until a session needs you, then out in the usual way
        int needs;
        readonly Nudge nudge = new Nudge();

        Way Wanted { get { return settings.Calm && needs == 0 && !options.Test && options.Move == null ? Way.Corner : settings.Way; } }

        void Alert(double now)
        {
            List<string> waiting = new List<string>();
            foreach (Session s in model.Sessions) if (!s.Auto && s.Status == "attention") waiting.Add(s.Id);
            if (nudge.Due(waiting, now) && settings.Sound && !options.Test) Native.MessageBeep(0x40);
        }

        void Calm()
        {
            if (snake == null || options.Test || options.Move != null) return;
            Way want = Wanted;
            if (snake.Way != want) { snake.Way = want; nextSnake = 0; }
        }

        void SetCalm(bool on)
        {
            settings.Calm = on;
            Remember("calm", on);
            Calm();
            if (panel != null) FillPanel(panel.All);
        }

        void ToggleSound() { settings.Sound = !settings.Sound; Remember("sound", settings.Sound); }

        void Show(List<Band> list)
        {
            string s = Board.Signature(list);
            if (s == signature) return;
            Build(list);
            signature = s;
            int now = 0;
            foreach (Band b in list) if (b.State == State.Needs) now++;
            needs = now;
            Calm();
        }

        // the collector has its own single-instance lock, so starting a second one does no harm
        void StartCollector(double now)
        {
            if (now < nextCollector) return;
            nextCollector = now + Cfg.CollectorRetry;
            string script = Path.Combine(options.BaseDir, Cfg.CollectorFile);
            try
            {
                ProcessStartInfo p = new ProcessStartInfo("pythonw", "-I \"" + script + "\"");
                p.UseShellExecute = false;
                p.WorkingDirectory = options.BaseDir;
                using (Process.Start(p)) { }
            }
            catch (System.ComponentModel.Win32Exception e) { Program.Log("collector start", e); }    // the band already says "no data"
        }

        void Build(List<Band> list)
        {
            bands = list;
            using (TextPainter text = new TextPainter(settings.Names))
            {
                Body body = new Body(list, text, Kind);
                if (snake == null)
                {
                    snake = new Snake(body, screen.LogicalWidth, Now, Environment.TickCount);
                    UseBrain();
                    Area();
                    snake.Size = Cfg.SizeOf(settings.Size);
                    snake.Way = settings.Way;
                }
                else { snake.ScreenW = screen.LogicalWidth; Area(); snake.SetBody(body, Now); }
                bakedR = SkinR;
                skin = new Skin(body, text, bakedR, list.Count > 0, Painted);
            }
            nextSnake = 0;
            redraw = true;
            GC.Collect();                                             // the bake's work arrays
        }

        void ShowError(string where, Exception e)
        {
            Program.Log(where, e);
            double now = Now;
            if (now - lastError > Cfg.ErrorsForgotten) errors = 0;
            lastError = now;
            if (++errors > Cfg.MaxErrors) throw new InvalidOperationException("giving up after repeated errors, see crash.log", e);
            errorUntil = now + Cfg.ErrorSeconds;
            List<Band> list = new List<Band>();
            list.Add(new Band("! error", State.Failed, 0));
            Build(list);
            signature = Board.Signature(list);
        }

        SnakeKind Kind { get { return Skins.All[Math.Max(0, Skins.Index(settings.Skin))]; } }

        // a click on one of the choices at the bottom of the panel
        void Pick(Choice c)
        {
            if (c.Row == Choice.Toggle && c.Index == 1) { TurnOff(); return; }
            else if (c.Row == Choice.Toggle) settingsOpen = !settingsOpen;
            else if (c.Row == Choice.Move) Choose((Way)c.Index);
            else if (c.Row == Choice.Mouse) { settings.Dodge = c.Index == 1; Remember("dodge", settings.Dodge); }
            else if (c.Row == Choice.Calm) SetCalm(c.Index == 1);
            else if (c.Row == Choice.Motion)
            {
                settings.Smooth = c.Index == 1;
                if (snake != null) snake.Smooth = settings.Smooth;          // the path laid from here on
                Remember("wave", Cfg.MotionKeys[c.Index]);
            }
            else if (c.Row == Choice.Brain)
            {
                settings.Brain = c.Index;
                UseBrain();
                Remember("brain", Cfg.BrainKeys[c.Index]);
            }
            else if (c.Row == Choice.Corner)
            {
                settings.Corner = c.Index;
                if (snake != null) { snake.Corner = c.Index; snake.Way = Way.Still; }        // wind up again in the new corner
                Choose(settings.Calm ? settings.Way : Way.Corner);          // resting: only the resting corner changes
                Remember("corner", Cfg.CornerKeys[c.Index]);
            }
            else if (c.Row == Choice.Size)
            {
                settings.Size = Cfg.Stepped(settings.Size, c.Index, Cfg.SizeMin, Cfg.SizeMax);
                snake.Size = Cfg.SizeOf(settings.Size);
                nextSnake = 0;
                Remember("size", (double)settings.Size);
            }
            else if (c.Row == Choice.Names)
            {
                settings.Names = Cfg.Stepped(settings.Names, c.Index, Cfg.NamesMin, Cfg.NamesMax);
                Build(bands);
                Remember("names", (double)settings.Names);
            }
            else
            {
                settings.Skin = Skins.All[c.Index].Key;
                Build(bands);
                Remember("skin", settings.Skin);
            }
            FillPanel(panel.All);
        }

        public int Run()
        {
            screen = Screen.Pick(settings.X);
            if (options.Bench > 0) shiftX = -30000;
            window = new SnakeWindow(true, settings.HideFromCapture && !options.Capturable);
            try { Refresh(Now); }
            catch (Exception e) { ShowError("load", e); }
            if (snake == null) Show(new List<Band>());
            if (options.CursorFile != null) script = new CursorScript(options.CursorFile);

            Bench bench = null;
            if (options.Bench > 0)
            {
                bench = new Bench(options.Bench, window, screen, skin);
                if (snake.Out) snake.RestsAllowed = false;
                else if (snake.Mode == Mode.Crawl)
                {
                    snake.RestsAllowed = false;                       // "while crawling" means crawling all the time
                    snake.Place(screen.LogicalWidth * Cfg.MiddleFrom + 260, -1);    // so that a turn falls inside the run
                }
            }
            scriptStart = Now;

            IntPtr timer = Native.CreateWaitableTimerExW(IntPtr.Zero, null, 2, 0x1F0003);      // 2 = high resolution
            if (timer == IntPtr.Zero) timer = Native.CreateWaitableTimerExW(IntPtr.Zero, null, 0, 0x1F0003);
            if (timer == IntPtr.Zero) throw new InvalidOperationException("no waitable timer " + Marshal.GetLastWin32Error());
            IntPtr[] handles = new IntPtr[] { timer };
            Snake.CursorSource source = ReadCursor;
            double nextFrame = 0, lastInterval = 1e9, nextTopmost = 0, nextFull = 0;
            bool hidden = false;
            Native.MSG msg = new Native.MSG();
            bool quit = false;
            Tray tray = null;
            if (!options.Test && options.Bench <= 0)
            {
                int[] keys = { Cfg.KeyPanel, Cfg.KeyAll, Cfg.KeyHold };
                for (int i = 1; i < keys.Length; i++)
                    if (!Native.RegisterHotKey(IntPtr.Zero, i, Cfg.KeyMods, (uint)keys[i]))
                        Program.Log("hotkey", new InvalidOperationException("Ctrl+Alt+Shift+" + (char)keys[i] + " is taken by another program; use the icon by the clock"));
                tray = new Tray(options.BaseDir, settings.Pet, delegate { return settings.Calm; }, delegate { return settings.Sound; },
                    delegate { return Cfg.PanelWayNames[Math.Max(0, Array.IndexOf(Cfg.PanelWays, (int)settings.Way))]; },
                    delegate { if (panel == null) OpenPanel(false); }, delegate { SetCalm(!settings.Calm); }, ToggleSound);
            }
            Calm();
            while (!quit)
            {
                while (Native.PeekMessageW(out msg, IntPtr.Zero, 0, 0, 1))
                {
                    if (msg.Message == Native.WM_QUIT) quit = true;
                    if (msg.Message == Native.WM_HOTKEY) Hotkey((int)msg.W.ToInt64());
                    Native.TranslateMessage(ref msg);
                    Native.DispatchMessageW(ref msg);
                }
                double now = Now;
                double wake = now + 1;
                // a young-generation sweep now and then, so short-lived garbage does not pile up in the process
                if (now >= nextSweep) { GC.Collect(0); nextSweep = now + 20; }
                try
                {
                    if (window.Changed)
                    {
                        window.Changed = false;
                        nextSnake = 0;
                        screens = Screen.All();
                        if (screens.Find(screen.Same) != null) OpenGates();
                        else
                        {
                            screen = Screen.Pick(settings.X);
                            Build(bands);
                            snake.Place(screen.LogicalWidth / 2 - snake.Body.Length / 2, -1);
                            if (panel != null) ClosePanel();
                        }
                    }
                    if (now >= nextData) Refresh(now);
                    if (jump != null) JumpAnswer();
                   
                    if (options.PanelCycle > 0 && now >= nextToggle)
                    {
                        nextToggle = now + options.PanelCycle;
                        if (panel == null) OpenPanel(true); else ClosePanel();
                    }
                    if (options.Bench <= 0 && now >= nextFull)                // rule 14
                    {
                        nextFull = now + Cfg.FullScreenEvery;
                        bool full = FullScreen.On(screen, window.Handle);
                        OpenGates();
                        if (full != hidden) { hidden = full; window.Show(!full); nextSnake = 0; }
                    }
                    if (!options.Test && options.Bench <= 0 && now >= nextKeys) { nextKeys = now + Cfg.KeysEvery; PanelKey(); }
                    wake = nextData;
                    if (jump != null) wake = Math.Min(wake, now + 0.2);
                    if (options.Bench <= 0) wake = Math.Min(wake, options.Test ? nextFull : Math.Min(nextFull, nextKeys));
                    if (options.PanelCycle > 0) wake = Math.Min(wake, nextToggle);
                    if (!hidden)
                    {
                        if (now >= nextSnake - 0.001)                        // only when something of its own is due
                        {
                            snake.Update(now, source);
                            if (snake.Through != 0) Cross(now);
                            double interval = snake.FrameInterval(now);
                            if (interval < lastInterval) nextFrame = Math.Min(nextFrame, now);
                            lastInterval = interval;
                            if (Math.Abs(SkinR - bakedR) > 0.01 || Painted != skin.Painted) Bake();
                            if ((snake.Dirty || redraw) && now >= nextFrame - 0.002)
                            {
                                redraw = false;
                                window.Present(screen, snake, skin, renderer, shiftX);
                                snake.Drawn();
                                frames++;
                                nextFrame += interval < 1e8 ? interval : 0;
                                if (nextFrame < now) nextFrame = now + (interval < 1e8 ? interval : 0);
                            }
                            nextSnake = snake.NextEvent(now);
                            if (snake.Dirty || interval < 1e8) nextSnake = Math.Min(nextSnake, nextFrame);
                        }
                        if (now >= nextTopmost) { window.Topmost(); if (panel != null) panel.Topmost(); nextTopmost = now + Cfg.TopmostEvery; }
                        wake = Math.Min(wake, Math.Min(nextSnake, nextTopmost));
                    }
                }
                catch (Exception e)
                {
                    ShowError("loop", e);
                    wake = now + 0.5;
                }
                if (bench != null)
                {
                    if (script != null && options.Dodge) { bench.Watch(snake, script.At(now - scriptStart, snake), now); wake = Math.Min(wake, now + 0.005); }
                    wake = Math.Min(wake, bench.Next);
                    if (bench.Tick(now, frames)) break;
                }
                double wait = Math.Max(0.001, wake - Now);
                long due = -(long)(wait * 1e7);
                if (!Native.SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false))
                    throw new InvalidOperationException("SetWaitableTimer failed " + Marshal.GetLastWin32Error());
                Native.MsgWaitForMultipleObjects(1, handles, false, 0xFFFFFFFF, 0x4FF);
            }
            if (panel != null) ClosePanel();
            Native.CloseHandle(timer);
            window.Dispose();
            return 0;
        }
    }
}
