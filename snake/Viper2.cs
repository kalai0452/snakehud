// --frames --scene v2: the pictures of the natural snake. --vipercheck: its numbers on a simulated clock.
// --ref <dir>: reference photos for the local side-by-side only (never committed).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;

namespace SnakeHud
{
    class ViperRun
    {
        public Snake Snake;
        public Skin Skin;
        public Renderer Renderer = new Renderer();
        public Cursor Mouse;
        public double T;
        public static int Names = Cfg.Usual;

        public static List<Band> Bands(int count)
        {
            string[] names = { "Tron HUD", "BOM", "CAM", "#1641", "Quote to PR", "LinkedIn" };
            State[] states = { State.Working, State.Working, State.Working, State.Anti, State.Done, State.Working };
            List<Band> l = new List<Band>();
            for (int i = 0; i < count; i++) l.Add(new Band(names[i], states[i], 0.3));
            return l;
        }

        public ViperRun(int sessions, int size, double w, double h, double k, int seed)
        {
            SnakeKind kind = Skins.All[Skins.Index(Skins.Real)];
            using (TextPainter text = new TextPainter(Names))
            {
                Body body = new Body(Bands(sessions), text, kind);
                Snake = new Snake(body, w, 0, seed);
                if (k > 0) Skin = new Skin(body, text, k * Math.Max(2, 1.2 * Cfg.Sizes[size]), true, Cfg.NaturalNamesOnBody);
            }
            Snake.X0 = 0; Snake.Y0 = 0; Snake.X1 = w; Snake.Y1 = h;
            Snake.Size = Cfg.Sizes[size];
            Snake.RestsAllowed = false;
            Snake.Way = Way.Roam;
        }

        public void Step(double dt)
        {
            T += dt;
            Snake.Update(T, delegate(double now) { return Mouse; });
        }

        public void Run(double seconds) { for (double end = T + seconds; T < end - 1e-9; ) Step(1.0 / 30); }

        public unsafe Bitmap Shot(double left, double top, double w, double h, double k, int back)
        {
            int pw = (int)Math.Round(w * k), ph = (int)Math.Round(h * k);
            uint[] buffer = new uint[pw * ph];
            fixed (uint* bits = buffer) Renderer.Draw(bits, pw, pw, ph, Snake, Skin, left, k, top);
            Bitmap bmp = new Bitmap(pw, ph, PixelFormat.Format32bppArgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, pw, ph), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < ph; y++)
            {
                uint* to = (uint*)((byte*)data.Scan0 + y * data.Stride);
                for (int x = 0; x < pw; x++)
                {
                    uint s = buffer[y * pw + x], keep = 255 - (s >> 24);
                    uint r = ((s >> 16) & 255) + (uint)((back >> 16) & 255) * keep / 255, g = ((s >> 8) & 255) + (uint)((back >> 8) & 255) * keep / 255,
                        b = (s & 255) + (uint)(back & 255) * keep / 255;
                    to[x] = 0xFF000000u | (Math.Min(r, 255u) << 16) | (Math.Min(g, 255u) << 8) | Math.Min(b, 255u);
                }
            }
            bmp.UnlockBits(data);
            return bmp;
        }

