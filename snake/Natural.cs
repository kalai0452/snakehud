// The natural movement (skins with Natural = true) while the snake is out on the work area.
// The Track is the smooth line it travels along. On top of that lies an uneven S-wave that is fixed to the ground: a body
// point is that line plus the wave's height there, and points are spaced by true arc length. Creeping goes in pulses:
// reach (tail lies still, the front straightens, the head goes forward), then gather (head still, the front bends again and
// the rear is drawn up). Coil, threat S, head search and tail tremble change the heading along the body, so length is kept.
using System;
using System.Collections.Generic;

namespace SnakeHud
{
    partial class Snake
    {
        bool Nat { get { return Body.Kind.Natural; } }
        bool Flex { get { return Out && !asleep && Body.Kind.Natural && shapeN > 1; } }

        // ---- the wave on the ground (body units) ----
        readonly List<float> wave = new List<float>();
        double wavePhi, waveH, waveSign = 1, waveAngle = 0.95, waveRadius = 30, wavePeak = 70;
        int waveFrom;

        double WaveAt(double u)
        {
            if (u < 0) u = -u;
            double f = u / Cfg.WaveStep;
            int i = (int)f;
            while (i + 1 - waveFrom >= wave.Count)
            {
                double ds = Cfg.WaveStep / Math.Cos(wavePhi);
                if (waveH * waveSign > wavePeak)
                {
                    waveSign = -waveSign;
                    waveAngle = Rand(Cfg.WaveAngleMin, Cfg.WaveAngleMax);
                    waveRadius = Rand(Cfg.WaveRadiusMin, Cfg.WaveRadiusMax);
                    wavePeak = wavePeak > (Cfg.WavePeakMin + Cfg.WavePeakMax) / 2 && random.NextDouble() < 0.7 ? Rand(Cfg.WavePeakMin, 30) : Rand(30, Cfg.WavePeakMax);
                }
                wavePhi += Limit(waveSign * waveAngle - wavePhi, ds / waveRadius);
                waveH += Math.Tan(wavePhi) * Cfg.WaveStep;
                wave.Add((float)waveH);
            }
            if (wave.Count > 24000) { wave.RemoveRange(0, 8000); waveFrom += 8000; }
            int k = Math.Max(0, i - waveFrom);
            return wave[k] + (wave[k + 1] - wave[k]) * (f - i);
        }

        // ---- state ----
        double held;
        double gain, straight, coilK, threat, yaw, tremble, bubble;
        double bubbleX, bubbleY, sideX, sideY, rawNear = 1e9;
        int phase;                                     // 0 reach, 1 gather, 2 pause
        double phaseT, phaseLen = -1, tailAt, lookNext, lookWant, moveUntil, coilSign = 1;
        bool coiling, moving;
        double natTime, flickLeft, flickStart = -1, reachBase = double.NaN, reachD;

        double[] bX = new double[0], bY, bT, nX, nY, nT;
        Point[] shape = new Point[0];
        int shapeN;
        string shapeKey;
        public bool Coiled { get { return coiling; } }
        public double Straightened { get { return straight; } }
        public double CoilAmount { get { return coilK; } }

        void ResetShape()
        {
            dispX = new double[0];
            shapeN = 0; shapeKey = null; gain = 0; straight = 0; coilK = 0; coiling = false; threat = 0; bubble = 0; phase = 0; phaseT = 0; phaseLen = -1;
        }

        double StepS(int i) { return Math.Min(Body.Length, i * Cfg.ShapeStep); }
        int Count { get { return (int)Math.Ceiling(Body.Length / Cfg.ShapeStep) + 1; } }

        // how much of the wave the body takes at s: the front is bent most, the tail trails in a long soft curve
        double Amp(double s)
        {
            double f = s / Body.Length;
            double a = f < 0.3 ? 1.18 : f < 0.75 ? 1.18 - 0.6 * (f - 0.3) / 0.45 : 0.58 - 0.38 * (f - 0.75) / 0.25;
            return gain * a * (1 - straight * (1 - Body.Smooth(f, Cfg.FrontFrom, Cfg.FrontTo)));
        }

        static double Soft(double v, double lo, double hi)
        {
            const double k = 30;
            if (v < lo + k) return lo + k * Math.Exp((v - lo - k) / k);
            if (v > hi - k) return hi - k * Math.Exp((hi - k - v) / k);
            return v;
        }

