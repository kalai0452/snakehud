// Bakes the straight skin once (port of ref/snake.py bake + the light and head of draw):
// three versions - heading left, heading right (names turned, light from the other side), plain (no names, for bends).
// Pixels are premultiplied BGRA with the soft edge and the shadow already in them.
using System;
using System.Collections.Generic;

namespace SnakeHud
{
    partial class Skin
    {
        public const int Left = 0, Right = 1, Plain = 2;
        public readonly Body Body;
        public readonly SnakeKind Kind;
        public readonly double R;              // texels per logical px
        public readonly int W, H;              // W along the body, H across it
        public readonly uint[][] Ver = new uint[3][];
        // per version and column: how far across the body anything is painted, so the renderer skips the empty rest
        public readonly float[][] From = new float[3][], To = new float[3][];
        const int Reach = 8;                  // columns looked at on each side (more than one strip segment)

        static readonly double[] Light = Unit(-0.28, -0.58, 0.76);
        static readonly double[] Half = Unit(-0.28, -0.58, 0.76 + 1.0 * Math.Sqrt(0.28 * 0.28 + 0.58 * 0.58 + 0.76 * 0.76));

        static double[] Unit(double x, double y, double z)
        {
            double n = Math.Sqrt(x * x + y * y + z * z);
            return new double[] { x / n, y / n, z / n };
        }

        static double Clamp01(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
        static double Ch(int rgb, int shift) { return ((rgb >> shift) & 255) / 255.0; }

        int ColourOf(Paint p)
        {
            if (Kind.OneColour && (p == Paint.Done || p == Paint.Anti || p == Paint.Failed)) return Kind.Working;
            switch (p)
            {
                case Paint.Head: return Kind.Head;
                case Paint.Cap: return Kind.Cap;
                case Paint.Black: return Kind.RingDark;
                case Paint.Cream: return Kind.RingLight;
                case Paint.Working: return Kind.Working;
                case Paint.Needs: return Cfg.Needs;
                case Paint.Done: return Cfg.Done;
                case Paint.Anti: return Kind.Anti;
                default: return Cfg.Failed;
            }
        }

        int InkOf(State s)
        {
            if (Kind.OneColour && s != State.Needs) return Kind.Ink;           // the words and marks still tell the state
            switch (s)
            {
                case State.Working: return Kind.Ink;
                case State.Needs: return Cfg.NeedsInk;
                case State.Done: return Cfg.DoneInk;
                case State.Anti: return Kind.AntiInk;
                case State.More: return Cfg.Cream;
                default: return Cfg.FailedInk;
            }
        }

        class Label { public int I0, Width; public float[] Text, Halo; public int Ink; public bool Dark; }

        public readonly bool Painted;          // names and state colours on the body (on a natural snake out roaming only with Cfg.NaturalNamesOnBody)

        public Skin(Body body, TextPainter text, double r, bool eyesOpen, bool painted = true)
        {
            Painted = painted || !body.Kind.Natural;
            Body = body; R = r; Kind = body.Kind;
            double sMin = -Cfg.SkinEnd;
            W = (int)Math.Ceiling((body.Length + 2 * Cfg.SkinEnd) * r);
            H = (int)Math.Round(2 * Cfg.SkinHalf * r);
            int n = W * H;
            float[] cr = new float[n], cg = new float[n], cb = new float[n], rel = new float[n], gloss = new float[n], cover = new float[n], across = new float[n];

            if (Kind.Natural) NaturalScales(cr, cg, cb, rel, gloss, cover, across);
            else Scales(cr, cg, cb, rel, gloss, cover, across);

            List<Label> labels = new List<Label>();
            foreach (Span b in body.Spans)
            {
                if (!Painted) break;
                Label l = new Label();
                l.I0 = (int)Math.Round((b.S0 - sMin) * r);
                l.Width = Math.Max(1, (int)((b.S1 - b.S0) * r));
                l.Ink = InkOf(b.Band.State);
                l.Dark = b.Band.State == State.Needs || (b.Band.State == State.Working && Kind.DarkInk);
                // where the body is too thin for the letters, the name is drawn smaller instead of being cut off
                double thin = 1e9;
                for (double s = (b.S0 + b.S1 - b.TextWidth) / 2; s <= (b.S0 + b.S1 + b.TextWidth) / 2; s += 1) thin = Math.Min(thin, body.Half(s));
                double fit = r * Math.Min(1, Cfg.NameFill * 2 * thin / (Cfg.CapHeight * text.Em)), q = fit * text.Size;
                double x0 = (l.Width - b.TextWidth * fit) / 2, mid = H / 2.0 + 0.35 * r;
                float[] m;
                if (b.Band.State == State.Done)
                {
                    m = text.Mask(b.Band.Name, fit, l.Width, H, x0 + Cfg.TickWidth * q, mid);
                    Stroke(m, l.Width, H, x0 + 0.2 * q, H / 2.0 + 0.3 * q, x0 + 2.4 * q, H / 2.0 + 2.6 * q, 1.5 * q);
                    Stroke(m, l.Width, H, x0 + 2.4 * q, H / 2.0 + 2.6 * q, x0 + 6.4 * q, H / 2.0 - 2.6 * q, 1.5 * q);
                }
                else m = text.Mask(b.Band.Name, fit, l.Width, H, x0, mid);
                l.Text = m;
                l.Halo = Blur(m, l.Width, H, 0.75 * r);
                for (int i = 0; i < l.Halo.Length; i++) l.Halo[i] = (float)Clamp01(l.Halo[i] * 1.7);
                labels.Add(l);
            }

            float[] shadow = Blur(cover, W, H, Cfg.ShadowSigma * r);
            for (int v = 0; v < 3; v++)
            {
                Ver[v] = Shade(v, eyesOpen, cr, cg, cb, rel, gloss, cover, across, shadow, labels);
                Measure(v);
            }
        }

        static double Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0;
            }
        }

