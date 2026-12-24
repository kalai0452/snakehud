// --cpgcheck: the Snake CPG brain and the two new ways to move, on a simulated clock. Exit code 0 = all pass.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;

namespace SnakeHud
{
    static class CpgCheck
    {
        static int failed;
        static double t;
        static Cursor mouse;
        static Snake snake;
        static List<Screen> all;
        static Screen at;

        static string F(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
        static void Say(string what, bool ok, string numbers) { if (!ok) failed++; Console.WriteLine((ok ? "PASS " : "FAIL ") + what.PadRight(34) + numbers); }

        static void Spine()
        {
            Cpg c = new Cpg(1);
            for (int i = 0; i < 3000; i++) c.Step(1.0 / 60, 0.05);
            double lag = 0;
            for (int i = 1; i < Cpg.N; i++) lag += c.Phase(i - 1) - c.Phase(i);          // + = the tail follows the head
            double waves = lag / (2 * Math.PI);
            Say("wave runs head to tail", Math.Abs(waves - Cfg.CpgWaves) < 0.1, "waves along the body=" + F(waves));
            c.Step(10, 0.05);                                                             // wake from sleep
            bool sane = true;
            for (int i = 0; i < Cpg.N; i++) sane &= !float.IsNaN(c.Phase(i)) && !float.IsNaN(c.Amplitude(i)) && Math.Abs(c.Amplitude(i)) < 2;
            Say("a 10 s gap does not blow up", sane, "");
            AppDomain.MonitoringIsEnabled = true;
            c.Aim(10, 20, -5);
            long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            Stopwatch clock = Stopwatch.StartNew();
            for (int i = 0; i < 200000; i++) c.Step(1.0 / 60, 0.05);
            clock.Stop();
            long bytes = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before;
            double core = clock.Elapsed.TotalSeconds / 200000 * 60 * 100;
            Say("brain: no allocations", bytes < 65536, "bytes in 200000 steps=" + bytes);
            Say("brain: under 0.2% of a core at 60 Hz", core < 0.2, "core=" + core.ToString("0.000", CultureInfo.InvariantCulture) + "%");
        }

        static void Start(Body body, double size, int seed, Way way)
        {
            Screen a = new Screen { Width = 2560, Height = 1440, WorkRight = 2560, WorkBottom = 1368, Scale = 1.5 };
            Screen b = new Screen { Left = 2560, Width = 1920, Height = 1080, WorkLeft = 2560, WorkRight = 4480, WorkBottom = 1032, Scale = 1 };
            all = new List<Screen> { a, b };
            at = b; t = 0; mouse = new Cursor();
            snake = new Snake(body, at.LogicalWidth, 0, seed);
            snake.Cpg = new Cpg(seed);
            Gates.Area(snake, at); Gates.Open(snake, at, a, null);
            snake.Size = size;
            snake.Way = way;
            snake.PlaceOut(900, 500, 0);
        }

        static void Step(double dt)
        {
            t += dt;
            snake.Update(t, delegate(double now) { return mouse; });
            if (snake.Through == 0) return;
            Screen to = Gates.Beside(at, all, snake.Through);
            Gates.Hand(snake, at, to, t); at = to;
            Gates.Open(snake, at, Gates.Beside(at, all, -1), Gates.Beside(at, all, 1));
        }

        static double Outside()
        {
            double a, b, c, d;
            snake.Bounds(out a, out b, out c, out d);
            double half = Cfg.BodyHalf * snake.Z;
            return Math.Max(Math.Max(half - a, b + half - snake.X1), Math.Max(half - c, d + half - snake.Y1));
        }

        static void Wander(Body body, double size)
        {
            double outside = 0, turn = 0, bow = 0, sharp = 1e9;
            int crossings = 0; bool nan = false;
            for (int seed = 1; seed <= 4; seed++)
            {
                Start(body, size, seed, Way.Roam);
                for (int i = 0; i < 1200; i++) Step(1.0 / 60);                    // settle in
                double was = double.NaN; double[] shift = new double[Cpg.N];
                for (int i = 0; i < Cpg.N; i++) shift[i] = snake.ShiftNow(i);
                Screen screen = at;
                for (int i = 0; i < 10000; i++)
                {
                    Step(1.0 / 60);
                    Point h = snake.At(0);
                    nan |= double.IsNaN(h.X) || double.IsNaN(h.Y);
                    double dir = Math.Atan2(h.Ty, h.Tx);
                    if (at == screen && !double.IsNaN(was)) turn = Math.Max(turn, Math.Abs(Math.Atan2(Math.Sin(dir - was), Math.Cos(dir - was))));
                    was = dir; screen = at;
                    for (int j = 0; j < Cpg.N; j++) { bow = Math.Max(bow, Math.Abs(snake.ShiftNow(j) - shift[j])); shift[j] = snake.ShiftNow(j); }
                    if (i % 6 != 0) continue;
                    if (!snake.Spanning && !snake.Crossing) outside = Math.Max(outside, Outside());
                    if (i % 60 == 0) sharp = Math.Min(sharp, snake.SharpestBend());
                }
                crossings += snake.Crossings;
            }
            bool ok = !nan && outside <= 0 && turn < 0.35 && bow < 1.5;
            Say("10000 ticks x4, size " + F(size), ok, "beyond_edge=" + F(Math.Max(0, outside)) + "px head_turn/tick=" + F(turn) + "rad shift_step=" + F(bow)
                + " sharpest=" + F(sharp) + "widths crossings=" + crossings + (nan ? " NaN" : ""));
        }

        // the pointer is put on the body; how long until the body is out from under it
        static void Clear(Body body, double size, bool usual)
        {
            double worst = 0, knot = 1e9; int cases = 0, slow = 0;
            double[] where = { 0.02, 0.3, 0.5, 0.7, 0.9 };
            foreach (double f in where)
                for (int seed = 1; seed <= 4; seed++)
                {
                    Start(body, size, seed, Way.Roam);
                    if (usual) snake.Cpg = null;
                    for (int i = 0; i < 900 + 37 * seed; i++) Step(1.0 / 60);
                    Point p = snake.At(snake.Body.Length * f);
                    if (p.X < 0 || p.X > snake.ScreenW) continue;
                    mouse = new Cursor(p.X + 2, p.Y + 3);
                    double took = 0;
                    for (int i = 1; i <= 90; i++) { Step(1.0 / 60); if (snake.Distance(mouse, snake.D, snake.SleepX, snake.Hidden) <= 0) took = i / 60.0; }
                    cases++; worst = Math.Max(worst, took); if (took > 0.35) { slow++; Console.WriteLine("   slow at=" + F(f) + " seed=" + seed + " took=" + F(took) + " " + snake.Tell() + " startles=" + snake.Startles + " exits=" + snake.Exits + " shift=" + F(snake.ShiftNow((int)(f * (Cpg.N - 1))))); }
                    Point head = snake.At(4);
                    for (double s = 110; s < snake.Body.Length - 60; s += 5)
                    {
                        Point q = snake.At(s);
                        knot = Math.Min(knot, Math.Sqrt((q.X - head.X) * (q.X - head.X) + (q.Y - head.Y) * (q.Y - head.Y)) / (2 * Cfg.BodyHalf * snake.Z));
                    }
                }
            if (usual) Console.Write("  (usual brain)  ");
            Say("pointer cleared, size " + F(size), usual || worst <= 0.35, "worst=" + F(worst) + "s slower_than_350ms=" + slow + "/" + cases + " head_to_body=" + F(knot) + "widths");
        }

        // the pointer comes to the middle of the body at an ordinary pace: it must bow and stay, not run off
        static void Ease(Body body, double size)
        {
            int cases = 0, ran = 0, under = 0;
            for (int seed = 1; seed <= 12; seed++)
            {
                Start(body, size, seed, Way.Roam);
                for (int i = 0; i < 900 + 37 * seed; i++) Step(1.0 / 60);
                Point p = snake.At(snake.Body.Length * 0.5);
                if (p.X < 100 || p.X > snake.ScreenW - 100 || p.Y < 200 || p.Y > snake.Y1 - 200) continue;
                double side = seed % 2 == 0 ? 1 : -1;
                cases++;
                bool fled = false;
                for (int i = 1; i <= 60; i++)                       // 200 px in one second
                {
                    mouse = new Cursor(p.X, p.Y + side * 200 * (1 - i / 60.0));
                    Step(1.0 / 60);
                    fled |= snake.Mode == Mode.Flee || snake.Mode == Mode.Exit;
                }
                for (int i = 0; i < 30; i++) Step(1.0 / 60);
                if (fled) ran++;
                if (snake.Distance(mouse, snake.D, snake.SleepX, snake.Hidden) <= 0) under++;
            }
            Say("eased onto the body, size " + F(size), cases > 0 && ran <= cases / 4 && under == 0, "cases=" + cases + " ran_off=" + ran + " still_under_pointer=" + under);
        }

        static void Coil(Body body, double size)
        {
            string note = ""; bool ok = true;
            for (int corner = 0; corner < 4; corner++)
            {
                Start(body, size, corner + 1, Way.Corner);
                snake.Corner = corner;
                double took = -1;
                while (t < 120) { Step(1.0 / 30); if (snake.CornerCoiled && snake.SpeedNow == 0) { took = t; break; } }
                for (int i = 0; i < 90; i++) Step(1.0 / 30);
                double a, b, c, d;
                snake.Bounds(out a, out b, out c, out d);
                double span = Math.Max(b - a, d - c) / snake.Body.Length / snake.Z;
                bool fine = took > 0 && Outside() <= 0 && span < 0.45;
                ok &= fine;
                note += " " + Cfg.CornerKeys[corner] + "=" + (took > 0 ? F(took) + "s span=" + F(span) : "never (" + snake.Tell() + ")");
            }
            Say("corner coil, size " + F(size), ok, note);
        }

        // work ends: to the corner and curled, also once nothing is left to show; work again: off it goes
        static void Done(TextPainter text, Body busy, Way way, bool spinal)
        {
            SnakeKind kind = Skins.All[Skins.Index("viper")];
            List<Band> done = new List<Band>(); done.Add(new Band("BOM", State.Done, 0.3));
            Start(busy, 1.5, 2, way);
            if (!spinal) snake.Cpg = null;
            for (int i = 0; i < 30 * 20; i++) Step(1.0 / 30);
            snake.SetBody(new Body(done, text, kind), t);
            double from = t, took = -1;
            while (t < from + 120) { Step(1.0 / 30); if (snake.CornerCoiled && snake.SpeedNow == 0) { took = t - from; break; } }
            snake.SetBody(new Body(new List<Band>(), text, kind), t);
            for (int i = 0; i < 30 * 10; i++) Step(1.0 / 30);
            bool stays = snake.Out && snake.CornerCoiled && Outside() <= 0;
            Point was = snake.At(0);
            snake.SetBody(busy, t);
            for (int i = 0; i < 30 * 8; i++) Step(1.0 / 30);
            Point now = snake.At(0);
            bool off = !snake.CornerCoiled && Math.Abs(now.X - was.X) + Math.Abs(now.Y - was.Y) > 100;
            Say("work ends, " + way + (spinal ? ", CPG" : ", classic"), took > 0 && stays && off,
                "curled_after=" + F(took) + "s stays_curled=" + stays + " leaves_on_new_work=" + off + (off ? "" : " (" + snake.Tell() + ")"));
        }

        static void Edge(Body body, double size)
        {
            Start(body, size, 3, Way.Edge);
            for (int i = 0; i < 30 * 40; i++) Step(1.0 / 30);
            double near = 0, samples = 0, outside = 0;
            for (int i = 0; i < 30 * 200; i++)
            {
                Step(1.0 / 30);
                if (i % 15 != 0) continue;
                outside = Math.Max(outside, Outside());
                for (double s = 0; s <= snake.Body.Length; s += 20)
                {
                    Point p = snake.At(s);
                    double d = Math.Min(Math.Min(p.X - snake.X0, snake.X1 - p.X), Math.Min(p.Y - snake.Y0, snake.Y1 - p.Y));
                    samples++; if (d < 70 * snake.Z) near++;
                }
            }
            Say("edge patrol, size " + F(size), near / samples > 0.9 && outside <= 0, "body_near_an_edge=" + F(100 * near / samples) + "% beyond_edge=" + F(Math.Max(0, outside)) + "px");
        }

        public static int Run()
        {
            Spine();
            using (TextPainter text = new TextPainter())
            {
                List<Band> l = new List<Band>();
                foreach (string name in new[] { "Tron HUD", "BOM", "CAM" }) l.Add(new Band(name, State.Working, 0.3));
                Body body = new Body(l, text, Skins.All[Skins.Index("viper")]);
                double[] sizes = { 0.75, 1.0, 1.5, 2.25 };
                foreach (double s in sizes) Wander(body, s);
                foreach (double s in sizes) { Clear(body, s, false); Clear(body, s, true); }
                foreach (double s in sizes) Ease(body, s);
                foreach (double s in sizes) Coil(body, s);
                foreach (double s in sizes) Edge(body, s);
                foreach (bool spinal in new[] { true, false }) { Done(text, body, Way.Roam, spinal); Done(text, body, Way.Edge, spinal); }
            }
            Console.WriteLine(failed == 0 ? "ALL PASS" : failed + " FAILED");
            return failed == 0 ? 0 : 2;
        }
    }
}
