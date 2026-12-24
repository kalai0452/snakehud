// The test switches: --bench, --dodge, --show.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace SnakeHud
{
    // times every stretch during which a body part is closer than 70 px to the cursor
    class DodgeMeter
    {
        double since = -1;
        public double Longest, Worst = 1e9, Final = 1e9;
        public int Episodes;

        public void Sample(double distance, double t)
        {
            Final = distance;
            if (distance < Worst) Worst = distance;
            if (distance < Cfg.DodgeDist)
            {
                if (since < 0) { since = t; Episodes++; }
                if (t - since > Longest) Longest = t - since;
            }
            else if (since >= 0)
            {
                if (t - since > Longest) Longest = t - since;
                since = -1;
            }
        }
    }

    // Highest and lowest screen row the body really paints, in logical px from the top of the window.
    // The snake is drawn 10 px lower into a taller buffer, so anything that would be cut off shows up.
    class Rows
    {
        const double Margin = 10;
        public double Min = 1e9, Max = -1e9;
        readonly Renderer renderer = new Renderer();
        uint[] buffer = new uint[1];

        public unsafe void Look(Snake snake, Skin skin, double k)
        {
            double a, b;
            snake.Extent(out a, out b);
            double left = a - 20;
            int w = (int)((b - a + 40) * k), h = (int)Math.Ceiling((Cfg.Height + 2 * Margin) * k);
            if (buffer.Length < w * h) buffer = new uint[w * h];
            Array.Clear(buffer, 0, buffer.Length);
            double hidden = snake.Hidden, tongue = snake.Tongue;
            snake.Hidden = hidden - Margin;
            snake.Tongue = 0;                                    // the body is what counts, not a flick of the tongue
            fixed (uint* bits = buffer) renderer.Draw(bits, w, w, h, snake, skin, left, k);
            snake.Hidden = hidden;
            snake.Tongue = tongue;
            if (hidden > 0 || snake.Asleep) return;             // slipping over the edge and the sleeping head are meant to be cut off
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    uint p = buffer[y * w + x];
                    if ((p >> 24) < 128 || (p & 0x00F0F0F0) == 0) continue;       // empty, soft edge or shadow
                    double top = y / k - Margin, bottom = (y + 1) / k - Margin;
                    if (top < Min) Min = top;
                    if (bottom > Max) Max = bottom;
                    break;
                }
        }

        public string Text { get { return Min > 1e8 ? "-" : Min.ToString("0.0", CultureInfo.InvariantCulture) + ".." + Max.ToString("0.0", CultureInfo.InvariantCulture); } }
    }

    class Bench
    {
        const double Warmup = 3.0;
        readonly double seconds;
        readonly Process me = Process.GetCurrentProcess();
        double start = -1, last, nextAt = Warmup;
        TimeSpan cpuStart, cpuLast;
        long framesLast, framesStart;
        double privateStart, privateMax;
        uint gdiStart;
        readonly DodgeMeter meter = new DodgeMeter();
        bool watching;

        public Bench(double seconds, SnakeWindow window, Screen screen, Skin skin)
        {
            this.seconds = seconds;
            Console.WriteLine("bench pid=" + me.Id + " scale=" + F(screen.Scale) + " skin=" + skin.W + "x" + skin.H + " length=" + F(skin.Body.Length)
                + " bands=" + skin.Body.Spans.Count + " capture-exclusion=" + window.AffinityReport);
        }

        public double Next { get { return nextAt; } }

        static string F(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        public void Watch(Snake snake, Cursor c, double now)
        {
            watching = true;
            meter.Sample(snake.Distance(c, snake.D, snake.SleepX, snake.Hidden), now);
        }

        public bool Tick(double now, long frames)
        {
            if (now < nextAt) return false;
            me.Refresh();
            double priv = me.PrivateMemorySize64 / 1048576.0;
            TimeSpan cpu = me.TotalProcessorTime;
            uint gdi = Native.GetGuiResources(me.Handle, 0), user = Native.GetGuiResources(me.Handle, 1);
            if (start < 0)
            {
                start = now; cpuStart = cpu; privateStart = priv; privateMax = priv; gdiStart = gdi; framesStart = frames;
                Console.WriteLine("t=0   private=" + F(priv) + " MB  startup-cpu=" + F(cpu.TotalSeconds) + " s  gdi=" + gdi + " user=" + user);
            }
            else
            {
                if (priv > privateMax) privateMax = priv;
                double span = now - last;
                string managed = "  managed=" + F(GC.GetTotalMemory(false) / 1048576.0) + " MB gc=" + GC.CollectionCount(0);
                Console.WriteLine("t=" + (now - start).ToString("0", CultureInfo.InvariantCulture).PadRight(4) + "private=" + F(priv) + " MB  cpu="
                    + F((cpu - cpuLast).TotalSeconds / span * 100) + "%  fps=" + F((frames - framesLast) / span) + managed + "  gdi=" + gdi + " user=" + user);
            }
            last = now; cpuLast = cpu; framesLast = frames;
            bool done = now - start >= seconds - 0.01;
            nextAt = Math.Min(now + 10, start + seconds);
            if (done)
            {
                double total = now - start;
                Console.WriteLine("RESULT seconds=" + F(total) + " private_start=" + F(privateStart) + " private_end=" + F(priv) + " private_max=" + F(privateMax)
                    + " growth=" + F(priv - privateStart) + " cpu_percent_of_one_core=" + F((cpu - cpuStart).TotalSeconds / total * 100)
                    + " fps=" + F((frames - framesStart) / total) + " gdi_start=" + gdiStart + " gdi_end=" + gdi);
                if (watching) Console.WriteLine("DODGE real time: episodes=" + meter.Episodes + " longest_under_70px=" + F(meter.Longest) + " s  final_distance=" + F(meter.Final));
            }
            Console.Out.Flush();
            return done;
        }
    }

    static class Checks
    {
        static string F(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        // Runs the real movement code against a scripted cursor on a simulated clock. The distance is measured every
        // 5 ms against the last frame drawn, which is what is on the screen.
        public static unsafe int Dodge(Options o)
        {
            if (o.CursorFile == null) throw new ArgumentException("--dodge needs --cursor <file>");
            Settings settings = Settings.Load(Path.Combine(o.BaseDir, Cfg.SettingsFile));
            Screen screen = Screen.Pick(settings.X);
            double width = o.Width > 0 ? o.Width : screen.LogicalWidth, k = screen.Scale;
            List<Band> bands = Data.Fixture(o.Hud);
            Body body; Skin skin;
            using (TextPainter text = new TextPainter())
            {
                body = new Body(bands, text);
                skin = new Skin(body, text, 2 * k, bands.Count > 0);
            }
            CursorScript script = new CursorScript(o.CursorFile);
            Snake snake = new Snake(body, width, 0, 7);
            Renderer renderer = new Renderer();
            Rows rows = new Rows();
            int w = (int)(width * k), h = (int)Math.Ceiling(Cfg.Height * k);
            uint[] buffer = new uint[w * h];
            DodgeMeter meter = new DodgeMeter();
            double t = 0, nextUpdate = 0, nextFrame = 0, shownD = snake.D, shownX = snake.SleepX, shownHidden = 0, lastInterval = 1e9;
            double hiddenMax = 0, leftMost = 1e9, rightMost = -1e9;
            Mode lastMode = snake.Mode;
            List<string> modes = new List<string>();
            Snake.CursorSource source = delegate(double now) { return script.At(now, snake); };
            fixed (uint* bits = buffer)
                while (t <= script.End)
                {
                    if (t >= nextUpdate - 1e-9)
                    {
                        snake.Update(t, source);
                        double interval = snake.FrameInterval(t);
                        if (interval < lastInterval) nextFrame = Math.Min(nextFrame, t);
                        lastInterval = interval;
                        if (snake.Dirty && t >= nextFrame - 0.002)
                        {
                            Array.Clear(buffer, 0, buffer.Length);
                            renderer.Draw(bits, w, w, h, snake, skin, 0, k);
                            snake.Drawn();
                            rows.Look(snake, skin, k);
                            shownD = snake.D; shownX = snake.SleepX; shownHidden = snake.Hidden;
                            nextFrame = t + (interval < 1e8 ? interval : 0);
                        }
                        nextUpdate = snake.NextEvent(t);
                        if (snake.Dirty || interval < 1e8) nextUpdate = Math.Min(nextUpdate, nextFrame);
                        nextUpdate = Math.Max(nextUpdate, t + 0.001);
                        if (snake.Mode != lastMode) { modes.Add(F(t) + " " + snake.Mode); lastMode = snake.Mode; }
                    }
                    Cursor c = script.At(t, snake);
                    double d = snake.Distance(c, shownD, shownX, shownHidden);
                    meter.Sample(d, t);
                    if (snake.Hidden > hiddenMax) hiddenMax = snake.Hidden;
                    double a, b;
                    snake.Extent(out a, out b);
                    if (a < leftMost) leftMost = a;
                    if (b > rightMost) rightMost = b;
                    t += 0.005;
                }
            Console.WriteLine("DODGE " + Path.GetFileName(o.CursorFile) + ": episodes=" + meter.Episodes + " longest_under_70px=" + F(meter.Longest)
                + " s  closest=" + (meter.Worst > 1e8 ? "-" : F(meter.Worst)) + " final=" + (meter.Final > 1e8 ? "-" : F(meter.Final))
                + " slipped_up=" + F(hiddenMax) + " x_range=" + F(leftMost) + ".." + F(rightMost) + "/" + F(width)
                + " painted_rows_y=" + rows.Text + " " + (meter.Longest <= 0.5 ? "PASS" : "FAIL"));
            Console.WriteLine("  modes: " + string.Join(", ", modes.ToArray()));
            return meter.Longest <= 0.5 ? 0 : 2;
        }

        // A still snake on the screen for a few seconds, for the click and capture checks from another process.
        public static int Show(Options o)
        {
            Settings settings = Settings.Load(Path.Combine(o.BaseDir, Cfg.SettingsFile));
            Screen screen = Screen.Pick(settings.X);
            List<Band> bands = Data.Fixture(o.Hud);
            Body body; Skin skin;
            using (TextPainter text = new TextPainter())
            {
                body = new Body(bands, text);
                skin = new Skin(body, text, 2 * screen.Scale, bands.Count > 0);
            }
            Snake snake = new Snake(body, screen.LogicalWidth, 0, 7);
            using (SnakeWindow window = new SnakeWindow(!o.Solid, !o.Capturable))
            {
                System.Text.StringBuilder points = new System.Text.StringBuilder();
                double[] at = { 8, body.Length * 0.2, body.Length * 0.4, body.Length * 0.55, body.Length * 0.7 };
                foreach (double s in at)
                {
                    Point p = snake.At(s);
                    points.Append((int)(screen.Left + p.X * screen.Scale)).Append(',').Append((int)(screen.Top + p.Y * screen.Scale)).Append(';');
                }
                double minX, maxX;
                snake.Extent(out minX, out maxX);
                Console.WriteLine("hwnd=" + window.Handle.ToInt64());
                Console.WriteLine("affinity=" + window.AffinityReport);
                Console.WriteLine("points=" + points.ToString().TrimEnd(';'));
                Console.WriteLine("rect=" + (int)(screen.Left + minX * screen.Scale) + "," + screen.Top + "," + (int)((maxX - minX) * screen.Scale) + "," + (int)Math.Ceiling(Cfg.Height * screen.Scale));
                Console.Out.Flush();
                // the parent says "go" once it has looked at the screen without the snake
                if (Console.ReadLine() == null) return 1;
                window.Present(screen, snake, skin, new Renderer(), 0);
                Console.WriteLine("shown");
                Console.Out.Flush();
                Stopwatch clock = Stopwatch.StartNew();
                Native.MSG msg;
                while (clock.Elapsed.TotalSeconds < o.Show)
                {
                    while (Native.PeekMessageW(out msg, IntPtr.Zero, 0, 0, 1)) { Native.TranslateMessage(ref msg); Native.DispatchMessageW(ref msg); }
                    System.Threading.Thread.Sleep(15);
                }
            }
            return 0;
        }
    }
}
