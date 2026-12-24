// Bends the straight skin along the body: a textured strip from tail to head, so the head passes over the body.
// Writes premultiplied BGRA into a buffer the caller owns. Nothing is allocated per frame.
using System;

namespace SnakeHud
{
    unsafe partial class Renderer
    {
        const double Ds = 2.0;                 // px of body per strip segment
        struct V { public double X, Y, U, W; }

        uint* buf; int width, height, stride;
        double originY;
        int tw, th;
        Point[] pts = new Point[512];
        double[] vis = new double[16]; int[] dirs = new int[16];

        readonly double[] u = new double[9];
        readonly double[] v = { 0, 0.35, 0, 0, -1.0, -2.3, 0, 1.0, 2.3 };

        // originX, originTop = logical position of the buffer's top-left corner; k = buffer px per logical px
        byte* gapMask; int gapOpen, gapSide;

        public void Draw(uint* buffer, int rowPixels, int w, int h, Snake snake, Skin skin, double originX, double k, double originTop = 0)
        {
            originY = originTop;
            buf = buffer; stride = rowPixels; width = w; height = h;
            Body body = snake.Body;
            double sLo = -Cfg.SkinEnd, sHi = body.Length + Cfg.SkinEnd;
            if (snake.Asleep) sHi = Math.Min(sHi, Cfg.SleepSnoutY + 14);
            int n = (int)Math.Ceiling((sHi - sLo) / Ds) + 1;
            if (pts.Length < n) pts = new Point[n + 64];
            for (int i = 0; i < n; i++) pts[i] = snake.At(Math.Min(sHi, sLo + i * Ds));

            // names: how level each band is, and which way it reads
            int bands = skin.Painted ? body.Spans.Count : 0;
            bool natural = snake.Out && body.Kind.Natural;
            if (vis.Length < bands) { vis = new double[bands]; dirs = new int[bands]; }
            for (int b = 0; b < bands; b++)
            {
                Span span = body.Spans[b];
                double min = 1, sum = 0;
                int count = 0;
                for (double s = span.S0; s <= span.S1; s += Ds, count++)
                {
                    double tx = pts[Math.Max(0, Math.Min(n - 1, (int)((s - sLo) / Ds)))].Tx;
                    min = Math.Min(min, Math.Abs(tx));
                    sum += tx;
                }
                vis[b] = NameShows(snake, min, sum / count);
                dirs[b] = sum >= 0 ? Skin.Left : Skin.Right;
            }

            if (snake.Tongue > 0.02 && !snake.Asleep) Tongue(snake, originX, k);

            tw = skin.W; th = skin.H;
            fixed (byte* gapBytes = skin.Gaps)
            fixed (uint* left = skin.Ver[Skin.Left], right = skin.Ver[Skin.Right], plain = skin.Ver[Skin.Plain])
            {
                V prevA = new V(), prevB = new V();
                int prevDir = Skin.Plain;
                for (int i = n - 1; i >= 0; i--)
                {
                    double s = Math.Min(sHi, sLo + i * Ds);
                    int dir = Skin.Left; double v = -1;
                    if (i < n - 1)
                    {
                        double sm = s + Ds / 2;
                        for (int j = 0; j < bands; j++)
                            if (sm >= body.Spans[j].S0 && sm < body.Spans[j].S1) { v = vis[j]; dir = dirs[j]; break; }
                        if (natural)
                        {
                            double level = (pts[i].Tx + pts[i + 1].Tx) / 2, turned = Body.Smooth(Math.Abs(level), 0.45, 0.8) * (level >= 0 ? 1 : -1);
                            for (int j = 0; j < bands; j++)
                            {
                                Span span = body.Spans[j];
                                double w1 = Math.Min(Body.Smooth(sm, span.S0 - Cfg.NameBlendOut, span.S0 + Cfg.NameBlendIn), Body.Smooth(sm, span.S1 + Cfg.NameBlendOut, span.S1 - Cfg.NameBlendIn));
                                if (w1 > 0) turned = turned * (1 - w1) + (dirs[j] == Skin.Left ? vis[j] : -vis[j]) * w1;
                            }
                            v = Math.Abs(turned);
                            dir = turned >= 0 ? Skin.Left : Skin.Right;
                        }
                        else if (v < 0)
                        {
                            double tx = (pts[i].Tx + pts[i + 1].Tx) / 2;
                            v = Body.Smooth(Math.Abs(tx), 0.45, 0.8);
                            dir = tx >= 0 ? Skin.Left : Skin.Right;
                        }
                    }
                    else { v = 1; dir = pts[i].Tx >= 0 ? Skin.Left : Skin.Right; }
                    int t = (int)(v * 256 + 0.5);

                    // how far across the skin of this piece anything is painted
                    int col = Math.Max(0, Math.Min(skin.W - 1, (int)((s - sLo) * skin.R)));
                    int only = t >= 255 ? dir : t <= 1 ? Skin.Plain : -1;
                    double from = skin.From[only < 0 ? Skin.Plain : only][col], to = skin.To[only < 0 ? Skin.Plain : only][col];
                    if (only < 0) { from = Math.Min(from, skin.From[dir][col]); to = Math.Max(to, skin.To[dir][col]); }
                    if (prevDir != dir) { from = Math.Min(from, skin.From[prevDir][col]); to = Math.Max(to, skin.To[prevDir][col]); }
                    prevDir = only < 0 ? dir : only;

                    V a, b;
                    Section(snake, i, n, s, originX, k, skin.R, sLo, from, to, out a, out b);
                    gapMask = null;
                    if (gapBytes != null && i > 0 && i < n - 1) OpenGaps(i, gapBytes);
                    if (i < n - 1) Quad(prevA, prevB, a, b, plain, dir == Skin.Left ? left : right, t);
                    prevA = a; prevB = b;
                }
            }
            if (!snake.Out) SoftenBottom((int)Math.Round(3 * k));
            else if (body.Kind.Natural) Tags(snake, originX, k);
        }

