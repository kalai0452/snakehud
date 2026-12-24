// What the oscillator chain does to the snake: the wave of the path it lays, the small sideways shift of the drawn body
// (envelope and flinch), the reflexes to the mouse and to the sessions. Also the two new ways to move, which work with
// any brain: patrolling the edges and coiling up in a corner.
using System;

namespace SnakeHud
{
    partial class Snake
    {
        public Cpg Cpg;                                 // null = one of the other brains
        public int Corner = 3;                          // 0 top left, 1 top right, 2 bottom left, 3 bottom right
        public bool Smooth;                             // false = wavy: the path it lays waves like a snake

        readonly float[] shift = new float[Cpg.N];      // the wave's sideways shift of the drawn body at each node, body units
        readonly float[] bendX = new float[Cpg.N], bendY = new float[Cpg.N];    // the bow, as a screen vector: it cannot tear the body
        double cpgD = double.NaN, pace = 1, pulseUntil, bodySince = -1;
        bool noShift, shifted, neededBefore, bowing;
        double bowX, bowY;
        public double ShiftNow(int i) { return shift[i]; }

        bool Roaming { get { return way == Way.Roam || way == Way.Edge || way == Way.Corner; } }

        // to the corner and curled up: chosen as the way to move, or because nothing is running any more
        bool Curling { get { return way == Way.Corner || Roaming && !Has(State.Working) && !Has(State.Anti) && !Has(State.Needs); } }

        // one wave of the path, px
        double CpgWaveLength { get { return Body.Length * Math.Max(1, Z) / Cfg.CpgWaves; } }

        // added to the heading of a new piece of path at distance u
        double CpgWave(Track t, double a, double u)
        {
            double x, y, open = 110 * Z;
            t.End(out x, out y);
            double room = Math.Min(Math.Min(x - X0, X1 - x), Math.Min(y - Y0, Y1 - y));
            double fade = way == Way.Edge && !Curling ? Cfg.CpgEdgeWave * Math.Min(1, Z)// patrolling is always near an edge: it still waves
                : Math.Max(0, Math.Min(1, room / open));                          // else quiet near an edge
            double k = 2 * Math.PI / CpgWaveLength;
            return a + Cfg.CpgWiggle * Cpg.MidAmplitude * fade * Math.Cos(Cpg.Phase(0) + k * (u - D));
        }

        // the part of the heading at the head that is wave; taken off when a new path starts from there, or it counts twice
        double WaveNow { get { return Cpg == null || Nat ? 0 : Cfg.CpgWiggle * Cpg.MidAmplitude * Math.Cos(Cpg.Phase(0)); } }

        // a value along the body at s; "shift" is positive along the normal At() uses
        double Along(float[] v, double s)
        {
            double f = Math.Max(0, Math.Min(1, s / Body.Length)) * (Cpg.N - 1);
            int i = Math.Min(Cpg.N - 2, (int)f);
            return v[i] + (v[i + 1] - v[i]) * (f - i);
        }

        // how much faster or slower than usual it goes
        double CpgPace { get { return Cpg == null ? 1 : pace * Cpg.Drift * Math.Max(0.3, Math.Min(1.1, Cpg.MidAmplitude)); } }

        void CpgStep(double now, double dt)
        {
            if (Cpg == null) { shifted = false; cpgD = double.NaN; return; }
            double moved = double.IsNaN(cpgD) ? 0 : D - cpgD;
            cpgD = D;
            if (moved < 0 || moved > 400) moved = 0;                        // a new path, not a distance gone

            bool needs = Has(State.Needs), busy = Has(State.Working) || Has(State.Anti);
            if (needs && !neededBefore) pulseUntil = now + Cfg.CpgPulse;
            neededBefore = needs;
            double want = busy || needs ? 1 : 0.5;
            if (now < pulseUntil) want *= 1.4;
            if (cursor.Present && Out)
            {
                Point head = At(8);
                if (Math.Sqrt((cursor.X - head.X) * (cursor.X - head.X) + (cursor.Y - head.Y) * (cursor.Y - head.Y)) < Cfg.CpgHeadReach * Z) want *= 1.25;
            }
            pace += (want - pace) * Math.Min(1, dt * 3);
            Cpg.Arousal = coilStage == 2 ? 0.15f : busy || needs ? 1f : 0.6f;

            Flinches();
            Cpg.Step(dt, 2 * Math.PI * moved / CpgWaveLength);

            double k = 2 * Math.PI * Cfg.CpgWaves / (Body.Length * Math.Max(1, Z));
            double amp = Cfg.CpgWiggle / k / Math.Max(1, Z);                  // the path's own sideways swing, body units
            float mid = Cpg.MidAmplitude;
            double most = 0;
            for (int i = 0; i < Cpg.N; i++)
            {
                double wave = Out && coilStage == 0 && !Smooth ? -(Cpg.Amplitude(i) - mid) * amp * Math.Sin(Cpg.Phase(i)) : 0;
                float next = (float)wave, bx = Out ? Cpg.BiasX(i) : 0, by = Out ? Cpg.BiasY(i) : 0;
                most = Math.Max(most, Math.Abs(next - shift[i]) + Math.Abs(bx - bendX[i]) + Math.Abs(by - bendY[i]));
                shift[i] = next; bendX[i] = bx; bendY[i] = by;
            }
            shifted = Out;
            if (most > 0.05) dirty = true;
        }

