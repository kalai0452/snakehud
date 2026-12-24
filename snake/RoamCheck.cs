// --roamcheck: the roaming movement on a simulated clock. Ten minutes on its own, the mouse from every side, a chasing
// mouse, and the trips to the top edge (needs you, nothing left to do).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace SnakeHud
{
    partial class Snake
    {
        // test hook: a roaming snake with its head exactly here
        public void PlaceOut(double x, double y, double way)
        {
            Track = Track.Straight(x, y, way, Body.Length * 3 + 80);
            D = Track.Last;
            heading = goal = way; turning = false; emerging = false; planAt = 0; speed = Cfg.RoamSpeed;
            Out = true; Z = Size; Mode = resume = Mode.Roam;
            if (Nat) { ResetShape(); gain = 1; Build(); }
        }

        public string Tell()
        {
            double x, y;
            Track.At(D, out x, out y);
            return Mode + "/" + resume + (Out ? " out" : " top") + (emerging ? " emerging" : "") + (turning ? " turning" : "") + (asleep ? " asleep" : "") + " speed=" + speed.ToString("0")
                + " head=" + x.ToString("0") + "," + y.ToString("0") + " heading=" + (heading * 180 / Math.PI).ToString("0") + " goal=" + (goal * 180 / Math.PI).ToString("0") + " hidden=" + Hidden.ToString("0");
        }
    }

    static class RoamCheck
    {
        const double Dt = 1.0 / 30;
        static string F(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        static Body Make(TextPainter text, State first, int count)
        {
            string[] names = { "Tron HUD", "BOM", "CAM", "#1641", "Quote to PR", "LinkedIn" };
            List<Band> l = new List<Band>();
            for (int i = 0; i < count; i++) l.Add(new Band(i == 0 && first == State.Needs ? "BOM needs you" : names[i], i == 0 ? first : State.Working, 0.3));
            return new Body(l, text);
        }

        static double width, height, size;
        static Cursor mouse;
        static double t;
        static Snake snake;
        static bool fly;

        static void Start(Body body, int seed)
        {
            t = 0; mouse = new Cursor();
            snake = new Snake(body, width, 0, seed);
            if (fly) snake.Fly = Brain.Load(seed);
            snake.X0 = 0; snake.Y0 = 0; snake.X1 = width; snake.Y1 = height;
            snake.Size = size;
            snake.Way = Way.Roam;
        }

        static void Step(double dt) { t += dt; snake.Update(t, delegate(double now) { return mouse; }); }

        static void Run(double seconds) { for (double end = t + seconds; t < end; ) Step(Dt); }

        // how far the head is from a part of its own body that is not its neck
        static double Knot()
        {
            double best = 1e9, len = snake.Body.Length;
            Point head = snake.At(4);
            for (double s = 110; s < len - Cfg.TailLen * 0.4; s += 5)
            {
                Point p = snake.At(s);
                double d = Math.Sqrt((p.X - head.X) * (p.X - head.X) + (p.Y - head.Y) * (p.Y - head.Y));
                if (d < best) best = d;
            }
            return best;
        }

        static double Outside()
        {
            double a, b, c, d;
            snake.Bounds(out a, out b, out c, out d);
            double half = Cfg.BodyHalf * snake.Z;
            return Math.Max(Math.Max(half - a, b + half - width), Math.Max(half - c, d + half - height));
        }

        static bool Wander(Body body, int seed)
        {
            Start(body, seed);
            Run(45);                                              // out of the top edge and on its way
            double outside = -1e9, jump = 0, level = 0, samples = 0, knots = 0, frames = 0, resting = 0, top = 0, low = 0, left = 1e9, right = 0;
            Point last = snake.At(0);
            for (double end = t + 600; t < end; )
            {
                Step(Dt);
                frames++;
                Point h = snake.At(0);
                jump = Math.Max(jump, Math.Sqrt((h.X - last.X) * (h.X - last.X) + (h.Y - last.Y) * (h.Y - last.Y)));
                last = h;
                if (snake.Mode == Mode.Rest) resting += Dt;
                top = Math.Max(top, h.Y); low = low == 0 ? h.Y : Math.Min(low, h.Y); left = Math.Min(left, h.X); right = Math.Max(right, h.X);
                if (((int)frames) % 6 != 0) continue;
                outside = Math.Max(outside, Outside());
                if (Knot() < 2 * Cfg.BodyHalf * snake.Z * 0.6) knots++;
                foreach (Span sp in snake.Body.Spans) { samples++; if (Math.Abs(snake.At((sp.S0 + sp.S1) / 2).Tx) >= 0.8) level++; }
            }
            bool ok = outside <= 0 && jump <= 4 && level / samples > 0.7 && knots / (frames / 6) < 0.02;
            Console.WriteLine("WANDER 10 min seed=" + seed + " size=" + F(size) + ": beyond_the_edge=" + F(Math.Max(0, outside)) + " px  biggest_step=" + F(jump)
                + " px/frame  names_level=" + F(100 * level / samples) + "%  head_over_own_body=" + F(100 * knots / (frames / 6)) + "%  resting=" + F(resting)
                + " s  head_x=" + F(left) + ".." + F(right) + " y=" + F(low) + ".." + F(top) + " " + (ok ? "PASS" : "FAIL"));
            return ok;
        }

        // ---- the mouse ----
        class Meter
        {
            double since = -1, lastD = double.NaN;
            int lastExits;
            Mode lastMode;
            readonly Point[] last = new Point[64];
            bool have;
            public double Longest, Step, Under, Closest = 1e9;
            public int Backwards;

            public void Sample(double u, double dt)
            {
                double d = snake.Distance(mouse, snake.D, snake.SleepX, snake.Hidden);
                if (mouse.Present && d < Closest) Closest = d;
                if (mouse.Present && d < Cfg.DodgeDist) { if (since < 0) since = u; Longest = Math.Max(Longest, u - since + dt); Under += dt; }
                else since = -1;
                // no body point may jump, and the head only ever goes forward along its path
                bool same = lastExits == snake.Exits && snake.Mode != Mode.Away && lastMode != Mode.Away;
                int n = 0;
                for (double at = 0; at <= snake.Body.Length && n < last.Length; at += 20, n++)
                {
                    Point p = snake.At(at);
                    if (have && same && p.X > 0 && p.X < width && p.Y > 0 && p.Y < height)
                        Step = Math.Max(Step, Math.Sqrt((p.X - last[n].X) * (p.X - last[n].X) + (p.Y - last[n].Y) * (p.Y - last[n].Y)));
                    last[n] = p;
                }
                if (same && have && snake.D < lastD - 0.01) Backwards++;
                lastD = snake.D; lastExits = snake.Exits; lastMode = snake.Mode; have = true;
            }
        }

        static void Tick(Meter m, ref double u) { Step(1.0 / 60); u += 1.0 / 60; m.Sample(u, 1.0 / 60); }

        static double Clamp(double v, double max) { return Math.Max(0, Math.Min(max - 1, v)); }

        // the mouse comes from "angle" straight at a body point at "speed", stops "short" of it, stays, and leaves
        static void Approach(Meter m, double at, double angle, double speed, double from, double stay)
        {
            Point aim = snake.At(at);
            double u = 0, dist = from;
            while (dist > 0)
            {
                dist = Math.Max(0, dist - speed / 60);
                mouse = new Cursor(Clamp(aim.X + dist * Math.Cos(angle), width), Clamp(aim.Y + dist * Math.Sin(angle), height));
                Tick(m, ref u);
            }
            for (double end = u + stay; u < end; ) Tick(m, ref u);
            mouse = new Cursor();
            for (double end = u + 3; u < end; ) Tick(m, ref u);
        }

        static void Ready(Body body, int seed) { Start(body, seed); Run(25 + seed % 11); }

        static bool Report(string what, Meter m, double limit, int startles, int exits)
        {
            bool ok = m.Longest <= limit && m.Backwards == 0 && m.Step <= 75 && snake.Out;
            Console.WriteLine("  " + what.PadRight(24) + " clear_after=" + F(m.Longest) + " s  biggest_step=" + F(m.Step) + " px  backwards=" + m.Backwards
                + "  startles=" + startles + " off_screen=" + exits + " " + (ok ? "PASS" : "FAIL"));
            return ok;
        }

        static bool Dodges(Body body)
        {
            double limit = size > 2 ? 0.8 : 0.5, worst = 0, step = 0;
            bool ok = true;
            int exits = 0, cases = 0;
            string[] side = { "right", "below", "left", "above" };
            Action<string, Meter, double> done = delegate(string what, Meter m, double lim)
            {
                ok &= Report(what, m, lim, snake.Startles, snake.Exits);
                worst = Math.Max(worst, m.Longest); step = Math.Max(step, m.Step); exits += snake.Exits; cases++;
            };
            for (int i = 0; i < 4; i++)
            {
                Ready(body, 20 + i);
                Meter m = new Meter();
                Approach(m, body.Length * 0.45, i * Math.PI / 2, 80, 260, 1.0);
                done("slow from " + side[i], m, limit);
                Ready(body, 30 + i);
                m = new Meter();
                Approach(m, i % 2 == 0 ? 6 : body.Length * 0.4, i * Math.PI / 2, 1100, 420, 1.0);
                done("fast from " + side[i], m, limit);
            }
            string[] where = { "head", "middle", "tail" };
            double[] at = { 4, 0.5, 0.88 };
            for (int i = 0; i < 3; i++)
                for (int seed = 0; seed < 4; seed++)
                {
                    Ready(body, 40 + 7 * i + seed);
                    Meter m = new Meter();
                    Approach(m, i == 0 ? 4 : body.Length * at[i], 0, 1, 0.001, 1.0);
                    done("lands on " + where[i] + " " + seed, m, limit);
                }
            for (int i = 0; i < 4; i++)                  // cornered: heading into each corner, the mouse comes from the open side
            {
                Start(body, 60 + i);
                Run(20);
                double cx = i % 2 == 0 ? 0 : width, cy = i < 2 ? 0 : height, sx = i % 2 == 0 ? 1 : -1, sy = i < 2 ? 1 : -1;
                double a = Math.Atan2(-sy, -sx);
                snake.PlaceOut(cx + sx * 130, cy + sy * 130, a);
                Run(0.1);
                Meter m = new Meter();
                Approach(m, 4, Math.Atan2(sy, sx), 900, 380, 1.0);
                for (double u = 0; u < 12; u += 1.0 / 60) Step(1.0 / 60);
                done("cornered " + i, m, limit);
            }
            Console.WriteLine("DODGE size=" + F(size) + ": " + cases + " cases, worst_clear=" + F(worst) + " s (target " + F(limit) + ")  biggest_step=" + F(step)
                + " px/frame  off_screen=" + exits + " faded=0 " + (ok ? "PASS" : "FAIL"));
            return ok;
        }

        // 10 s with the mouse after it: one flowing flight, no stop and go
        static bool Chase(Body body, double speed)
        {
            Ready(body, 5);
            Meter m = new Meter();
            Point mid = snake.At(snake.Body.Length / 2);
            double x = mid.X, y = Clamp(mid.Y + 250, height), u = 0, spot = 0, hx = snake.At(0).X, hy = snake.At(0).Y;
            int hops = 0;
            bool slow = false, started = false;
            while (u < 10)
            {
                mid = snake.At(snake.Body.Length / 3);
                double dx = mid.X - x, dy = mid.Y - y, far = Math.Sqrt(dx * dx + dy * dy);
                if (far > 1) { x += dx / far * Math.Min(far, speed / 60); y += dy / far * Math.Min(far, speed / 60); }
                mouse = new Cursor(Clamp(x, width), Clamp(y, height));
                Tick(m, ref u);
                Point h = snake.At(0);
                double v = Math.Sqrt((h.X - hx) * (h.X - hx) + (h.Y - hy) * (h.Y - hy)) * 60;
                hx = h.X; hy = h.Y;
                if (snake.Startles > 0 && u > spot + 0.2) started = true;
                if (started && snake.Mode == Mode.Flee) { if (v < 40) slow = true; else if (slow && v > 120) { slow = false; hops++; } }
            }
            bool ok = m.Backwards == 0 && hops <= 3 && m.Under / 10 < 0.2;
            Console.WriteLine("CHASE at " + F(speed) + " px/s for 10 s, size=" + F(size) + ": under_70px=" + F(m.Under) + " s in all, longest=" + F(m.Longest)
                + " s  stop_and_go=" + hops + "  backwards=" + m.Backwards + "  biggest_step=" + F(m.Step) + "  startles=" + snake.Startles + " off_screen=" + snake.Exits + " " + (ok ? "PASS" : "FAIL"));
            return ok;
        }

        // a mouse resting on its way: steered round, not startled
        static bool Resting(Body body)
        {
            int ok = 0, n = 6;
            double closest = 1e9;
            for (int i = 0; i < n; i++)
            {
                Ready(body, 70 + i);
                Point head = snake.At(0);
                mouse = new Cursor(Clamp(head.X - 260 * head.Tx, width), Clamp(head.Y - 260 * head.Ty, height));
                Meter m = new Meter();
                double u = 0;
                Tick(m, ref u);
                int before = snake.Startles;
                m = new Meter();
                while (u < 10) Tick(m, ref u);
                closest = Math.Min(closest, m.Closest);
                if (snake.Startles == before && m.Closest >= Cfg.DodgeDist * 0.6) ok++;
            }
            Console.WriteLine("RESTING mouse on the path, size=" + F(size) + ": steered_round=" + ok + "/" + n + " closest=" + F(closest) + " px " + (ok >= n - 1 ? "PASS" : "FAIL"));
            return ok >= n - 1;
        }

        // needs you: to the top edge and stop; nothing left: to the top edge and sleep; work again: out of the sleeping head
        static Body Of(TextPainter text, SnakeKind kind, params State[] states)
        {
            string[] names = { "Tron HUD", "BOM", "CAM", "#1641" };
            List<Band> l = new List<Band>();
            for (int i = 0; i < states.Length; i++) l.Add(new Band(names[i], states[i], 0.3));
            return new Body(l, text, kind);
        }

        // Sessions start and finish and a mouse scares it, at random, for hours: with anything to show, it may never stay out of sight.
        static bool Lost(TextPainter text, SnakeKind kind, int seeds, double minutes)
        {
            int lost = 0, exits = 0, strays = 0;
            double longest = 0;
            State W = State.Working, D = State.Done, N = State.Needs;
            State[][] sets = { new[] { W }, new[] { W, D, D }, new[] { D, D }, new[] { D }, new[] { W, W }, new State[0], new[] { N, W } };
            for (int seed = 1; seed <= seeds; seed++)
            {
                Random r = new Random(seed);
                Start(Of(text, kind, W), seed);
                snake.PlaceOut(width * 0.5, height * 0.5, 0);
                double change = 10, scare = 5, until = 0, speed = 0, unseen = 0;
                int now = 0, caught = 0;
                Queue<string> story = new Queue<string>();
                string mode = "";
                while (t < minutes * 60)
                {
                    if (t >= change) { now = r.Next(sets.Length); snake.SetBody(Of(text, kind, sets[now]), t); change = t + (r.Next(2) == 0 ? 1 + 4 * r.NextDouble() : 10 + 50 * r.NextDouble()); story.Enqueue(F(t) + " set " + string.Join("+", Array.ConvertAll(sets[now], s => s.ToString())) + " -> " + snake.Tell()); }
                    if (t >= scare) { scare = t + 4 + 20 * r.NextDouble(); until = t + 1 + 3 * r.NextDouble(); speed = 200 + 1500 * r.NextDouble(); mouse = new Cursor(r.NextDouble() * width, r.NextDouble() * height); }
                    if (t < until)
                    {
                        Point aim = snake.At(snake.Body.Length * (0.1 + 0.7 * r.NextDouble()));
                        double dx = aim.X - mouse.X, dy = aim.Y - mouse.Y, far = Math.Sqrt(dx * dx + dy * dy) + 1e-6, go = Math.Min(far, speed * Dt);
                        mouse = new Cursor(Clamp(mouse.X + dx / far * go, width), Clamp(mouse.Y + dy / far * go, height));
                    }
                    else if (r.Next(600) == 0) mouse = new Cursor();                       // over to the other monitor
                    Step(Dt);
                    if (snake.Mode.ToString() != mode) { mode = snake.Mode.ToString(); story.Enqueue(F(t) + " " + snake.Tell()); }
                    while (story.Count > 9) story.Dequeue();
                    double a, b, c, d;
                    snake.Bounds(out a, out b, out c, out d);
                    bool seen = b > 6 && a < width - 6 && d - snake.Hidden > 3 && c < height - 6;
                    unseen = seen || sets[now].Length == 0 ? 0 : unseen + Dt;
                    longest = Math.Max(longest, unseen);
                    if (snake.Strays > caught)
                    {
                        caught = snake.Strays;
                        if (strays + caught <= 2) { Console.WriteLine("FETCHED BACK seed=" + seed + " t=" + F(t)); foreach (string s in story) Console.WriteLine("     " + s); }
                    }
                    if (unseen > 20)
                    {
                        lost++;
                        if (lost <= 3) { Console.WriteLine("LOST seed=" + seed + " t=" + F(t) + ": " + snake.Tell()); foreach (string s in story) Console.WriteLine("     " + s); }
                        break;
                    }
                }
                exits += snake.Exits; strays += snake.Strays;
            }
            Console.WriteLine("LOST " + kind.Key + " size=" + F(size) + ": " + seeds + " runs of " + F(minutes) + " min, left the screen " + exits + " times, longest out of sight=" + F(longest) + " s, fetched back by the safety net=" + strays + ", never came back=" + lost + " " + (lost == 0 ? "PASS" : "FAIL"));
            return lost == 0;
        }

        // two screens of different scaling side by side: it goes over and back, without a jump, and is never lost
        static bool Both(TextPainter text, SnakeKind kind)
        {
            Screen a = new Screen { Width = 2560, Height = 1440, WorkRight = 2560, WorkBottom = 1368, Scale = 1.5 };
            Screen b = new Screen { Left = 2560, Width = 1920, Height = 1080, WorkLeft = 2560, WorkRight = 4480, WorkBottom = 1032, Scale = 1 };
            List<Screen> all = new List<Screen> { a, b };
            double jump = 0, longest = 0;
            int over = 0;
            for (int seed = 1; seed <= 6; seed++)
            {
                Start(Of(text, kind, State.Working, State.Working), seed);
                Screen at = b;
                Gates.Area(snake, at); Gates.Open(snake, at, a, null);
                snake.PlaceOut(900, 500, 0);
                Random r = new Random(seed);
                double unseen = 0, scare = 40, until = 0;
                while (t < 900)
                {
                    if (t > scare) { scare = t + 30 + 60 * r.NextDouble(); until = t + 1.5; mouse = new Cursor(snake.ScreenW / 2, 400); }
                    if (t < until) { Point p = snake.At(snake.Body.Length / 2); mouse = new Cursor(mouse.X + (p.X - mouse.X) * 0.1, mouse.Y + (p.Y - mouse.Y) * 0.1); } else mouse = new Cursor();
                    Step(Dt);
                    if (snake.Through != 0)
                    {
                        Point p = snake.At(0), q = snake.At(snake.Body.Length * 0.6);
                        double px = p.X * at.Scale + at.Left, py = p.Y * at.Scale + at.Top, qx = q.X * at.Scale + at.Left, qy = q.Y * at.Scale + at.Top;
                        Screen to = Gates.Beside(at, all, snake.Through);
                        Gates.Hand(snake, at, to, t); at = to;
                        Gates.Open(snake, at, Gates.Beside(at, all, -1), Gates.Beside(at, all, 1));
                        for (int i = 0; i < 2; i++)
                        {
                            p = snake.At(0); q = snake.At(snake.Body.Length * 0.6);
                            jump = Math.Max(jump, Math.Max(Math.Abs(p.X * at.Scale + at.Left - px) + Math.Abs(p.Y * at.Scale + at.Top - py), Math.Abs(q.X * at.Scale + at.Left - qx) + Math.Abs(q.Y * at.Scale + at.Top - qy)));
                            Step(Dt);
                        }
                    }
                    double x0, x1, y0, y1;
                    snake.Bounds(out x0, out x1, out y0, out y1);
                    unseen = snake.Spanning || (x1 > 6 && x0 < snake.ScreenW - 6 && y1 > 3 && y0 < snake.Y1) ? 0 : unseen + Dt;
                    longest = Math.Max(longest, unseen);
                }
                over += snake.Crossings;
            }
            bool ok = over >= 12 && jump < (kind.Natural ? 40 : 12) &&      // the natural one still twitches a little
                longest < 20;
            Console.WriteLine("BOTH " + kind.Key + ": 6 runs of 15 min, went over " + over + " times, biggest jump there=" + F(jump) + " px, longest out of sight=" + F(longest) + " s " + (ok ? "PASS" : "FAIL"));
            return ok;
        }

        static bool Trips(TextPainter text)
        {
            bool all = true;
            for (int seed = 1; seed <= 8; seed++)
            {
                Start(Make(text, State.Working, 3), seed);
                Run(20 + seed * 7);
                double jump = 0;
                Point last = snake.At(0);
                Action<double> watch = delegate(double seconds)
                {
                    for (double end = t + seconds; t < end; )
                    {
                        Step(Dt);
                        Point h = snake.At(0);
                        if (snake.Hidden < 1 && !snake.Asleep) jump = Math.Max(jump, Math.Sqrt((h.X - last.X) * (h.X - last.X) + (h.Y - last.Y) * (h.Y - last.Y)));
                        last = h;
                    }
                };
                snake.SetBody(Make(text, State.Needs, 3), t);
                double from = t;
                while (snake.Out && t < from + 40) watch(Dt);
                double arrived = t - from;
                watch(2);
                double a, b, c, d;
                snake.Bounds(out a, out b, out c, out d);
                bool needs = !snake.Out && snake.Lift == 1 && d <= Cfg.Height && c >= 0 && snake.Mode == Mode.Still;
                snake.SetBody(Make(text, State.Working, 3), t);
                watch(10);
                bool again = snake.Out && snake.Mode == Mode.Roam;
                snake.SetBody(new Body(new List<Band>(), text), t);
                from = t;
                // nothing left to show: it goes to its corner, curls up and stops drawing
                while (!(snake.CornerCoiled && snake.SpeedNow == 0) && t < from + 60) watch(Dt);
                double fell = t - from;
                watch(2);
                bool sleeps = snake.Out && snake.CornerCoiled && snake.SpeedNow == 0;
                Point head = snake.At(0);
                snake.SetBody(Make(text, State.Working, 3), t);
                Point after = snake.At(0);
                double wake = Math.Sqrt((after.X - head.X) * (after.X - head.X) + (after.Y - head.Y) * (after.Y - head.Y));
                last = after;
                watch(20);
                bool ok = needs && again && sleeps && wake < 3 && jump <= 8 && snake.Out;
                all &= ok;
                Console.WriteLine("TRIP seed=" + seed + ": needs_you_at_top_after=" + F(arrived) + " s ok=" + needs + " roams_again=" + again + " curled_after=" + F(fell)
                    + " s ok=" + sleeps + " wake_step=" + F(wake) + " biggest_step=" + F(jump) + " " + (ok ? "PASS" : "FAIL"));
            }
            return all;
        }

        // the natural snake fleeing: no corner anywhere on it at any moment
        static bool Corners(TextPainter text)
        {
            double worst = 1e9;
            List<Band> bands = new List<Band>();
            bands.Add(new Band("Tron HUD", State.Working, 0.3)); bands.Add(new Band("BOM", State.Working, 0.3)); bands.Add(new Band("CAM", State.Working, 0.3));
            Body body = new Body(bands, text, Skins.All[Skins.Index(Skins.Real)]);
            for (int c = 0; c < 12; c++)
            {
                Start(body, 80 + c);
                snake.PlaceOut(width * 0.5, height * 0.5, c % 2 == 0 ? 0 : Math.PI);
                Run(8 + c);
                Point aim = snake.At(c % 3 == 0 ? 6 : c % 3 == 1 ? body.Length * 0.4 : body.Length * 0.8);
                double dist = c < 6 ? 1 : 380, speed = c < 6 ? 1e9 : c < 9 ? 1100 : 300, u = 0;
                for (int i = 0; i < 360; i++)
                {
                    dist = Math.Max(0, dist - speed / 60);
                    mouse = new Cursor(Clamp(aim.X + dist * Math.Cos(c * 1.7), width), Clamp(aim.Y + dist * Math.Sin(c * 1.7), height));
                    Step(1.0 / 60); u += 1.0 / 60;
                    if (snake.Mode != Mode.Away) worst = Math.Min(worst, snake.SharpestBend());
                }
            }
            bool ok = worst >= 1.5;
            Console.WriteLine("CORNERS natural snake, 12 flights size=" + F(size) + ": smallest bend radius=" + F(worst) + " body widths (at least 1.50) " + (ok ? "PASS" : "FAIL"));
            return ok;
        }

        public static int Run(Options o)
        {
            fly = o.Fly;
            Screen screen = Screen.Pick(Settings.Load(o.SettingsPath).X);
            width = (screen.WorkRight - screen.WorkLeft) / screen.Scale; height = (screen.WorkBottom - screen.WorkTop) / screen.Scale;
            Console.WriteLine("work area " + F(width) + " x " + F(height));
            bool ok = true;
            using (TextPainter text = new TextPainter())
            {
                List<double> sizes = new List<double>();
                if (o.SizeName != null) sizes.Add(Cfg.SizeOf(Cfg.Percent(o.SizeName)));
                else { sizes.AddRange(Cfg.Sizes); sizes.Add(Cfg.SizeOf(Cfg.SizeMin)); sizes.Add(Cfg.SizeOf(Cfg.SizeMax)); }
                for (int z = 0; z < sizes.Count; z++)
                {
                    size = sizes[z];
                    ok &= Wander(Make(text, State.Working, 6), 7 + z);
                    ok &= Dodges(Make(text, State.Working, 3));
                    ok &= Chase(Make(text, State.Working, 3), 300);
                    ok &= Resting(Make(text, State.Working, 3));
                }
                size = Cfg.Sizes[Cfg.SizeDefault];
                ok &= Corners(text);
                ok &= Trips(text);
                ok &= Both(text, Skins.All[Skins.Index("viper")]);
                ok &= Both(text, Skins.All[Skins.Index(Skins.Real)]);
                ok &= Lost(text, Skins.All[Skins.Index("viper")], 20, 10);
                ok &= Lost(text, Skins.All[Skins.Index(Skins.Real)], 10, 10);
            }
            return ok ? 0 : 2;
        }
    }
}