        // the point of the body that is s units behind the snout and at distance x along the track
        void Pos(double x, double s, out double px, out double py)
        {
            double ax, ay, x0, y0, x1, y1;
            Track.At(x, out ax, out ay);
            Track.At(x - 30 * Z, out x0, out y0);
            Track.At(Math.Min(x + 30 * Z, Math.Max(x, Track.Last)), out x1, out y1);
            double tx = x1 - x0, ty = y1 - y0, m = Math.Sqrt(tx * tx + ty * ty);
            if (m < 1e-6) { tx = 1; ty = 0; m = 1; }
            tx /= m; ty /= m;
            double off = Amp(s) * Z * WaveAt(x / size * waveK + waveC);
            px = ax - ty * off; py = ay + tx * off;
            if (held > 0)
            {
                double half = (Cfg.BodyHalf + 2) * Z;
                px += (Soft(px, X0 + half, X1 - half) - px) * held;
                py += (Soft(py, Y0 + half, Y1 - half) - py) * held;
            }
        }

        double Room0 { get { return Cfg.DodgeDist + Cfg.BodyHalf * Z + Cfg.BubbleExtra; } }

        // The flinch: what is within the mouse's room moves out sideways, and the body next to it goes along in a smooth
        // bulge. Worked out on the ground each step, so the body flows round the place as it slides past.
        double[] dispX = new double[0], dispY, need;
        void Flinch(double dt)
        {
            if (dispX.Length != shapeN) { dispX = new double[shapeN]; dispY = new double[shapeN]; need = new double[shapeN]; }
            double r = Room0;
            double[] tx = new double[shapeN], ty = new double[shapeN], best = new double[shapeN];
            if (bubble > 0)
            {
                rawNear = 1e9;
                // each stretch of body that lies in the mouse's room leaves it on one side, the side it is mostly on
                for (int i = 0; i < shapeN; i++) need[i] = 0;
                for (int i = 0; i < shapeN; )
                {
                    double mean = 0, was = 0;
                    int end = i;
                    for (; end < shapeN; end++)
                    {
                        double dx = shape[end].X - bubbleX, dy = shape[end].Y - bubbleY, q = Math.Sqrt(dx * dx + dy * dy);
                        rawNear = Math.Min(rawNear, q);
                        if (q >= r) break;
                        mean += dx * sideX + dy * sideY;
                        was += dispX[end] * sideX + dispY[end] * sideY;
                    }
                    double side = Math.Abs(was) > 5 ? Math.Sign(was) : mean < -3 * (end - i) ? -1 : 1;
                    for (int j = i; j < end; j++)
                    {
                        double dx = shape[j].X - bubbleX, dy = shape[j].Y - bubbleY, a = dx * sideY - dy * sideX, b = dx * sideX + dy * sideY;
                        need[j] = side * (Math.Sqrt(Math.Max(0, r * r - a * a)) - side * b);
                    }
                    i = end + 1;
                }
                for (int j = 0; j < shapeN; j++)
                {
                    if (need[j] == 0) continue;
                    for (int i = 0; i < shapeN; i++)
                    {
                        double k = 1 - Body.Smooth(Math.Abs(StepS(i) - StepS(j)), 30, Cfg.BulgeLength), m = Math.Abs(need[j]) * k;
                        if (m > best[i]) { best[i] = m; tx[i] = sideX * need[j] * k; ty[i] = sideY * need[j] * k; }
                    }
                }
                // what the bulge of a neighbour would drag back into the room goes on round the mouse
                for (int i = 0; i < shapeN; i++)
                {
                    double dx = shape[i].X + tx[i] - bubbleX, dy = shape[i].Y + ty[i] - bubbleY, q = Math.Sqrt(dx * dx + dy * dy);
                    if (q >= r || q < 1e-3) continue;
                    tx[i] += dx / q * (r - q); ty[i] += dy / q * (r - q);
                }
            }
            for (int i = 0; i < shapeN; i++)
            {
                // eased, so nothing ever jumps
                double ex = tx[i] - dispX[i], ey = ty[i] - dispY[i], d = Math.Sqrt(ex * ex + ey * ey);
                double go = dt * (tx[i] != 0 || ty[i] != 0 ? Cfg.FlinchSpeed : Cfg.FlinchBack);
                if (d > go) { ex *= go / d; ey *= go / d; }
                dispX[i] += ex; dispY[i] += ey;
            }
        }

        bool settling;
        double Pushed()
        {
            double sum = 0;
            for (int i = 0; i < dispX.Length; i++) sum += Math.Abs(dispX[i]) + Math.Abs(dispY[i]);
            return sum;
        }