        // the body bows out of the mouse's way: the nodes near it are pushed, and their neighbours go along
        void Flinches()
        {
            for (int i = 0; i < Cpg.N; i++) Cpg.Aim(i, 0, 0);
            if (!Out || !cursor.Present || Mode == Mode.Away) return;
            noShift = true;                                                   // measured against where it would lie by itself
            // one direction for the whole bow, away from the mouse as seen from the nearest part; kept while it lasts
            double best = 1e18;
            Point near = new Point();
            for (int i = 3; i < Cpg.N; i++)
            {
                Point p = At(Body.Length * i / (Cpg.N - 1));
                double q2 = (cursor.X - p.X) * (cursor.X - p.X) + (cursor.Y - p.Y) * (cursor.Y - p.Y);
                if (q2 < best) { best = q2; near = p; }
            }
            double nx = -near.Ty, ny = near.Tx;                              // At()'s normal there
            double on = (cursor.X - near.X) * nx + (cursor.Y - near.Y) * ny;
            bool kept = bowing && bowX * nx + bowY * ny != 0;
            double sign = kept ? Math.Sign(bowX * nx + bowY * ny) : on > 0 ? -1 : 1;
            double ax = sign * nx, ay = sign * ny;
            bool any = false;
            for (int i = 3; i < Cpg.N; i++)
            {
                double s = Body.Length * i / (Cpg.N - 1);
                Point p = At(s);
                double dx = cursor.X - p.X, dy = cursor.Y - p.Y, q = Math.Sqrt(dx * dx + dy * dy);
                double reach = Cfg.CpgBodyReach * Z + Body.Half(Math.Max(0.5, Math.Min(Body.Length - 0.5, s))) * Z;
                if (q >= reach) continue;
                any = true;
                double push = Math.Min(Cfg.CpgBowMost, (reach - q) / Z);
                for (int j = Math.Max(0, i - Spread); j <= Math.Min(Cpg.N - 1, i + Spread); j++)
                {
                    double x = push * (0.5 + 0.5 * Math.Cos(Math.PI * Math.Abs(j - i) / (Spread + 1)));          // round, no corner
                    if (x > Cpg.TargetSize(j) / (Math.Abs(ax) + Math.Abs(ay))) Cpg.Aim(j, (float)(ax * x), (float)(ay * x));
                }
            }
            bowing = any;
            if (any) { bowX = ax; bowY = ay; }
            noShift = false;
        }

        const int Spread = 8;                           // nodes on each side that go along with a bow

        // true = the mouse is by the body and the bow deals with it; false = the usual rules apply
        bool CpgCursor(double now, double d, double approach)
        {
            if (Mode == Mode.Flee || Mode == Mode.Exit || Mode == Mode.Home || !cursor.Present || d >= Cfg.NoticeDist * Cfg.WaryReach) { bodySince = -1; return false; }
            double best = 1e18, at = 0;
            for (int i = 0; i < Cpg.N; i++)
            {
                double s = Body.Length * i / (Cpg.N - 1);
                Point p = At(s);
                double q = (p.X - cursor.X) * (p.X - cursor.X) + (p.Y - cursor.Y) * (p.Y - cursor.Y);
                if (q < best) { best = q; at = s; }
            }
            if (at < 0.2 * Body.Length || approach > Cfg.FastApproach) { bodySince = -1; return false; }
            // the bow could not get clear: then it moves after all
            if (d < 0) { if (bodySince < 0) bodySince = now; else if (now - bodySince > Cfg.CpgBowPatience) { bodySince = -1; return false; } }
            else bodySince = -1;
            // it was watching the mouse: it carries on, the mouse is only coming for what lies behind it
            if (Mode == Mode.Alert) { Mode = resume == Mode.Still ? Mode.Still : Mode.Roam; SettleOut(); if (Mode == Mode.Roam || Mode == Mode.Home) Resume(); }
            return true;
        }