        public void Around(out double left, out double top, out double w, out double h, double pad)
        {
            double a, b, c, d;
            Snake.Bounds(out a, out b, out c, out d);
            Snake.TagBounds(ref a, ref b, ref c, ref d, 0);
            left = a - pad; top = c - pad; w = b - a + 2 * pad; h = d - c + 2 * pad;
        }
    }

    static partial class Frames
    {
        static void Put(Bitmap b, string dir, string name)
        {
            string path = Path.Combine(dir, name + ".png");
            b.Save(path, ImageFormat.Png);
            b.Dispose();
            Console.WriteLine(path);
        }

        static void Arrow(Graphics g, float x, float y, float k)
        {
            float[,] a = { { 0, 0 }, { 0, 16.5f }, { 3.9f, 12.9f }, { 6.6f, 18.8f }, { 9.2f, 17.6f }, { 6.6f, 11.9f }, { 11.8f, 11.9f } };
            PointF[] p = new PointF[7];
            for (int i = 0; i < 7; i++) p[i] = new PointF(x + a[i, 0] * k, y + a[i, 1] * k);
            g.FillPolygon(Brushes.White, p);
            g.DrawPolygon(Pens.Black, p);
        }

        static void Text(Graphics g, string s, float x, float y)
        {
            using (Font f = new Font("Arial", 11))
            {
                g.FillRectangle(Brushes.Black, x - 2, y - 1, g.MeasureString(s, f).Width + 4, 19);
                g.DrawString(s, f, Brushes.Yellow, x, y);
            }
        }

        // a roaming snake with its head in the middle of a w x h area
        static ViperRun Out(int sessions, int size, double w, double h, double k, int seed, double run)
        {
            ViperRun v = new ViperRun(sessions, size, w, h, k, seed);
            v.Snake.PlaceOut(w * 0.66, h * 0.5, 0);
            v.Run(run);
            return v;
        }

        static int V2(Options o, double scale)
        {
            string dir = o.Frames;
            double left, top, w, h;
            ViperRun.Names = o.Names;

            // side by side with the photos, the same body width (14 units x Large x 2)
            ViperRun v = Out(3, 2, 1900, 1100, 2, 5, 3);
            v.Around(out left, out top, out w, out h, 30);
            using (Bitmap ours = v.Shot(left, top, w, h, 2, 0x8A8678))
            {
                Bitmap photos = o.Ref != null ? new Bitmap(Path.Combine(o.Ref, "close.png")) : null;
                int pw = 0, ph = 0;
                if (photos != null) { pw = 1400 + 840; ph = 1850; }
                using (Bitmap page = new Bitmap(ours.Width + pw, Math.Max(ours.Height, ph), PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(page))
                {
                    g.Clear(Color.Black);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(ours, 0, 0, ours.Width, ours.Height);
                    if (photos != null)
                    {
                        g.DrawImage(photos, new Rectangle(ours.Width, 0, 1400, 1850), new Rectangle(850, 665, 499, 660), GraphicsUnit.Pixel);
                        g.DrawImage(photos, new Rectangle(ours.Width + 1400, 0, 840, 638), new Rectangle(850, 0, 840, 638), GraphicsUnit.Pixel);
                        photos.Dispose();
                    }
                    page.Save(Path.Combine(dir, "v2_side_by_side.png"), ImageFormat.Png);
                    Console.WriteLine(Path.Combine(dir, "v2_side_by_side.png"));
                }
            }

            // the skin at 4x beside photo 15 at the same body width (local comparison only)
            v = Out(1, 1, 1600, 900, 4, 5, 3);
            {
                Point mid = v.Snake.At(v.Snake.Body.Length * 0.4);
                using (Bitmap ours = v.Shot(mid.X - 80, mid.Y - 65, 160, 130, 4, 0x3A3934))
                using (Bitmap photos = o.Ref != null ? new Bitmap(Path.Combine(o.Ref, "close.png")) : null)
                using (Bitmap page = new Bitmap(photos == null ? 640 : 1280, 520, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(page))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(ours, 0, 0, 640, 520);
                    // the photo's body is about 62 px wide, ours at 4x Medium 84
                    if (photos != null) g.DrawImage(photos, new Rectangle(640, 0, 640, 520), new Rectangle(1030, 90, 473, 384), GraphicsUnit.Pixel);
                    page.Save(Path.Combine(dir, "v2_skin_close.png"), ImageFormat.Png);
                    Console.WriteLine(Path.Combine(dir, "v2_skin_close.png"));
                }
            }

            // the head, Medium, four times
            v = Out(1, 1, 1600, 900, 4, 3, 4);
            v.Snake.Tongue = 1;
            Point head = v.Snake.At(20);
            Put(v.Shot(head.X - 75, head.Y - 55, 150, 110, 4 * 1.0, 0x55524A), dir, "v2_head_4x");

            // real size: Medium and Large, 1, 3 and 6 sessions, dark and light
            {
                int pw = (int)(1600 * scale), ph = (int)(760 * scale);
                using (Bitmap page = new Bitmap(pw * 2, ph * 6, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(page))
                {
                    int row = 0;
                    for (int size = 1; size <= 2; size++)
                        foreach (int n in new int[] { 1, 3, 6 })
                        {
                            v = Out(n, size, 1600, 760, scale, 11 + n + size, 4);
                            for (int c = 0; c < 2; c++)
                                using (Bitmap one = v.Shot(0, 0, 1600, 760, scale, c == 0 ? 0x1E1E1E : 0xF3F3F3))
                                {
                                    g.DrawImage(one, c * pw, row * ph, pw, ph);
                                    g.DrawRectangle(Pens.Gray, c * pw, row * ph, pw, ph);
                                    Text(g, (size == 1 ? "Medium, " : "Large, ") + n + " sessions", c * pw + 6, row * ph + 6);
                                }
                            row++;
                        }
                    page.Save(Path.Combine(dir, "v2_real_size.png"), ImageFormat.Png);
                    Console.WriteLine(Path.Combine(dir, "v2_real_size.png"));
                }
            }

            // creeping: every 0.5 s for 12 s from one fixed view
            v = Out(3, 1, 1707, 1000, 1, 21, 6);
            {
                double right = -1e9, bottom = -1e9;
                left = 1e9; top = 1e9;
                for (int n = 0; n < 24; n++)
                {
                    v.Run(0.5);
                    double l, t, ww, hh;
                    v.Around(out l, out t, out ww, out hh, 25);
                    left = Math.Min(left, l); top = Math.Min(top, t); right = Math.Max(right, l + ww); bottom = Math.Max(bottom, t + hh);
                }
                w = right - left; h = bottom - top;
                v = Out(3, 1, 1707, 1000, 1, 21, 6);
                int cw = (int)w, ch = (int)h;
                using (Bitmap page = new Bitmap(cw * 4, ch * 6, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(page))
                {
                    double from = v.Snake.D;
                    for (int n = 0; n < 24; n++)
                    {
                        v.Run(0.5);
                        using (Bitmap one = v.Shot(left, top, w, h, 1, 0x2A2A2D)) g.DrawImage(one, (n % 4) * cw, (n / 4) * ch, cw, ch);
                        g.DrawRectangle(Pens.Gray, (n % 4) * cw, (n / 4) * ch, cw, ch);
                        Text(g, ((n + 1) * 0.5).ToString("0.0", CultureInfo.InvariantCulture) + " s  +" + (v.Snake.D - from).ToString("0") + " px", (n % 4) * cw + 4, (n / 4) * ch + 4);
                    }
                    page.Save(Path.Combine(dir, "v2_creep.png"), ImageFormat.Png);
                    Console.WriteLine(Path.Combine(dir, "v2_creep.png"));
                }
            }

            // the loose coil
            v = Out(3, 1, 1400, 900, 2, 9, 5);
            v.Snake.RestsAllowed = true;
            v.Snake.ForceCoil(v.T);
            v.Run(8);
            v.Around(out left, out top, out w, out h, 30);
            Put(v.Shot(left, top, w, h, 2, 0x3A3934), dir, "v2_coil");

            // the mouse comes near slowly: freeze, head turns, neck draws into an S
            v = Out(3, 1, 1400, 900, 2, 9, 5);
            {
                Point at = v.Snake.At(0), back = v.Snake.At(60);
                double a = Math.Atan2(at.Y - back.Y, at.X - back.X) + 0.9, far = 260;
                for (int n = 0; n < 90; n++)
                {
                    if (v.Snake.Mode != Mode.Alert) { far -= 2.4; v.Mouse = new Cursor(at.X + Math.Cos(a) * far, at.Y + Math.Sin(a) * far); }
                    else v.Mouse = new Cursor(v.Mouse.X + 0.01, v.Mouse.Y);
                    v.Step(1.0 / 60);
                }
                v.Snake.Tongue = 1;
                v.Around(out left, out top, out w, out h, 60);
                double mx = v.Mouse.X, my = v.Mouse.Y;
                double l2 = Math.Min(left, mx - 30), t2 = Math.Min(top, my - 30);
                w = Math.Max(left + w, mx + 40) - l2; h = Math.Max(top + h, my + 40) - t2;
                using (Bitmap one = v.Shot(l2, t2, w, h, 2, 0x8A8678))
                {
                    using (Graphics g = Graphics.FromImage(one)) { Arrow(g, (float)((mx - l2) * 2), (float)((my - t2) * 2), 2); Text(g, v.Snake.Mode.ToString(), 6, 6); }
                    one.Save(Path.Combine(dir, "v2_threat.png"), ImageFormat.Png);
                    Console.WriteLine(Path.Combine(dir, "v2_threat.png"));
                }
            }

            // startled: the mouse comes fast at the middle; every 100 ms for 1.6 s
            v = Out(3, 1, 1707, 1000, 1, 33, 6);
            {
                Point aim = v.Snake.At(v.Snake.Body.Length * 0.35);
                using (Bitmap page = new Bitmap(854 * 4, 500 * 4, PixelFormat.Format32bppArgb))
                using (Graphics g = Graphics.FromImage(page))
                {
                    double dist = 260;
                    for (int n = 0; n < 16; n++)
                    {
                        for (int q = 0; q < 6; q++)
                        {
                            v.Step(1.0 / 60);
                            dist = Math.Max(0, dist - 1100.0 / 60);
                            v.Mouse = new Cursor(aim.X, aim.Y + dist);
                        }
                        using (Bitmap one = v.Shot(0, 0, 1707, 1000, 1, 0x2A2A2D))
                        {
                            using (Graphics og = Graphics.FromImage(one)) Arrow(og, (float)v.Mouse.X, (float)v.Mouse.Y, 2);
                            g.DrawImage(one, (n % 4) * 854, (n / 4) * 500, 854, 500);
                        }
                        g.DrawRectangle(Pens.Gray, (n % 4) * 854, (n / 4) * 500, 854, 500);
                        Text(g, ((n + 1) * 100) + " ms  " + v.Snake.Mode, (n % 4) * 854 + 4, (n / 4) * 500 + 4);
                    }
                    page.Save(Path.Combine(dir, "v2_startle.png"), ImageFormat.Png);
                    Console.WriteLine(Path.Combine(dir, "v2_startle.png"));
                }
            }
            return 8;
        }
    }

    static class ViperCheck
    {
        static string F(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        static double Dist(Point a, Point b) { return Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)); }

        static double Angle(Point a, Point b) { double d = Math.Atan2(a.Ty, a.Tx) - Math.Atan2(b.Ty, b.Tx); return Math.Atan2(Math.Sin(d), Math.Cos(d)); }

        public static int Run(Options o)
        {
            for (int n = 1; n <= 6; n += 5)
            {
                ViperRun a = new ViperRun(n, 1, 1707, 1000, 0, 1);
                Body b = a.Snake.Body;
                double max = 0;
                for (double s = 40; s < b.Length; s += 1) max = Math.Max(max, b.Half(s));
                double head = 0;
                for (double s = 0; s < 26; s += 0.5) head = Math.Max(head, b.Half(s));
                Console.WriteLine("BODY sessions=" + n + " length=" + F(b.Length) + " units = " + F(b.Length / 14) + " widths (of 14), without head and tail "
                    + F((b.Length * 0.82 - 26) / 14) + "  head long/wide=" + F(26 / (2 * head)) + " neck/head=" + F(b.Half(30) / head));
            }

            // shape and speed while creeping
            double swing = 0, swings = 0, net = 0, time = 0, headPath = 0, top = 0, bends = 0, samples = 0, stretch = 0;
            for (int seed = 1; seed <= 4; seed++)
            {
                ViperRun v = new ViperRun(3, 1, 1707, 1000, 0, seed);
                v.Snake.PlaceOut(1100, 500, Math.PI);
                v.Run(8);
                double d0 = v.Snake.D, t0 = v.T;
                Point last = v.Snake.At(0);
                for (int i = 0; i < 1800; i++)
                {
                    v.Step(1.0 / 30);
                    Point h = v.Snake.At(0);
                    double step = Dist(h, last); last = h;
                    headPath += step; top = Math.Max(top, step * 30);
                    if (i % 60 != 0) continue;
                    // heading of the body against the straight line from neck to tail start
                    double L = v.Snake.Body.Length;
                    Point from = v.Snake.At(L * 0.82), to = v.Snake.At(40);
                    double way = Math.Atan2(from.Y - to.Y, from.X - to.X), lo = 0, hi = 0, length = 0;
                    int sign = 0, count = 0;
                    Point q = v.Snake.At(40);
                    for (double s = 46; s < L * 0.82; s += 6)
                    {
                        Point p = v.Snake.At(s);
                        length += Dist(p, q); q = p;
                        double d = Math.Atan2(p.Ty, p.Tx) - way; d = Math.Atan2(Math.Sin(d), Math.Cos(d));
                        lo = Math.Min(lo, d); hi = Math.Max(hi, d);
                        if (Math.Abs(d) > 0.45 && Math.Sign(d) != sign) { sign = Math.Sign(d); count++; }
                    }
                    swing += v.Snake.Swing(); swings++; bends += Math.Max(0, count - 1);
                    stretch += length / ((L * 0.82 - 46) * v.Snake.Z); samples++;
                }
                net += v.Snake.D - d0; time += v.T - t0;
            }
            Console.WriteLine("SHAPE mean swing to each side=" + F(swing / swings * 180 / Math.PI) + " deg  bends between neck and tail=" + F(bends / swings)
                + "  length kept=" + F(100 * stretch / samples) + "%");
            Console.WriteLine("CREEP Medium: along the way " + F(net / time) + " px/s  head (along its curve) " + F(headPath / time) + " px/s  head peak " + F(top) + " px/s");

            // startle: time until the mouse is clear of 70 px, top speed, biggest step of any body point at 60 frames a second
            double worst = 0, peak = 0, big = 0, travel = 0, latest = 0, sharp = 1e9;
            int cases = 0, exits = 0;
            string slow = "";
            for (int c = 0; c < 16; c++)
            {
                ViperRun v = new ViperRun(3, 1, 1707, 1000, 0, 40 + c);
                v.Snake.PlaceOut(1000, 500, c % 2 == 0 ? 0 : Math.PI);
                v.Run(10 + c);
                double at = c % 4 == 0 ? 6 : c % 4 == 1 ? v.Snake.Body.Length * 0.25 : c % 4 == 2 ? v.Snake.Body.Length * 0.5 : v.Snake.Body.Length * 0.85;
                Point aim = v.Snake.At(at);
                double from = c < 8 ? 1 : 380, speed = c < 8 ? 1e9 : c < 12 ? 1100 : 300, angle = c * 1.7, dist = from;
                double since = -1, longest = 0, u = 0, lastUnder = 0, firstUnder = -1;
                Point[] last = new Point[80];
                bool have = false;
                for (int i = 0; i < 240; i++)
                {
                    dist = Math.Max(0, dist - speed / 60);
                    v.Mouse = new Cursor(Math.Max(1, Math.Min(1706, aim.X + dist * Math.Cos(angle))), Math.Max(1, Math.Min(999, aim.Y + dist * Math.Sin(angle))));
                    v.Step(1.0 / 60); u += 1.0 / 60; travel = Math.Max(travel, v.Snake.SpeedNow); if (v.Snake.Mode != Mode.Away) sharp = Math.Min(sharp, v.Snake.SharpestBend());
                    double d = v.Snake.Distance(v.Mouse, v.Snake.D, v.Snake.SleepX, 0);
                    if (d < Cfg.DodgeDist && v.Snake.Mode != Mode.Away) { lastUnder = u; if (firstUnder < 0) firstUnder = u; if (since < 0) since = u; longest = Math.Max(longest, u - since + 1.0 / 60); }
                    else since = -1;
                    for (int j = 0; j < 80; j++)
                    {
                        Point p = v.Snake.At(v.Snake.Body.Length * j / 79);
                        if (have && v.Snake.Mode != Mode.Away && p.X > 0 && p.X < 1707 && p.Y > 0 && p.Y < 1000)
                        {
                            big = Math.Max(big, Dist(p, last[j]));
                            if (j == 0 && u > 0.6) peak = Math.Max(peak, Dist(p, last[j]) * 60);
                        }
                        last[j] = p;
                    }
                    have = v.Snake.Mode != Mode.Away;
                }
                cases++; exits += v.Snake.Exits;
                if (longest > worst) { worst = longest; slow = "case " + c; }
                latest = Math.Max(latest, firstUnder < 0 ? 0 : lastUnder - firstUnder);
            }
            Console.WriteLine("STARTLE " + cases + " cases Medium: longest under 70 px=" + F(worst) + " s (" + slow + ", target 1.2)  top travel speed=" + F(travel) + " px/s  head point peak after the flinch=" + F(peak)
                + " px/s  biggest step of any point=" + F(big) + " px per 1/60 s  left the screen=" + exits);
            Console.WriteLine("        from first under 70 px to last (whole body, tail included)=" + F(latest) + " s  smallest bend radius=" + F(sharp) + " widths");

            // a mouse that lands on it and then stays put: it gets away once and then lies still
            {
                ViperRun v = new ViperRun(3, 1, 1707, 1000, 0, 5);
                v.Snake.PlaceOut(1000, 500, 0);
                v.Run(9);
                Point aim = v.Snake.At(v.Snake.Body.Length / 2);
                v.Mouse = new Cursor(aim.X, aim.Y);
                v.Run(6);
                int before = v.Snake.Startles, drawn = 0, alerts = 0;
                Mode last = v.Snake.Mode;
                for (int i = 0; i < 90; i++)
                {
                    v.Step(1.0 / 15);
                    if (v.Snake.Dirty) drawn++;
                    v.Snake.Drawn();
                    if (v.Snake.Mode != last) { alerts++; last = v.Snake.Mode; }
                }
                Console.WriteLine("RESTING mouse, seconds 6..12: mode=" + v.Snake.Mode + " mode changes=" + alerts + " new startles=" + (v.Snake.Startles - before) + " steps that needed drawing=" + drawn + " of 90");
            }

            // tags: five minutes of roaming with a session working, a mouse passing now and then
            {
                ViperRun v = new ViperRun(6, 1, 1707, 1000, 0, 17);
                v.Snake.RestsAllowed = true;
                v.Snake.PlaceOut(1000, 500, 0);
                Random r = new Random(3);
                double fromX = 0, fromY = 0, toX = 0, toY = 0, began = -100;
                int frames = 0, onBody = 0, onEach = 0, shown = 0, all5 = 0, names = 0, clear = 0;
                double sharpest = 1e9;
                for (int i = 0; i < 9000; i++)
                {
                    double t = i / 30.0;
                    if (i % 1200 == 600) { began = t; fromX = r.Next(1707); fromY = r.Next(1000); Point p = v.Snake.At(r.Next(600)); toX = p.X; toY = p.Y; }
                    double q = (t - began) / 2.0;
                    v.Mouse = q >= 0 && q <= 2 ? new Cursor(fromX + (toX - fromX) * q, fromY + (toY - fromY) * q) : new Cursor();
                    v.Step(1.0 / 30);
                    if (v.Snake.Mode == Mode.Away) continue;
                    frames++;
                    sharpest = Math.Min(sharpest, v.Snake.SharpestBend());
                    Snake sn = v.Snake;
                    foreach (Span sp in sn.Body.Spans)
                    {
                        double min = 1, sum = 0;
                        int count = 0;
                        for (double s = sp.S0; s <= sp.S1; s += 2, count++) { double tx = sn.At(s).Tx; min = Math.Min(min, Math.Abs(tx)); sum += tx; }
                        names++; if (Renderer.NameShows(sn, min, sum / count) > 0.5) clear++;
                    }
                    for (int a = 0; a < sn.TagList.Count; a++)
                    {
                        Tag tag = sn.TagList[a];
                        all5++;
                        if (tag.A * sn.TagAlpha <= 0.02) continue;
                        shown++;
                        if (sn.OnBody(tag.X, tag.Y, tag.W, 0)) onBody++;
                        for (int b = 0; b < a; b++)
                        {
                            Tag other = sn.TagList[b];
                            if (other.A * sn.TagAlpha > 0.02 && Math.Abs(tag.X - other.X) < (tag.W + other.W) / 2 && Math.Abs(tag.Y - other.Y) < Cfg.TagHeight) onEach++;
                        }
                    }
                }
                if (Cfg.NaturalNamesOnBody)
                    Console.WriteLine("NAMES on the body, 5 min, 6 sessions, " + frames + " frames: readable " + F(100.0 * clear / names)
                        + "% of the time  tags beside it=" + all5 + "  smallest bend radius in the roam=" + F(sharpest) + " widths");
                else Console.WriteLine("TAGS 5 min, 6 sessions, " + frames + " frames: tag over body=" + onBody + "  tag over tag=" + onEach + "  tags shown "
                    + F(100.0 * shown / all5) + "% of the time  smallest bend radius in the roam=" + F(sharpest) + " widths");
            }

            // ten minutes with a session working: share of the time it moves, and how often it coils
            double moved = 0, all = 0, coiled = 0;
            for (int seed = 1; seed <= 3; seed++)
            {
                ViperRun v = new ViperRun(3, 1, 1707, 1000, 0, seed * 7);
                v.Snake.RestsAllowed = true;
                v.Snake.PlaceOut(1000, 500, 0);
                for (int i = 0; i < 9000; i++)
                {
                    v.Step(1.0 / 15);
                    all++;
                    if (v.Snake.Mode == Mode.Roam) moved++;
                    if (v.Snake.CoilAmount >= 1) coiled++;
                }
            }
            Console.WriteLine("REST 3 x 10 min working: moving " + F(100 * moved / all) + "% of the time, lying fully coiled " + F(100 * coiled / all) + "%");
            return 0;
        }
    }
}