        // How clearly a name is shown, 0..1. Names fade where the body is steep; a natural snake is steep most of the time,
        // so there a name follows the curve and only fades while its part stands upright and the name turns round.
        public static double NameShows(Snake snake, double min, double mean)
        {
            return snake.Out && snake.Body.Kind.Natural ? Body.Smooth(Math.Abs(mean), Cfg.NameFlipFrom, Cfg.NameFlipTo) : Body.Smooth(min, 0.45, 0.8);
        }

        // how far the scales are pulled apart on the outside of the bend at piece i
        void OpenGaps(int i, byte* mask)
        {
            double cross = pts[i - 1].Tx * pts[i + 1].Ty - pts[i - 1].Ty * pts[i + 1].Tx;
            double turn = Math.Asin(Math.Max(-1, Math.Min(1, Math.Abs(cross))));
            if (turn < 1e-3) return;
            double radius = 2 * Ds / turn;                          // in body units
            double tight = Body.Smooth(radius, Cfg.GapsFrom, Cfg.GapsFull);
            if (tight <= 0) return;
            gapMask = mask; gapOpen = (int)(256 * tight); gapSide = cross > 0 ? -1 : 1;
        }

        // the window ends at 32 px: fade the shadow out there instead of cutting it with a hard edge (body pixels stay)
        void SoftenBottom(int rows)
        {
            for (int y = Math.Max(0, height - rows); y < height; y++)
            {
                uint f = (uint)(256 * (height - y - 0.5) / rows);
                uint* row = buf + y * stride;
                for (int x = 0; x < width; x++)
                {
                    uint p = row[x];
                    if (p != 0 && (p & 0x00FCFCFC) == 0) row[x] = (((p >> 24) * f) >> 8 << 24) | (p & 0x00FFFFFF);
                }
            }
        }