        // ---- patrolling the edges ----
        // head for a point a little further round the screen, clockwise, a fixed distance inside the edges
        double EdgeGoal()
        {
            double x, y;
            Track.End(out x, out y);
            double swing = Cpg == null || Nat || Smooth ? 0 : Cfg.CpgEdgeWave * Math.Min(1, Z) * Cfg.CpgWiggle * CpgWaveLength / (2 * Math.PI);    // room for the wave
            double inset = (Cfg.BodyHalf + Cfg.FatExtra) * Z + 0.4 * Radius * Z + 12 + swing;
            double l = X0 + inset, r = X1 - inset, top = Y0 + inset, bottom = Y1 - inset, w = r - l, h = bottom - top;
            double px = Math.Max(l, Math.Min(r, x)), py = Math.Max(top, Math.Min(bottom, y));
            double dt = py - top, db = bottom - py, dl = px - l, dr = r - px, near = Math.Min(Math.Min(dt, db), Math.Min(dl, dr));
            double at = near == dt ? dl : near == dr ? w + dt : near == db ? w + h + dr : 2 * w + h + db;
            at = (at + 80 + Radius * Z) % (2 * (w + h));
            double tx, ty;
            if (at < w) { tx = l + at; ty = top; }
            else if (at < w + h) { tx = r; ty = top + at - w; }
            else if (at < 2 * w + h) { tx = r - (at - w - h); ty = bottom; }
            else { tx = l; ty = bottom - (at - 2 * w - h); }
            return Near(Math.Atan2(ty - y, tx - x), heading);
        }

        // ---- coiling up in a corner ----
        // The head goes to the corner, winds a spiral from outside in that is as long as the body, and stops there, so the
        // whole body follows it into the coil.
        int coilStage;                                  // 0 on the way, 1 winding, 2 lies coiled
        double coilX, coilY, coilOuter, coilAngle, coilTurned, coilLength, coilEnd;

        public bool CornerCoiled { get { return coilStage == 2; } }

        void Uncoil() { coilStage = 0; }

        double CoilPitch { get { return 2 * (Cfg.BodyHalf + Cfg.FatExtra) * Z; } }

        // one step of path; false = the coil is complete, nothing more to lay
        bool CoilGrow()
        {
            double inner = Cfg.CpgCoilInner * Z, pitch = CoilPitch, length = Body.Length * Z;
            coilOuter = Math.Sqrt(inner * inner + pitch * length / Math.PI);
            double inset = coilOuter + (Cfg.BodyHalf + Cfg.FatExtra) * Z + 10;
            double cx = Corner == 1 || Corner == 3 ? X1 - inset : X0 + inset, cy = Corner >= 2 ? Y1 - inset : Y0 + inset;
            double x, y;
            Track.End(out x, out y);
            if (coilStage == 0)
            {
                double dx = cx - x, dy = cy - y, far = Math.Sqrt(dx * dx + dy * dy);
                if (far > coilOuter + 2)
                {
                    // aim to meet the circle along its side; already too close and pointing wrong, the turn limit swings it round
                    double to = Near(Math.Atan2(dy, dx) - Math.Asin(Math.Min(1, coilOuter / far)), heading);
                    Grow(Track, ref heading, to, Radius * Z, 0);
                    return true;
                }
                coilStage = 1;
                coilX = cx; coilY = cy;
                coilAngle = Math.Atan2(y - cy, x - cx);
                coilTurned = 0; coilLength = 0;
            }
            if (coilStage == 2) return false;
            double radius = Math.Max(inner, coilOuter - pitch * coilTurned / (2 * Math.PI)), turn = 2 / radius;
            coilAngle += turn; coilTurned += turn; coilLength += 2;
            double nx = coilX + radius * Math.Cos(coilAngle), ny = coilY + radius * Math.Sin(coilAngle);
            heading = Math.Atan2(ny - y, nx - x);
            Track.Add(nx, ny);
            if (coilLength >= length) { coilStage = 2; coilEnd = Track.Last; }
            return true;
        }
    }
}