        bool Flinched()
        {
            for (int i = 0; i < dispX.Length; i++) if (Math.Abs(dispX[i]) + Math.Abs(dispY[i]) > 0.01) return true;
            return false;
        }

        // body points spaced by true arc length, from the head backwards or from the tail forwards
        void March(bool fromTail, double start)
        {
            int n = Count;
            if (bX.Length != n) { bX = new double[n]; bY = new double[n]; bT = new double[n]; nX = new double[n]; nY = new double[n]; nT = new double[n]; shape = new Point[n]; }
            double x = start, px, py, sign = fromTail ? 1 : -1;
            int from = fromTail ? n - 1 : 0, step = fromTail ? -1 : 1;
            Pos(x, StepS(from), out px, out py);
            bX[from] = px; bY[from] = py; bT[from] = x;
            for (int i = from + step; i >= 0 && i < n; i += step)
            {
                double s = StepS(i), want = Math.Abs(s - StepS(i - step)) * Z, dx = want * 0.75, qx = 0, qy = 0;
                for (int again = 0; again < 3; again++)
                {
                    Pos(x + sign * dx, s, out qx, out qy);
                    double d = Math.Sqrt((qx - px) * (qx - px) + (qy - py) * (qy - py));
                    if (again < 2) dx = Math.Max(0.06 * want, Math.Min(1.05 * want, dx * want / Math.Max(d, 1e-3)));
                }
                x += sign * dx;
                px = qx; py = qy;
                bX[i] = px; bY[i] = py; bT[i] = x;
            }
            shapeN = n;
        }

        static double Unwrap(double a, double near) { return a + 2 * Math.PI * Math.Round((near - a) / (2 * Math.PI)); }

        // heading changes along the body (head search, coil, threat S, tail tremble) on top of the marched points
        void Bend()
        {
            int n = shapeN;
            double L = Body.Length;
            double[] th = new double[n - 1];
            double last = 0;
            for (int i = 0; i < n - 1; i++)
            {
                double a = Math.Atan2(bY[i + 1] - bY[i], bX[i + 1] - bX[i]);
                th[i] = i == 0 ? a : Unwrap(a, last);
                last = th[i];
            }
            // the head is one stiff piece and is held steadier than the neck behind it
            int neck = Math.Min(n - 2, (int)(Cfg.HeadStiff / Cfg.ShapeStep)), far = Math.Min(n - 2, (int)(70 / Cfg.ShapeStep));
            double hx0, hy0, hx1, hy1;
            Track.At(bT[far], out hx0, out hy0);
            Track.At(bT[0], out hx1, out hy1);
            double axis = Unwrap(Math.Atan2(hy0 - hy1, hx0 - hx1), th[neck]);
            double headDir = th[neck] - (1 - Cfg.HeadFollow) * Limit(th[neck] - axis, 1.3);
            for (int i = 0; i < far; i++)
            {
                double s = StepS(i), back = Body.Smooth(s, Cfg.HeadStiff, 70);
                th[i] = (headDir + yaw) * (1 - back) + th[i] * back;
            }
            double k = Body.Smooth(coilK, 0, 1);
            int anchor = Math.Min(n - 1, (int)((k > 0 ? 0.45 * L : Cfg.AnchorAt) / Cfg.ShapeStep));
            if (k > 0)
            {
                double[] c = CoilHeading(n, th[0]);
                double turns = Unwrap(c[Math.Min(n - 2, anchor)], th[Math.Min(n - 2, anchor)]) - c[Math.Min(n - 2, anchor)];
                for (int i = 0; i < n - 1; i++) th[i] += (c[i] + turns - th[i]) * k;
            }
            for (int i = 0; i < n - 1; i++)
            {
                double s = StepS(i);
                if (threat > 0 && s > Cfg.HeadStiff && s < Cfg.ThreatTo)
                {
                    double q = (s - Cfg.HeadStiff) / (Cfg.ThreatTo - Cfg.HeadStiff);
                    th[i] += threat * Cfg.ThreatBend * Math.Sin(2 * Math.PI * q);
                }
                if (tremble != 0 && s > 0.92 * L) th[i] += tremble * Body.Smooth(s, 0.92 * L, L);
            }
            double[] most = new double[n - 1];
            for (int i = 1; i < n - 1; i++) most[i] = (StepS(i + 1) - StepS(i)) / (Cfg.MinBendWidths * 2 * Cfg.BodyHalf);
            Limited(th, most);
            nX[anchor] = bX[anchor]; nY[anchor] = bY[anchor];
            for (int i = anchor - 1; i >= 0; i--)
            {
                double ds = (StepS(i + 1) - StepS(i)) * Z;
                nX[i] = nX[i + 1] - Math.Cos(th[i]) * ds; nY[i] = nY[i + 1] - Math.Sin(th[i]) * ds;
            }
            for (int i = anchor + 1; i < n; i++)
            {
                double ds = (StepS(i) - StepS(i - 1)) * Z;
                nX[i] = nX[i - 1] + Math.Cos(th[i - 1]) * ds; nY[i] = nY[i - 1] + Math.Sin(th[i - 1]) * ds;
            }
            for (int i = 0; i < n; i++)
            {
                double a = i == 0 ? th[0] : i == n - 1 ? th[n - 2] : (th[i - 1] + th[i]) / 2;
                Point p = new Point();
                p.X = nX[i]; p.Y = nY[i];
                p.Tx = Math.Cos(a); p.Ty = Math.Sin(a);
                shape[i] = p;
            }
        }

