// The natural skin: pointed lozenge scales in slanting rows, each over the next, pale in the middle with a fine keel and a
// little dark skin between them; grainy small scales on the head; eyes on the sides under a brow ridge. No bands.
using System;

namespace SnakeHud
{
    partial class Skin
    {
        public byte[] Gaps;                      // where the dark skin is: shown on the outside of a tight bend only
        byte[] gaps { get { return Gaps; } set { Gaps = value; } }
        static double Sm(double x, double a, double b) { return SnakeHud.Body.Smooth(x, a, b); }

        void NaturalScales(float[] cr, float[] cg, float[] cb, float[] rel, float[] gloss, float[] cover, float[] across)
        {
            double r = R, sMin = -Cfg.SkinEnd, run = 0, L = Body.Length;
            const double RowU = 0.21;                              // about ten rows across what is seen from above
            double headEnd = Kind.HeadLength;
            gaps = new byte[W * H];
            for (int i = 0; i < W; i++)
            {
                double S = sMin + (i + 0.5) / r;
                double hw = Body.Half(Math.Max(0, Math.Min(L, S)));
                double endCover = Clamp01(S * r + 0.5) * Clamp01((L - S) * r + 0.5);
                double len = Kind.ScaleLen * Math.Max(0.45, Math.Min(1.05, hw / 6.5));
                run += 1 / (len * r);
                for (int j = 0; j < H; j++)
                {
                    int at = j * W + i;
                    double V = (j + 0.5) / r - Cfg.SkinHalf;
                    cover[at] = (float)(Clamp01((hw - Math.Abs(V)) * r + 0.5) * endCover);
                    double nv = Math.Max(-1, Math.Min(1, V / Math.Max(hw, 0.01)));
                    across[at] = (float)nv;
                    if (Math.Abs(V) > hw + 1) continue;
                    double u = Math.Asin(nv) / (Math.PI / 2), au = Math.Abs(u);

                    double red = 0, green = 0, blue = 0, relief = 1, shine = Kind.Gloss;
                    double body = Sm(S, headEnd - 3, headEnd + 3);
                    if (body > 0)
                    {
                        double q = u / RowU, x = run;
                        double cx = 1e9, cq = 0; int ci = 0, cj = 0;
                        for (int row = (int)Math.Floor(q) - 1; row <= (int)Math.Floor(q) + 2; row++)
                        {
                            double off = (row & 1) * 0.5;
                            for (int k = (int)Math.Floor(x - off) - 1; k <= (int)Math.Floor(x - off) + 1; k++)
                            {
                                double px = k + off + 0.5, dx = Math.Abs(x - px) / 0.92, dq = Math.Abs(q - row) / 1.02;
                                if (dx > 1 || dq > 1 || px >= cx) continue;
                                if (Math.Pow(dx, 1.3) + Math.Pow(dq, 1.3) <= 1) { cx = px; cq = row; ci = k; cj = row; }
                            }
                        }
                        double low = Sm(au, 0.74, 0.84);                                  // the pale lowest row
                        // between two scales it is only a shade darker; the dark skin itself shows where a bend stretches it
                        Mix(Kind.Back, 1, ref red, ref green, ref blue);
                        Mix(Kind.Flank, Sm(au, 0.2, 0.75), ref red, ref green, ref blue);
                        red *= 0.93; green *= 0.93; blue *= 0.93;
                        double open = 1;
                        if (cx < 1e8)
                        {
                            double lx = (x - cx) / 0.92, ly = (q - cq) / 1.02, d = Math.Pow(Math.Abs(lx), 1.3) + Math.Pow(Math.Abs(ly), 1.3);
                            double cu = Math.Min(1, Math.Abs(cq * RowU)), sr = 0, sg = 0, sb = 0, rnd = Hash(ci, cj);
                            Mix(Kind.Back, 1, ref sr, ref sg, ref sb);
                            Mix(Kind.Flank, Sm(cu, 0.2, 0.7), ref sr, ref sg, ref sb);
                            Mix(Kind.ScaleCentre, 0.16 * (1 - Sm(d, 0.1, 0.8)), ref sr, ref sg, ref sb);
                            if (V > 0) Mix(Kind.Belly, 0.5 * Sm(cu, 0.82, 0.96), ref sr, ref sg, ref sb);     // one faint belly line
                            double shade = 0.99 + 0.05 * (rnd - 0.5);
                            double ridge = Math.Exp(-(ly * ly) / 0.012) * Sm(Math.Abs(lx), 0.85, 0.5);
                            double beside = Math.Exp(-Math.Pow((Math.Abs(ly) - 0.27) / 0.13, 2)) * Sm(Math.Abs(lx), 0.8, 0.4);
                            shade += 0.055 * ridge - 0.025 * beside - 0.045 * Sm(-lx, 0.25, 0.9);          // keel; the end under the scale before
                            sr *= shade; sg *= shade; sb *= shade;
                            double rim = Sm(d, 0.80, 1.0);
                            open = rim;
                            rim *= 0.7;
                            red = sr * (1 - rim) + red * rim; green = sg * (1 - rim) + green * rim; blue = sb * (1 - rim) + blue * rim;
                        }
                        gaps[at] = (byte)(255 * open * body);
                        // the reddish brown whip of the tail, from above
                        double tail = Sm(S, L * (1 - Kind.TailShare) - 14, L * (1 - Kind.TailShare) + 30) * (1 - 0.7 * Sm(au, 0.66, 0.9));
                        if (tail > 0)
                        {
                            double lum = (0.3 * red + 0.55 * green + 0.15 * blue) / 0.62, tr = Ch(Kind.TailColour, 16) * lum, tg = Ch(Kind.TailColour, 8) * lum, tb = Ch(Kind.TailColour, 0) * lum;
                            red = red * (1 - tail) + tr * tail; green = green * (1 - tail) + tg * tail; blue = blue * (1 - tail) + tb * tail;
                        }
                    }
                    if (body < 1)
                    {
                        // tiny grains: the nearest of jittered points on a fine grid
                        const double cell = 1.25;
                        double gx = S / cell, gy = V / cell, d1 = 9, d2 = 9, rnd = 0;
                        int ix = (int)Math.Floor(gx), iy = (int)Math.Floor(gy);
                        for (int a = ix - 1; a <= ix + 1; a++)
                            for (int b = iy - 1; b <= iy + 1; b++)
                            {
                                double ex = gx - a - Hash(a, b + 40), ey = gy - b - Hash(b + 90, a), e = Math.Sqrt(ex * ex + ey * ey);
                                if (e < d1) { d2 = d1; d1 = e; rnd = Hash(a + 7, b + 7); } else if (e < d2) d2 = e;
                            }
                        double hr = 0, hg = 0, hb = 0;
                        Mix(Kind.Head, 1, ref hr, ref hg, ref hb);
                        Mix(Kind.Flank, Sm(au, 0.45, 0.8), ref hr, ref hg, ref hb);
                        Mix(Kind.ScaleCentre, 0.09 * (1 - Sm(d1, 0.1, 0.6)), ref hr, ref hg, ref hb);
                        Mix(Kind.Skin, 0.11 * (1 - Sm(d2 - d1, 0.02, 0.28)), ref hr, ref hg, ref hb);
                        double shade = 0.98 + 0.07 * (rnd - 0.5);
                        red = red * body + hr * shade * (1 - body); green = green * body + hg * shade * (1 - body); blue = blue * body + hb * shade * (1 - body);
                    }
                    // names: the state colour under a session that is not simply working
                    if (Painted)
                        foreach (Span sp in Body.Spans)
                        {
                            if (sp.Band.State == State.Working || Kind.OneColour && sp.Band.State != State.Needs) continue;
                            double t = Sm(S, sp.S0 - 3, sp.S0 + 1) * Sm(S, sp.S1 + 3, sp.S1 - 1);
                            if (t <= 0) continue;
                            int c = ColourOf(sp.Band.State == State.Needs ? Paint.Needs : sp.Band.State == State.Done ? Paint.Done : sp.Band.State == State.Anti ? Paint.Anti : Paint.Failed);
                            double lum = 0.55 + 0.45 * (0.3 * red + 0.55 * green + 0.15 * blue) / 0.62;
                            red = red * (1 - t) + Ch(c, 16) * lum * t; green = green * (1 - t) + Ch(c, 8) * lum * t; blue = blue * (1 - t) + Ch(c, 0) * lum * t;
                        }
                    cr[at] = (float)red; cg[at] = (float)green; cb[at] = (float)blue;
                    rel[at] = (float)relief;
                    gloss[at] = (float)shine;
                }
            }
        }