        // the two ends of one cross-section, in buffer px with their texture coordinates
        void Section(Snake snake, int i, int n, double s, double originX, double k, double r, double sLo, double from, double to, out V a, out V b)
        {
            Point p = pts[i];
            double nx = -p.Ty, ny = p.Tx;
            double grow = 1, rise = 0;
            if (snake.Lift > 0)
            {
                grow = 1 + snake.Lift * Cfg.LiftGrow * Body.Smooth(s, 34, 14);
                rise = snake.Lift * Cfg.LiftRise * Body.Smooth(s, 40, 12);
            }
            double py = p.Y - rise;
            double thick = snake.Body.Half(Math.Max(0, Math.Min(snake.Body.Length, s)));
            if (s > Cfg.NeckEnd && thick > Cfg.BodyHalf && !(snake.Out && snake.Body.Kind.Natural))          // a fat band would be a blob in the U-turn
                grow *= (Cfg.BodyHalf + (thick - Cfg.BodyHalf) * Body.Smooth(Math.Abs(p.Tx), 0.45, 0.8)) / thick;
            double z = snake.Z;
            double vm = Math.Max(-Cfg.SkinHalf, from), vp = Math.Min(Cfg.SkinHalf, to), gm = grow, gp = grow;

            // on the inner side of a bend do not reach past the centre of the curve
            int i0 = Math.Max(0, i - 1), i1 = Math.Min(n - 1, i + 1);
            double dx = pts[i1].Tx - pts[i0].Tx, dy = pts[i1].Ty - pts[i0].Ty;
            double turn = Math.Sqrt(dx * dx + dy * dy);
            if (turn > 0.01)
            {
                double radius = Math.Max(0.6, (i1 - i0) * Ds / turn);        // in body units: the path radius is this times z
                if (dx * nx + dy * ny > 0) vp = Math.Min(vp, radius); else vm = Math.Max(vm, -radius);
            }

            // stay inside the 32 px window: a fat band is squashed, not cut off
            double half = snake.Body.Half(Math.Max(0, Math.Min(snake.Body.Length, s)));
            if (!snake.Out && !snake.Asleep && half > 0 && Math.Abs(ny) > 0.05)
                for (int side = -1; side <= 1; side += 2)
                {
                    double edge = py + side * half * grow * ny;
                    double limit = edge > Cfg.Height - 0.3 ? Cfg.Height - 0.3 : edge < 0.3 ? 0.3 : double.NaN;
                    if (!double.IsNaN(limit))
                    {
                        double g = Math.Max(0.3, (limit - py) / (side * half * ny));
                        if (side < 0) gm = g; else gp = g;
                    }
                }

            double u = (s - sLo) * r - 0.5;
            a.X = (p.X + vm * gm * z * nx - originX) * k;
            a.Y = (py + vm * gm * z * ny - snake.Hidden - originY) * k;
            a.U = u; a.W = (vm + Cfg.SkinHalf) * r - 0.5;
            b.X = (p.X + vp * gp * z * nx - originX) * k;
            b.Y = (py + vp * gp * z * ny - snake.Hidden - originY) * k;
            b.U = u; b.W = (vp + Cfg.SkinHalf) * r - 0.5;
        }

        void Quad(V a0, V b0, V a1, V b1, uint* plain, uint* named, int t)
        {
            uint* one = plain, two = named;
            if (t >= 255) { one = named; two = null; }
            else if (t <= 1) two = null;
            Triangle(a0, b0, a1, one, two, t);
            Triangle(b0, b1, a1, one, two, t);
        }