        // tailward headings of a loose coil of about one and a half turns, tight at the head, wide at the tail
        double[] CoilHeading(int n, double head)
        {
            double[] c = new double[n];
            double a = head, turned = 0;
            for (int i = 0; i < n; i++)
            {
                c[i] = a;
                double s = StepS(i), r = Cfg.CoilInner + (Cfg.CoilOuter - Cfg.CoilInner) * s / Body.Length;
                // the neck turns in harder, so the head comes to lie on the body; the turns are off centre and cross each other
                double step = Cfg.ShapeStep / r * Body.Smooth(s, 4, 24) * (1 + 0.5 * (1 - Body.Smooth(s, 40, 150)) + 0.17 * Math.Sin(2 * turned + 0.9) + 0.2 * Math.Sin(1.3 * turned + 2.6) + 0.09 * Math.Sin(s / 29.0));
                turned += step;
                a += coilSign * step;
            }
            return c;
        }

        Point ShapeAt(double s)
        {
            double f = s / Cfg.ShapeStep;
            int i = (int)Math.Floor(f);
            if (s <= 0 || i < 0)
            {
                Point h = shape[0];
                h.X += h.Tx * s * Z; h.Y += h.Ty * s * Z;
                return h;
            }
            if (i >= shapeN - 1)
            {
                Point t = shape[shapeN - 1];
                t.X += t.Tx * (s - Body.Length) * Z; t.Y += t.Ty * (s - Body.Length) * Z;
                return t;
            }
            Point a = shape[i], b = shape[i + 1];
            double u = (s - StepS(i)) / Math.Max(1e-6, StepS(i + 1) - StepS(i));
            if (u > 1) u = 1;
            Point p = new Point();
            p.X = a.X + (b.X - a.X) * u; p.Y = a.Y + (b.Y - a.Y) * u;
            p.Tx = a.Tx + (b.Tx - a.Tx) * u; p.Ty = a.Ty + (b.Ty - a.Ty) * u;
            double m = Math.Sqrt(p.Tx * p.Tx + p.Ty * p.Ty);
            if (m > 1e-6) { p.Tx /= m; p.Ty /= m; }
            return p;
        }

        // how much longer the body line is than the track at the head
        double Stretch()
        {
            double slope = Amp(0) * (WaveAt(D / size * waveK + waveC + 4) - WaveAt(D / size * waveK + waveC - 4)) / 8;
            return Math.Sqrt(1 + slope * slope);
        }

        static double Toward(double v, double want, double by) { return v < want ? Math.Min(want, v + by) : Math.Max(want, v - by); }