        // eyes at the edges under a brow ridge, a pale lip line, two tiny nostrils: all as seen from above
        void NaturalFace(double S, double V, bool open, ref double red, ref double green, ref double blue)
        {
            double aa = R, side = V < 0 ? -1 : 1, v = Math.Abs(V), hw = Body.Half(Math.Max(0, S));
            // lip line: pale along the outline of the front half of the head, fading at the jaw
            Mix(Kind.Lip, 0.3 * Clamp01((v - (hw - 0.6)) * aa + 0.5) * Sm(S, 0.5, 3) * Sm(S, 23, 14), ref red, ref green, ref blue);
            // the sharp edge from the snout over the eye, and the crown behind it a touch darker
            double canth = 2.0 + 0.27 * S;
            if (S > 1.5 && S < 9) Mix(Kind.ScaleCentre, 0.22 * Clamp01(1 - Math.Abs(v - canth) / 0.55) * Sm(S, 1.5, 4), ref red, ref green, ref blue);
            double a = S - 9.6, b = v - (hw - 0.95);
            // brow ridge, inboard of the eye
            if (Math.Abs(a) < 4.2)
            {
                double arc = b + 1.45 + 0.07 * a * a, fade = Clamp01((4.2 - Math.Abs(a)) / 1.6);
                Mix(Kind.ScaleCentre, 0.45 * fade * Clamp01((0.6 - Math.Abs(arc)) * aa + 0.5), ref red, ref green, ref blue);
                Mix(Kind.Skin, 0.6 * fade * Clamp01((0.35 - Math.Abs(arc - 0.75)) * aa + 0.5), ref red, ref green, ref blue);
            }
            double e = Math.Sqrt(a / 1.7 * (a / 1.7) + b / 0.95 * (b / 0.95));
            Mix(Kind.EyeRim, Clamp01((1.2 - e) * 1.4 * aa + 0.5), ref red, ref green, ref blue);
            if (open)
            {
                Mix(Kind.Iris, Clamp01((0.92 - e) * 1.4 * aa + 0.5), ref red, ref green, ref blue);
                Mix(Kind.Pupil, 0.85 * Clamp01((0.28 - Math.Abs(a)) * aa + 0.5) * Clamp01((b + 0.1) * aa + 0.5) * Clamp01((0.95 - e) * aa + 0.5), ref red, ref green, ref blue);
                double gx = a + 0.6, gy = b + 0.25;
                Mix(0xDDE8E0, 0.8 * Clamp01((0.32 - Math.Sqrt(gx * gx + gy * gy)) * aa + 0.5), ref red, ref green, ref blue);
            }
            double na = S - 2.2, nb = v - 1.9;
            if (Math.Abs(na) < 1 && Math.Abs(nb) < 1) Mix(Kind.EyeRim, Clamp01((0.42 - Math.Sqrt(na * na + nb * nb)) * aa + 0.5), ref red, ref green, ref blue);
        }
    }
}