        // edge functions in 1/256 px with the top-left rule, so neighbouring triangles never paint a pixel twice
        void Triangle(V a, V b, V c, uint* one, uint* two, int t)
        {
            long ax = (long)Math.Round(a.X * 256), ay = (long)Math.Round(a.Y * 256);
            long bx = (long)Math.Round(b.X * 256), by = (long)Math.Round(b.Y * 256);
            long cx = (long)Math.Round(c.X * 256), cy = (long)Math.Round(c.Y * 256);
            long area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
            if (area == 0) return;
            if (area < 0)
            {
                long tx = bx; bx = cx; cx = tx; long ty = by; by = cy; cy = ty;
                V tv = b; b = c; c = tv;
                area = -area;
            }
            int x0 = (int)Math.Max(0, Math.Min(ax, Math.Min(bx, cx)) >> 8);
            int x1 = (int)Math.Min(width - 1, Math.Max(ax, Math.Max(bx, cx)) >> 8);
            int y0 = (int)Math.Max(0, Math.Min(ay, Math.Min(by, cy)) >> 8);
            int y1 = (int)Math.Min(height - 1, Math.Max(ay, Math.Max(by, cy)) >> 8);
            if (x0 > x1 || y0 > y1) return;

            long px = x0 * 256L + 128, py = y0 * 256L + 128;
            long e0 = (cx - bx) * (py - by) - (cy - by) * (px - bx);   // opposite a
            long e1 = (ax - cx) * (py - cy) - (ay - cy) * (px - cx);   // opposite b
            long e2 = (bx - ax) * (py - ay) - (by - ay) * (px - ax);   // opposite c
            long min0 = TopLeft(cx - bx, cy - by) ? 0 : 1, min1 = TopLeft(ax - cx, ay - cy) ? 0 : 1, min2 = TopLeft(bx - ax, by - ay) ? 0 : 1;
            long dx0 = -(cy - by) * 256, dx1 = -(ay - cy) * 256, dx2 = -(by - ay) * 256;
            long dy0 = (cx - bx) * 256, dy1 = (ax - cx) * 256, dy2 = (bx - ax) * 256;
            double inv = 1.0 / area;
            double u0 = (e0 * a.U + e1 * b.U + e2 * c.U) * inv, v0 = (e0 * a.W + e1 * b.W + e2 * c.W) * inv;
            double uy = (dy0 * a.U + dy1 * b.U + dy2 * c.U) * inv, vy = (dy0 * a.W + dy1 * b.W + dy2 * c.W) * inv;
            int ux = (int)((dx0 * a.U + dx1 * b.U + dx2 * c.U) * inv * 65536), vx = (int)((dx0 * a.W + dx1 * b.W + dx2 * c.W) * inv * 65536);
            int maxU = (int)((tw - 1.001) * 65536), maxV = (int)((th - 1.001) * 65536);

            for (int y = y0; y <= y1; y++)
            {
                long w0 = e0, w1 = e1, w2 = e2;
                uint* row = buf + y * stride;
                int x = x0;
                while (x <= x1 && (w0 < min0 || w1 < min1 || w2 < min2)) { w0 += dx0; w1 += dx1; w2 += dx2; x++; }
                if (x <= x1)
                {
                    int skip = x - x0;
                    int uf = (int)((u0 + (y - y0) * uy) * 65536) + skip * ux, vf = (int)((v0 + (y - y0) * vy) * 65536) + skip * vx;
                    for (; x <= x1 && w0 >= min0 && w1 >= min1 && w2 >= min2; x++, w0 += dx0, w1 += dx1, w2 += dx2, uf += ux, vf += vx)
                    {
                        int cu = uf < 0 ? 0 : uf > maxU ? maxU : uf, cv = vf < 0 ? 0 : vf > maxV ? maxV : vf;
                        int at = (cv >> 16) * tw + (cu >> 16);
                        uint fu = (uint)(cu >> 8) & 255, fv = (uint)(cv >> 8) & 255;
                        uint p = one[at], q = one[at + 1], m = one[at + tw], o = one[at + tw + 1], src = 0;
                        if ((p | q | m | o) != 0) src = Lerp(Lerp(p, q, fu), Lerp(m, o, fu), fv);
                        if (two != null)
                        {
                            uint other = Lerp(Lerp(two[at], two[at + 1], fu), Lerp(two[at + tw], two[at + tw + 1], fu), fv);
                            src = Lerp(src, other, (uint)t);
                        }
                        if (gapMask != null && ((cv >> 16) > th / 2) == (gapSide > 0))
                        {
                            uint keep = 256 - (uint)((gapMask[at] * gapOpen) >> 10);
                            src = (src & 0xFF000000) | ((((src & 0x00FF00FF) * keep) >> 8) & 0x00FF00FF) | ((((src & 0x0000FF00) * keep) >> 8) & 0x0000FF00);
                        }
                        if (src >= 0x01000000) Over(row + x, src);
                    }
                }
                e0 += dy0; e1 += dy1; e2 += dy2;
            }
        }