        // ---- moving ----
        void NatMove(double now, double dt)
        {
            double since = now - boltAt;
            if (Mode == Mode.Away) return;
            bool mayRest = RestsAllowed && !emerging && now >= waryUntil;
            if (Mode == Mode.Roam && mayRest)
            {
                if (moveUntil <= 0) moveUntil = now + Rand(Cfg.MoveMin, Cfg.MoveMax);
                else if (now >= moveUntil && phase != 0) BeginRest(now);
            }
            else if (Mode == Mode.Rest && now >= restEnd) { Mode = resume = Mode.Roam; moveUntil = 0; coiling = false; }
            if (Mode == Mode.Flee || Mode == Mode.Exit || Mode == Mode.Home) coiling = false;
            moving = false;

            bool creep = Mode == Mode.Roam && coilK <= 0;
            if (creep)
            {
                Ahead(now);
                Pulse(dt);
                return;
            }
            straight = Toward(straight, 0, dt * 1.2);
            phase = 0; phaseT = 0; phaseLen = -1;
            double scale = Math.Sqrt(Math.Max(1, size / Cfg.Sizes[Cfg.SizeDefault]));
            if (Mode == Mode.Flee && flight == Flight.Bolt)
            {
                boltSpeed = since < 1.0 ? 1 : 0;
                bool push = since < Cfg.BoltHold || hunted || mouseGap < Cfg.DodgeDist + Cfg.ClearBy;
                if (since < Cfg.FlinchSeconds * 0.5) speed = Math.Min(speed, 120);
                else if (push) speed = Math.Min(Cfg.BoltTop * scale, speed + Cfg.BoltAccel * dt);
                else speed += (Cfg.NaturalGlide * 0.6 - speed) * Math.Min(1, dt / Cfg.BoltFade);
            }
            else if (Mode == Mode.Flee) Ease(Cfg.NaturalGlide * scale, 220 * dt);
            else if (Mode == Mode.Exit) Ease(Cfg.BoltTop * scale, Cfg.BoltAccel * dt);
            else if (Mode == Mode.Home) Ease(Cfg.HurrySpeed, 200 * dt);
            else Ease(0, (speed > 200 ? 900 : 120) * dt);                 // alert, rest, lying: come to a stop

            if (speed <= 0) return;
            D += speed * dt / Stretch();
            moving = true;
            Ahead(now);
        }

        // reach: the tail holds and the head goes forward; gather: the head holds and the rear is drawn up
        void Pulse(double dt)
        {
            if (phaseLen < 0)
            {
                phaseLen = phase == 0 ? Rand(Cfg.ReachMin, Cfg.ReachMax) : phase == 1 ? Rand(Cfg.GatherMin, Cfg.GatherMax)
                    : random.NextDouble() < Cfg.StopChance ? Rand(Cfg.StopMin, Cfg.StopMax) : Rand(0.1, 0.4);
                phaseT = 0;
                if (phase == 0) { if (shapeN < 2) March(false, D); tailAt = bT[shapeN - 1]; reachBase = double.NaN; }
            }
            phaseT += dt;
            double q = Body.Smooth(phaseT / phaseLen, 0, 1);
            double deep = Cfg.StraightenBy * (now0 < waryUntil ? 0.8 : 1);
            if (phase == 0) { straight = Math.Max(straight, deep * q); moving = true; }
            else if (phase == 1) { straight = Math.Min(straight, deep * (1 - q)); moving = true; }
            if (phaseT >= phaseLen) { phase = (phase + 1) % 3; phaseLen = -1; }
        }

        double now0;

        void BeginRest(double now)
        {
            Mode = resume = Mode.Rest;
            coiling = false;
            double length = Rand(Cfg.LieMin, Cfg.LieMax);
            if (random.NextDouble() < Cfg.CoilChance && CoilFits()) { coiling = true; length = Rand(Cfg.CoilMin, Cfg.CoilMax); }
            restEnd = now + length;
        }

        // would the coil stay on the screen? (tries both ways round)
        public bool CoilFits()
        {
            if (shapeN < 2) return false;
            double keep = coilK;
            for (int way = 0; way < 2; way++)
            {
                coilSign = way == 0 ? (random.Next(2) == 0 ? 1 : -1) : -coilSign;
                coilK = 1;
                Bend();
                bool ok = true;
                double m = Cfg.BodyHalf * Z;
                for (int i = 0; i < shapeN; i++) if (shape[i].X < X0 + m || shape[i].X > X1 - m || shape[i].Y < Y0 + m || shape[i].Y > Y1 - m) { ok = false; break; }
                coilK = keep;
                Bend();
                if (ok) return true;
            }
            return false;
        }

        // for --vipercheck: how far the body turns to each side of the line it travels, and the speed it travels at
        public double Swing()
        {
            double lo = 0, hi = 0;
            for (int i = 0; i < shapeN; i++)
            {
                double s = StepS(i);
                if (s < 40 || s > 0.82 * Body.Length) continue;
                double x0, y0, x1, y1;
                Track.At(bT[i] - 30 * Z, out x0, out y0);
                Track.At(bT[i] + 30 * Z, out x1, out y1);
                double d = Math.Atan2(shape[i].Ty, shape[i].Tx) - Math.Atan2(y0 - y1, x0 - x1);
                d = Math.Atan2(Math.Sin(d), Math.Cos(d));
                lo = Math.Min(lo, d); hi = Math.Max(hi, d);
            }
            return (hi - lo) / 2;
        }
        public double SpeedNow { get { return speed; } }