        // smooth random field, 0..1
        static double Noise(double x, double y)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            double fx = x - i, fy = y - j;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            double a = Hash(i, j) + (Hash(i + 1, j) - Hash(i, j)) * fx, b = Hash(i, j + 1) + (Hash(i + 1, j + 1) - Hash(i, j + 1)) * fx;
            return a + (b - a) * fy;
        }

        static void Blend(int rgb, double t, ref double r, ref double g, ref double b) { Mix(rgb, Clamp01(t), ref r, ref g, ref b); }

        // the colour of the body at distance S, "u" across it (-1..1), with the snake's own pattern
        void Colour(double S, double u, double edge, double add, ref double r, ref double g, ref double b)
        {
            Seg hit = new Seg(0, 0, Paint.Black);
            double side = u * u;
            foreach (Seg seg in Body.Segs)
            {
                // on ringed snakes the light rings widen towards the belly
                double wide = Kind.Pattern == Pattern.Viper ? 0 : seg.Paint == Paint.Cream ? 1.5 * side : seg.Paint == Paint.Black ? -1.0 * side : 0;
                if (S >= seg.From - wide && S < seg.To + wide) hit = seg;
            }
            int rgb = ColourOf(hit.Paint);
            double cr = Ch(rgb, 16), cg = Ch(rgb, 8), cb = Ch(rgb, 0), au = Math.Abs(u);
            if (hit.Paint == Paint.Working)
                switch (Kind.Pattern)
                {
                    case Pattern.Blotches:
                        double n = Noise(S / 11.0, u * 2.1 + 7);
                        Blend(Kind.RingDark, 0.75 * (1 - Math.Abs(n - 0.54) / 0.07), ref cr, ref cg, ref cb);
                        Blend(Kind.Accent, (n - 0.57) / 0.07, ref cr, ref cg, ref cb);
                        break;
                    case Pattern.Sheen:
                        Blend(Kind.Accent, 0.5 + 0.5 * Math.Sin(S * 0.085 + u * 2.0), ref cr, ref cg, ref cb);
                        break;
                    case Pattern.Saddles:
                        Blend(Kind.Accent, 0.85 * (Noise(S / 9.0, u * 1.6 + 3) - 0.55) / 0.12, ref cr, ref cg, ref cb);
                        break;
                    case Pattern.Edges:
                        Blend(Kind.Accent, (edge - 0.70) / 0.2, ref cr, ref cg, ref cb);
                        break;
                    case Pattern.Viper:
                        Blend(Kind.RingLight, 0.55 * (1 - au / 0.55), ref cr, ref cg, ref cb);          // deeper along the back
                        Blend(Kind.Accent, (au - 0.64) / 0.16, ref cr, ref cg, ref cb);                 // icy low on the sides
                        Blend(0xF2FBFD, 1.4 - Math.Abs(au - 0.66) / 0.05, ref cr, ref cg, ref cb);      // the thin whitish line
                        break;
                }
            if (Kind.Pattern == Pattern.Viper) Blend(0x7E3A28, (S - (Body.Length - 46)) / 16, ref cr, ref cg, ref cb);      // tail tip
            r += cr * add; g += cg * add; b += cb * add;
        }

        // Overlapping scales in rows that follow the body: small on the back and towards neck and tail, larger on the
        // flanks. Each has its own shade, a light free edge, and throws a shadow on the one it lies over.
        void Scales(float[] cr, float[] cg, float[] cb, float[] rel, float[] gloss, float[] cover, float[] across)
        {
            double r = R, sMin = -Cfg.SkinEnd, run = 0;
            const double Rx = 0.78, Rq = 0.62;
            for (int i = 0; i < W; i++)
            {
                double S = sMin + (i + 0.5) / r;
                double hw = Body.Half(Math.Max(0, Math.Min(Body.Length, S)));
                double endCover = Clamp01(S * r + 0.5) * Clamp01((Body.Length - S) * r + 0.5);
                double head = SnakeHud.Body.Smooth(S, 24, 16);
                bool small = Kind.Slit && S < 21;                                     // many little head scales
                double len = small ? 2.2 : Kind.ScaleLen * Math.Max(0.5, Math.Min(1.1, hw / 7.0));
                double rows = small ? 6.0 : 3.6;
                run += 1 / (len * r);
                double x = run;
                for (int j = 0; j < H; j++)
                {
                    int at = j * W + i;
                    double V = (j + 0.5) / r - Cfg.SkinHalf;
                    cover[at] = (float)(Clamp01((hw - Math.Abs(V)) * r + 0.5) * endCover);
                    double nv = Math.Max(-1, Math.Min(1, V / Math.Max(hw, 0.01)));
                    across[at] = (float)nv;
                    if (Math.Abs(V) > hw + 1) continue;

                    double u = Math.Asin(nv) / (Math.PI / 2), q = rows * (u - 0.17 * u * u * u);

                    // the scale on top here is the covering one nearest the head
                    double cx = 1e9, cq = 0, under = 9;
                    int ci = 0, cj = 0;
                    double bestD = 1e9, bx = 0, bq = 0; int bi = 0, bj = 0;
                    for (int row = (int)Math.Floor(q - Rq); row <= (int)Math.Floor(q + Rq) + 1; row++)
                    {
                        double off = (row & 1) * 0.5;
                        for (int k = (int)Math.Floor(x - off) - 1; k <= (int)Math.Floor(x - off) + 1; k++)
                        {
                            double px = k + off + 0.5, dx = (x - px) / Rx, dq = (q - row) / Rq, d2 = dx * dx + dq * dq;
                            if (d2 < bestD) { bestD = d2; bx = px; bq = row; bi = k; bj = row; }
                            if (d2 <= 1 && px < cx) { cx = px; cq = row; ci = k; cj = row; }
                        }
                    }
                    if (cx > 1e8) { cx = bx; cq = bq; ci = bi; cj = bj; }
                    for (int row = (int)cq - 1; row <= (int)cq + 1; row++)           // what lies over its leading end
                    {
                        double off = (row & 1) * 0.5, px = Math.Floor(cx - off - 0.5) + off;
                        if (px >= cx - 0.01) continue;
                        double dx = (x - px - 0.0) / Rx, dq = (q - row) / Rq, d = Math.Sqrt(dx * dx + dq * dq);
                        if (d < under) under = d;
                    }
                    double lx = (x - cx) / Rx, ly = (q - cq) / Rq, rim = Math.Sqrt(lx * lx + ly * ly);
                    double rnd = Hash(ci, cj + (small ? 900 : 0)), rnd2 = Hash(cj, ci + 77);

                    // a whole scale has one colour; bands run into each other over a few scales, unevenly
                    double centre = S - lx * Rx * len, jitter = S < 30 ? 0.6 : 1.7;
                    double sp = S < 24 ? S : centre + (rnd2 - 0.5) * jitter * 2;
                    double red = 0, green = 0, blue = 0;
                    if (S < 30) Colour(sp, u, rim, 1, ref red, ref green, ref blue);
                    else
                    {
                        Colour(sp - 1.0, u, rim, 0.22, ref red, ref green, ref blue);
                        Colour(sp, u, rim, 0.56, ref red, ref green, ref blue);
                        Colour(sp + 1.0, u, rim, 0.22, ref red, ref green, ref blue);
                    }
                    double snout = SnakeHud.Body.Smooth(S, 7.5, 1.0) * 0.55;
                    Blend(Kind.Snout, snout, ref red, ref green, ref blue);
                    cr[at] = (float)red; cg[at] = (float)green; cb[at] = (float)blue;

                    double relief = 0.99 + 0.15 * (rnd - 0.5) - 0.07 * lx                       // own shade, tilted
                        + 0.17 * SnakeHud.Body.Smooth(rim, 0.55, 0.95) * Clamp01(lx + 0.45)     // light free edge
                        - 0.30 * SnakeHud.Body.Smooth(under, 1.45, 0.95);                       // shadow of the one above
                    if (Kind.Keel > 0 && !small && Math.Abs(lx) < 0.85)
                    {
                        double ridge = Math.Exp(-(ly * ly) / 0.03), foot = Math.Exp(-Math.Pow((Math.Abs(ly) - 0.36) / 0.16, 2));
                        relief += Kind.Keel * (0.40 * ridge - 0.17 * foot);
                    }
                    double shields = Kind.Slit ? 0 : head;                                      // smooth head shields instead
                    relief = relief * (1 - shields) + shields;
                    for (int line = 0; line < 3 && shields > 0; line++)
                    {
                        double d;
                        if (line == 0) d = Math.Abs(V) / 0.32 + (Math.Abs(S - 12.5) > 3.6 ? 9 : 0);
                        else if (line == 1) d = Math.Abs(S - 9.2 - 0.10 * V * V) / 0.32 + (Math.Abs(V) > 3.4 ? 9 : 0);
                        else d = Math.Abs(S - 5.2 + 0.16 * V * V) / 0.3 + (Math.Abs(V) > 3 ? 9 : 0);
                        relief = relief - 0.20 * shields * Clamp01(1 - d) + 0.10 * shields * Clamp01(1 - Math.Abs(d - 1.6));
                    }
                    rel[at] = (float)relief;
                    gloss[at] = (float)(Kind.Gloss * ((0.35 + 0.85 * SnakeHud.Body.Smooth(1 - rim, 0.1, 0.7)) * (0.6 + 0.8 * rnd) * (1 - shields) + 1.05 * shields));
                }
            }
        }

        void Measure(int v)
        {
            uint[] px = Ver[v];
            int[] first = new int[W], last = new int[W];
            for (int i = 0; i < W; i++)
            {
                first[i] = H; last[i] = -1;
                for (int j = 0; j < H; j++)
                    if ((px[j * W + i] >> 24) >= 4) { if (j < first[i]) first[i] = j; last[i] = j; }
            }
            From[v] = new float[W]; To[v] = new float[W];
            int reach = Math.Max(Reach, (int)Math.Ceiling(2 * R) + 2);
            for (int i = 0; i < W; i++)
            {
                int a = H, b = -1;
                for (int k = Math.Max(0, i - reach); k <= Math.Min(W - 1, i + reach); k++)
                {
                    if (first[k] < a) a = first[k];
                    if (last[k] > b) b = last[k];
                }
                if (b < 0) { a = H / 2; b = H / 2; }
                From[v][i] = (float)((a - 0.5) / R - Cfg.SkinHalf);
                To[v][i] = (float)((b + 1.5) / R - Cfg.SkinHalf);
            }
        }

        uint[] Shade(int version, bool eyesOpen, float[] cr, float[] cg, float[] cb, float[] rel0, float[] gloss, float[] cover, float[] across,
            float[] shadow, List<Label> labels)
        {
            int n = W * H;
            double r = R;
            // tx = tangent towards the tail: +1 heading left, -1 heading right, 0 standing upright
            double up = version == Left ? 1 : version == Right ? -1 : 0;
            float[] R0 = (float[])cr.Clone(), G0 = (float[])cg.Clone(), B0 = (float[])cb.Clone(), rel = (float[])rel0.Clone();

            if (version != Plain)
                foreach (Label l in labels)
                    for (int i = 0; i < l.Width && l.I0 + i < W; i++)
                        for (int j = 0; j < H; j++)
                        {
                            int src = version == Left ? j * l.Width + i : (H - 1 - j) * l.Width + (l.Width - 1 - i);
                            int at = j * W + l.I0 + i;
                            double T = l.Text[src], Hh = l.Halo[src];
                            if (T <= 0 && Hh <= 0) continue;
                            rel[at] = (float)(rel[at] * (1 - 0.75 * Hh) + 0.75 * Hh);
                            if (!l.Dark)
                            {
                                float keep = (float)(1 - 0.42 * Hh);
                                R0[at] *= keep; G0[at] *= keep; B0[at] *= keep;
                            }
                            R0[at] = (float)(R0[at] * (1 - T) + Ch(l.Ink, 16) * T);
                            G0[at] = (float)(G0[at] * (1 - T) + Ch(l.Ink, 8) * T);
                            B0[at] = (float)(B0[at] * (1 - T) + Ch(l.Ink, 0) * T);
                            rel[at] = (float)(rel[at] * (1 - T) + 1.12 * T);
                        }

            uint[] px = new uint[n];
            int drop = (int)Math.Round(Cfg.ShadowDrop * r * up);
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    int at = j * W + i;
                    int sj = j - drop;
                    double sh = sj >= 0 && sj < H ? shadow[sj * W + i] * Cfg.ShadowStrength : 0;
                    double cov = cover[at];
                    double alpha = cov + sh * (1 - cov);
                    if (alpha <= 0.002) continue;
                    double red = 0, green = 0, blue = 0;
                    if (cov > 0)
                    {
                        double nv = across[at], nz = Math.Sqrt(Math.Max(0, 1 - nv * nv)), nY = nv * up;
                        double dif = Clamp01(nY * Light[1] + nz * Light[2]);
                        double sp = Clamp01(nY * Half[1] + nz * Half[2]);
                        double s2 = sp * sp, s4 = s2 * s2, s8 = s4 * s4, spec = s8 * s8 * s8 * s4 * s2;
                        double f = rel[at] * (0.40 + 0.74 * dif), add = spec * 0.30 * gloss[at];
                        if (Kind.Natural) { f = rel[at] * (0.62 + 0.40 * dif) * (0.56 + 0.46 * Math.Sqrt(nz)); add = s8 * s2 * 0.35 * gloss[at]; }      // matt, round
                        red = R0[at] * f + add; green = G0[at] * f + add; blue = B0[at] * f + add;

                        double S = -Cfg.SkinEnd + (i + 0.5) / r, V = (j + 0.5) / r - Cfg.SkinHalf;
                        if (Kind.Natural) { if (S < 30) NaturalFace(S, V, eyesOpen, ref red, ref green, ref blue); }
                        else if (S < 13) Face(S, V, up, eyesOpen, ref red, ref green, ref blue);
                    }
                    uint a8 = (uint)(Clamp01(alpha) * 255 + 0.5);
                    uint r8 = (uint)(Clamp01(red) * cov * 255 + 0.5);
                    uint g8 = (uint)(Clamp01(green) * cov * 255 + 0.5);
                    uint b8 = (uint)(Clamp01(blue) * cov * 255 + 0.5);
                    px[at] = (a8 << 24) | (Math.Min(r8, a8) << 16) | (Math.Min(g8, a8) << 8) | Math.Min(b8, a8);
                }
            return px;
        }

        static void Mix(int rgb, double t, ref double r, ref double g, ref double b)
        {
            if (t <= 0) return;
            r = r * (1 - t) + Ch(rgb, 16) * t;
            g = g * (1 - t) + Ch(rgb, 8) * t;
            b = b * (1 - t) + Ch(rgb, 0) * t;
        }

        // eyes, nostrils and (on the viper) brow ridges and heat pits
        void Face(double S, double V, double up, bool open, ref double red, ref double green, ref double blue)
        {
            double aa = R, eyeS = Kind.Slit ? 9.6 : 8.4, eyeV = Kind.Slit ? 6.0 : 5.0;
            for (int sd = -1; sd <= 1; sd += 2)
            {
                double a = S - eyeS, b = V - eyeV * sd;
                if (Kind.Slit)
                {
                    // the brow: a raised light ridge on the inner side of the eye, its shadow just over the eye
                    double arc = V * sd - (eyeV - 2.25) - 0.09 * a * a;
                    if (Math.Abs(a) < 3.6)
                    {
                        Mix(0xBFEAF4, 0.85 * Clamp01((0.6 - Math.Abs(arc)) * aa + 0.5) * Clamp01(3.6 - Math.Abs(a)), ref red, ref green, ref blue);
                        Mix(0x083A55, 0.8 * Clamp01((0.35 - Math.Abs(arc - 0.85)) * aa + 0.5) * Clamp01(3.2 - Math.Abs(a)), ref red, ref green, ref blue);
                    }
                    // heat pit, between eye and nostril
                    double ha = S - 5.0, hb = V - 4.4 * sd;
                    Mix(0x061C28, Clamp01((0.75 - Math.Sqrt(ha * ha + hb * hb)) * aa + 0.5), ref red, ref green, ref blue);
                }
                if (Math.Abs(a) > 3 || Math.Abs(b) > 3) continue;
                if (open)
                {
                    double de = Math.Sqrt(a / 1.95 * (a / 1.95) + b / 1.65 * (b / 1.65));
                    Mix(Kind.EyeRim, Clamp01((1.18 - de) * 1.8 * aa + 0.5), ref red, ref green, ref blue);
                    Mix(Kind.Eye, Clamp01((0.98 - de) * 1.8 * aa + 0.5), ref red, ref green, ref blue);
                    double pupil = Kind.Slit ? Math.Sqrt(a / 1.5 * (a / 1.5) + b / 0.36 * (b / 0.36)) : Math.Sqrt(a * a + b * b);
                    Mix(Kind.Pupil, Clamp01((1.0 - pupil) * (Kind.Slit ? 0.5 : 1) * aa + 0.5), ref red, ref green, ref blue);
                    // glint always on the screen's upper left
                    double gx = a * up + 0.55, gy = b * up + 0.6;
                    if (up == 0) { gx = -b + 0.55; gy = a + 0.6; }
                    Mix(0xFFFFFF, Clamp01((0.42 - Math.Sqrt(gx * gx + gy * gy)) * aa + 0.5), ref red, ref green, ref blue);
                }
                else if (Math.Abs(a) < 2.1)
                    Mix(Kind.Pupil, Clamp01((0.34 - Math.Abs(b + 0.10 * a * a * sd)) * aa + 0.5), ref red, ref green, ref blue);
            }
            for (int sd = -1; sd <= 1; sd += 2)
            {
                double a = S - 1.9, b = V - 1.7 * sd;
                if (Math.Abs(a) > 1 || Math.Abs(b) > 1) continue;
                Mix(Kind.Slit ? 0x072434 : Kind.Pupil, Clamp01((0.42 - Math.Sqrt(a * a + b * b)) * aa + 0.5), ref red, ref green, ref blue);
            }
        }

        // thick anti-aliased line into a coverage mask (the tick)
        static void Stroke(float[] m, int w, int h, double ax, double ay, double bx, double by, double width)
        {
            double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    double px = i + 0.5 - ax, py = j + 0.5 - ay;
                    double t = Clamp01((px * dx + py * dy) / len2);
                    double ex = px - dx * t, ey = py - dy * t;
                    float c = (float)Clamp01(width / 2 - Math.Sqrt(ex * ex + ey * ey) + 0.5);
                    if (c > m[j * w + i]) m[j * w + i] = c;
                }
        }

        static float[] Blur(float[] src, int w, int h, double sigma)
        {
            int rad = Math.Max(1, (int)Math.Ceiling(sigma * 2.6));
            float[] k = new float[2 * rad + 1];
            double sum = 0;
            for (int i = -rad; i <= rad; i++) { k[i + rad] = (float)Math.Exp(-i * i / (2 * sigma * sigma)); sum += k[i + rad]; }
            for (int i = 0; i < k.Length; i++) k[i] = (float)(k[i] / sum);
            float[] tmp = new float[w * h], dst = new float[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float v = 0;
                    for (int t = -rad; t <= rad; t++) { int x = i + t; if (x >= 0 && x < w) v += src[j * w + x] * k[t + rad]; }
                    tmp[j * w + i] = v;
                }
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float v = 0;
                    for (int t = -rad; t <= rad; t++) { int y = j + t; if (y >= 0 && y < h) v += tmp[y * w + i] * k[t + rad]; }
                    dst[j * w + i] = v;
                }
            return dst;
        }
    }
}