        static bool TopLeft(long dx, long dy) { return dy < 0 || (dy == 0 && dx > 0); }

        static uint Lerp(uint a, uint b, uint t)
        {
            uint s = 256 - t;
            uint rb = (((a & 0x00FF00FF) * s + (b & 0x00FF00FF) * t) >> 8) & 0x00FF00FF;
            uint ag = (((a >> 8) & 0x00FF00FF) * s + ((b >> 8) & 0x00FF00FF) * t) & 0xFF00FF00;
            return rb | ag;
        }

        static void Over(uint* dst, uint src)
        {
            uint sa = src >> 24;
            if (sa >= 254) { *dst = src; return; }
            uint d = *dst, keep = 256 - (sa + (sa >> 7));
            uint rb = (((d & 0x00FF00FF) * keep) >> 8) & 0x00FF00FF;
            uint ag = (((d >> 8) & 0x00FF00FF) * keep) & 0xFF00FF00;
            *dst = src + (rb | ag);
        }

        // forked tongue, drawn first so the head lies on top of its root
        void Tongue(Snake snake, double originX, double k)
        {
            Point snout = snake.At(0);
            bool natural = snake.Body.Kind.Natural;
            int colour = natural ? Cfg.NaturalTongue : Cfg.Tongue;
            double fx = -snout.Tx, fy = -snout.Ty, z = snake.Z, len = (natural ? Cfg.NaturalTongueLen : Cfg.TongueLen) * snake.Tongue * z;
            double lift = snake.Hidden + snake.Lift * Cfg.LiftRise + originY;
            u[0] = -1; u[1] = len * 0.35; u[2] = len * 0.66;
            for (int i = 3; i < 9; i += 3) { u[i] = len * 0.64; u[i + 1] = len * 0.84; u[i + 2] = len; }
            for (int i = 0; i < 8; i++)
            {
                if (i == 2 || i == 5) continue;
                Line(Tx(snout.X + fx * u[i] - fy * v[i] * z, originX, k), (snout.Y + fy * u[i] + fx * v[i] * z - lift) * k,
                     Tx(snout.X + fx * u[i + 1] - fy * v[i + 1] * z, originX, k), (snout.Y + fy * u[i + 1] + fx * v[i + 1] * z - lift) * k,
                     (i < 2 ? 0.95 : 0.62) * k * z, colour);
            }
        }

        static double Tx(double x, double originX, double k) { return (x - originX) * k; }

        void Line(double ax, double ay, double bx, double by, double w, int colour)
        {
            int x0 = (int)Math.Max(0, Math.Min(ax, bx) - w), x1 = (int)Math.Min(width - 1, Math.Max(ax, bx) + w);
            int y0 = (int)Math.Max(0, Math.Min(ay, by) - w), y1 = (int)Math.Min(height - 1, Math.Max(ay, by) + w);
            double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy + 1e-9;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    double px = x + 0.5 - ax, py = y + 0.5 - ay;
                    double t = Math.Max(0, Math.Min(1, (px * dx + py * dy) / len2));
                    double ex = px - dx * t, ey = py - dy * t;
                    double c = w / 2 - Math.Sqrt(ex * ex + ey * ey) + 0.5;
                    if (c <= 0) continue;
                    if (c > 1) c = 1;
                    uint a = (uint)(c * 255);
                    uint red = (uint)(((colour >> 16) & 255) * c), green = (uint)(((colour >> 8) & 255) * c), blue = (uint)((colour & 255) * c);
                    Over(buf + y * stride + x, (a << 24) | (red << 16) | (green << 8) | blue);
                }
        }
    }
}