        // test hooks for the pictures
        public void ForceCoil(double now) { if (CoilFits()) { Mode = resume = Mode.Rest; coiling = true; restEnd = now + 60; } }

        double NatLook()
        {
            Point head = shape[0], back = shape[Math.Min(shapeN - 1, (int)(60 / Cfg.ShapeStep))];
            double to = Math.Atan2(cursor.Y - head.Y, cursor.X - head.X), is0 = Math.Atan2(head.Y - back.Y, head.X - back.X);
            return Limit(Unwrap(to, is0) - is0, Cfg.NatLookMax);
        }

        // once per step, after moving and after the mouse: ease the pose, rebuild the points if anything changed
        void NatShape(double now, double dt)
        {
            now0 = now;
            natTime += dt;
            gain = Toward(gain, Mode == Mode.Home ? 0 : 1, dt * Cfg.GainRate);
            held = Toward(held, emerging || Spanning || Mode == Mode.Exit || Mode == Mode.Home ? 0 : 1, dt * 0.8);
            bool alert = Mode == Mode.Alert;
            bool mouseClose = cursor.Present && shapeN > 1 && mouseGap < Cfg.NoticeDist;
            coilK = Toward(coilK, coiling ? 1 : 0, dt / (coiling ? Cfg.CoilSeconds : Mode == Mode.Flee || Mode == Mode.Exit ? 0.5 : Cfg.CoilSeconds * 0.6));
            threat = Toward(threat, alert && mouseClose ? 1 : 0, dt / (alert ? 0.7 : 0.35));
            tremble = alert && mouseClose ? 0.45 * Math.Sin(natTime * 42) : 0;

            // the head searches as it creeps, now and then when it lies still, and watches the mouse when wary
            double want = 0, rate = 0.7;
            if (alert && cursor.Present && shapeN > 1) { want = NatLook(); rate = 1.6; }
            else if (Mode == Mode.Roam && (phase != 2 || speed > 0))
                want = Cfg.SearchAngle * (0.7 * Math.Sin(natTime * 0.93) + 0.3 * Math.Sin(natTime * 2.17 + 1.3));
            else if (Mode == Mode.Roam || Mode == Mode.Rest || Mode == Mode.Still)
            {
                if (now >= lookNext) { lookNext = now + Rand(2.5, 7); lookWant = Rand(-1, 1) * Cfg.SearchAngle; }
                want = lookWant; rate = 0.45;
            }
            yaw = Toward(yaw, want, dt * rate);

            // the mouse's room
            bool near = cursor.Present && (bubble > 0 || tooNear || Mode == Mode.Flee || Mode == Mode.Exit);
            if (near && (bubble <= 0 ? mouseGap < Cfg.DodgeDist + Cfg.BubbleExtra : rawNear < Room0 + 20))
            {
                if (bubble <= 0) SetSide();
                bubble = 1; bubbleX = cursor.X; bubbleY = cursor.Y;
            }
            else bubble = 0;

            string key = D.ToString("R") + " " + Math.Round(straight, 4) + " " + Math.Round(gain, 4) + " " + Math.Round(coilK, 4) + " " + Math.Round(threat, 3)
                + " " + Math.Round(yaw, 3) + " " + Math.Round(tremble, 3) + " " + Math.Round(Z, 3) + " " + Math.Round(held, 3) + (bubble > 0 ? " " + Math.Round(bubbleX) + " " + Math.Round(bubbleY) : "");
            if (key != shapeKey || settling)
            {
                if (key != shapeKey) dirty = true;
                shapeKey = key;
                Build();
                double was = Pushed();
                Flinch(dt);
                Displace();
                Smoothed();
                settling = Math.Abs(Pushed() - was) > 0.01;          // lies still once the flinch has stopped changing
                if (settling) dirty = true;
            }
        }

        void Build()
        {
            if (phase == 0 && phaseLen >= 0 && Mode == Mode.Roam && coilK <= 0 && shapeN > 1 && bubble <= 0 && !Flinched())
            {
                // how far the head gets with the tail held still; the points themselves are always laid from the head
                March(true, tailAt);
                if (double.IsNaN(reachBase)) { reachBase = bT[0]; reachD = D; }
                D = Math.Max(D, reachD + bT[0] - reachBase);
            }
            March(false, D);
            Bend();
        }

        // what the flinch and the screen's edge move the body by. It may change only gently from joint to joint and is
        // then averaged along the body, so neither can fold the body or leave a corner in it.
        double[] offX = new double[0], offY;
        void Displace()
        {
            int n = shapeN;
            if (offX.Length != n) { offX = new double[n]; offY = new double[n]; }
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                double x = shape[i].X + (i < dispX.Length ? dispX[i] : 0), y = shape[i].Y + (i < dispY.Length ? dispY[i] : 0);
                x += (Math.Max(X0 + 8 * Z, Math.Min(X1 - 8 * Z, x)) - x) * held;
                y += (Math.Max(Y0 + 8 * Z, Math.Min(Y1 - 8 * Z, y)) - y) * held;
                offX[i] = x - shape[i].X; offY[i] = y - shape[i].Y;
                if (Math.Abs(offX[i]) + Math.Abs(offY[i]) > 0.01) any = true;
            }
            if (!any) return;
            double most = Cfg.OffsetSlope * Cfg.ShapeStep * Z;
            for (int i = 1; i < n; i++) Near1(i, i - 1, most);
            for (int i = n - 2; i >= 0; i--) Near1(i, i + 1, most);
            for (int pass = 0; pass < 2; pass++) { Average(offX, Cfg.OffsetSpread); Average(offY, Cfg.OffsetSpread); }
            for (int i = 0; i < n; i++) { shape[i].X += offX[i]; shape[i].Y += offY[i]; }
            for (int i = 0; i < n; i++)
            {
                double tx = shape[Math.Min(n - 1, i + 1)].X - shape[Math.Max(0, i - 1)].X, ty = shape[Math.Min(n - 1, i + 1)].Y - shape[Math.Max(0, i - 1)].Y;
                double m = Math.Sqrt(tx * tx + ty * ty);
                if (m > 1e-6) { shape[i].Tx = tx / m; shape[i].Ty = ty / m; }
            }
        }

        void Near1(int i, int of, double most)
        {
            double dx = offX[i] - offX[of], dy = offY[i] - offY[of], d = Math.Sqrt(dx * dx + dy * dy);
            if (d > most) { offX[i] = offX[of] + dx * most / d; offY[i] = offY[of] + dy * most / d; }
        }

        static void Average(double[] v, int reach)
        {
            int n = v.Length;
            double[] sum = new double[n + 1];
            for (int i = 0; i < n; i++) sum[i + 1] = sum[i] + v[i];
            for (int i = 0; i < n; i++)
            {
                int r = Math.Min(reach, Math.Min(i, n - 1 - i));       // the ends stay where they are put
                v[i] = (sum[i + r + 1] - sum[i - r]) / (2 * r + 1);
            }
        }

        // No corner anywhere: a turn sharper than a snake can make is spread over the joints on both sides of it, so the
        // body keeps its direction in all. "max" = the most each joint may turn; true = something had to be changed.
        static bool Limited(double[] th, double[] max)
        {
            int n = th.Length;
            double[] k = new double[n];
            for (int i = 1; i < n; i++)
            {
                k[i] = th[i] - th[i - 1];
                k[i] -= 2 * Math.PI * Math.Round(k[i] / (2 * Math.PI));
            }
            bool sharp = false;
            for (int again = 0; again < Cfg.RoundPasses; again++)
            {
                bool over = false;
                for (int q = 1; q < n; q++)
                {
                    int i = (again & 1) == 0 ? q : n - q;
                    double extra = k[i] - Limit(k[i], max[i]);
                    if (Math.Abs(extra) < 1e-3) continue;
                    over = sharp = true;
                    k[i] -= extra;
                    k[i > 1 ? i - 1 : i + 1] += extra / 2;
                    k[i < n - 1 ? i + 1 : i - 1] += extra / 2;
                }
                if (!over) break;
            }
            if (sharp) for (int i = 1; i < n; i++) th[i] = th[i - 1] + k[i];
            return sharp;
        }

        // the same for the finished body, after the flinch and the screen's edge have moved it; laid back where it was
        void Smoothed()
        {
            int n = shapeN - 1;
            double[] th = new double[n], len = new double[n], max = new double[n];
            double least = Cfg.MinBendWidths * 2 * Cfg.BodyHalf * Z;
            for (int i = 0; i < n; i++)
            {
                double dx = shape[i + 1].X - shape[i].X, dy = shape[i + 1].Y - shape[i].Y;
                len[i] = Math.Max(0.8 * (StepS(i + 1) - StepS(i)) * Z, Math.Sqrt(dx * dx + dy * dy));
                double a = Math.Atan2(dy, dx);
                th[i] = i == 0 ? a : Unwrap(a, th[i - 1]);
            }
            for (int i = 1; i < n; i++) max[i] = (len[i] + len[i - 1]) / 2 / least;
            if (!Limited(th, max)) return;
            double x = shape[0].X, y = shape[0].Y, cx = 0, cy = 0, weight = 0;
            for (int i = 0; i <= n; i++)
            {
                if (i > 0) { x += Math.Cos(th[i - 1]) * len[i - 1]; y += Math.Sin(th[i - 1]) * len[i - 1]; }
                double w = 1 + (i < dispX.Length ? (Math.Abs(dispX[i]) + Math.Abs(dispY[i])) / 20 : 0);       // hold hardest by the mouse
                cx += w * (shape[i].X - x); cy += w * (shape[i].Y - y); weight += w;
                nX[i] = x; nY[i] = y;
            }
            for (int i = 0; i <= n; i++)
            {
                double a = i == 0 ? th[0] : i == n ? th[n - 1] : (th[i - 1] + th[i]) / 2;
                shape[i].X = nX[i] + cx / weight; shape[i].Y = nY[i] + cy / weight;
                shape[i].Tx = Math.Cos(a); shape[i].Ty = Math.Sin(a);
            }
        }

        // radius of the circle through three points of the body; 0 where it folds straight back or has bunched up
        static double BendRadius(Point a, Point b, Point c)
        {
            double abx = b.X - a.X, aby = b.Y - a.Y, bcx = c.X - b.X, bcy = c.Y - b.Y;
            double ab = Math.Sqrt(abx * abx + aby * aby), bc = Math.Sqrt(bcx * bcx + bcy * bcy);
            if (ab < 0.5 || bc < 0.5) return 0;
            double cross = Math.Abs(abx * bcy - aby * bcx), dot = abx * bcx + aby * bcy;
            if (cross < 1e-9) return dot > 0 ? 1e9 : 0;
            double cax = c.X - a.X, cay = c.Y - a.Y;
            return ab * bc * Math.Sqrt(cax * cax + cay * cay) / (2 * cross);
        }

        // the sharpest bend of the body now, as a radius in body widths (measured over three points 9 units apart)
        public double SharpestBend()
        {
            double best = 1e9;
            for (double s = 9; s <= Body.Length - 9; s += 3)
            {
                Point a = At(s - 9), b = At(s), c = At(s + 9);
                double r = BendRadius(a, b, c) / (2 * Cfg.BodyHalf * Z);
                if (r < best) best = r;
            }
            return best;
        }

        double mouseGap = 1e9;

        // which side of the mouse the body goes: the side its nearest part is on
        void SetSide()
        {
            bubbleX = cursor.X; bubbleY = cursor.Y;
            int best = 0;
            double d = 1e18;
            for (int i = 0; i < shapeN; i++)
            {
                double q = (shape[i].X - cursor.X) * (shape[i].X - cursor.X) + (shape[i].Y - cursor.Y) * (shape[i].Y - cursor.Y);
                if (q < d) { d = q; best = i; }
            }
            sideX = -shape[best].Ty; sideY = shape[best].Tx;
            double on = (shape[best].X - cursor.X) * sideX + (shape[best].Y - cursor.Y) * sideY;
            if (Math.Abs(on) < 3) on = ((X0 + X1) / 2 - cursor.X) * sideX + ((Y0 + Y1) / 2 - cursor.Y) * sideY;
            if (on < 0) { sideX = -sideX; sideY = -sideY; }
            rawNear = 0;
        }

        // two or three quick flicks together, then a pause
        double NatTongue(double now)
        {
            if (flickStart >= 0 && now >= flickStart + Cfg.QuickFlick)
            {
                flickStart = -1;
                if (--flickLeft > 0) flickAt = now + 0.05;
                else flickAt = now + (Mode == Mode.Alert ? Rand(0.5, 1.2) : Rand(Cfg.FlickMin * 0.6, Cfg.FlickMax * 0.8));
            }
            if (flickStart < 0 && now >= flickAt)
            {
                if (flickLeft <= 0) flickLeft = 2 + random.Next(2);
                flickStart = now; flickEnd = now + Cfg.QuickFlick;
            }
            return flickStart < 0 ? 0 : Math.Sin(Math.PI * Math.Min(1, (now - flickStart) / Cfg.QuickFlick));
        }
    }
}
