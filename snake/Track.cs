// The head's own path. The body point at distance s behind the snout is where the head was s px ago, so the body only
// ever slides along this line (port of ref/clip.py track): straight wavy stretches and half-circle turns.
using System;
using System.Collections.Generic;

namespace SnakeHud
{
    class Track
    {
        struct P { public double X, Y, D; public P(double x, double y, double d) { X = x; Y = y; D = d; } }
        public class Bend { public double From, To; }

        const double Step = 2.0;
        const double Rejoin = 40;            // px over which an off-wave end drifts back onto the wave
        readonly List<P> pts = new List<P>(4096);
        public readonly List<Bend> Bends = new List<Bend>();

        public static double Wave(double x) { return Cfg.CentreY + Cfg.WaveAmp * Math.Sin(2 * Math.PI * x / Cfg.WaveLen); }

        // A straight track with the head at headX, moving in direction dir (-1 = left), with room for a body behind.
        public Track(double headX, int dir, double bodyLength)
        {
            double back = bodyLength + 60;
            int n = (int)Math.Ceiling(back / Step);
            double d = 0, px = 0, py = 0;
            for (int i = 0; i <= n; i++)
            {
                double x = headX - dir * (n - i) * Step, y = Wave(x);
                if (i > 0) d += Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                pts.Add(new P(x, y, d));
                px = x; py = y;
            }
        }

        public bool Free;                    // a roaming path: it goes on straight where nothing was planned

        Track() { }

        public Track Clone()
        {
            Track t = new Track();
            t.pts.AddRange(pts);
            t.Free = Free;
            return t;
        }

        public void End(out double x, out double y) { x = pts[pts.Count - 1].X; y = pts[pts.Count - 1].Y; }

        // the path a roaming snake starts from: straight, ending at headX,headY with the given heading
        public static Track Straight(double headX, double headY, double heading, double length)
        {
            Track t = new Track();
            t.Free = true;
            int n = (int)Math.Ceiling(length / Step);
            for (int i = n; i >= 0; i--) t.pts.Add(new P(headX - i * Step * Math.Cos(heading), headY - i * Step * Math.Sin(heading), (n - i) * Step));
            return t;
        }

        public void Shift(double ratio, double ox, double oy)
        {
            for (int i = 0; i < pts.Count; i++) pts[i] = new P(pts[i].X * ratio + ox, pts[i].Y * ratio + oy, pts[i].D * ratio);
            foreach (Bend b in Bends) { b.From *= ratio; b.To *= ratio; }
        }

        public double First { get { return pts[0].D; } }
        public double Last { get { return pts[pts.Count - 1].D; } }

        int Find(double d)
        {
            int lo = 0, hi = pts.Count - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (pts[mid].D <= d) lo = mid; else hi = mid;
            }
            return lo;
        }

        public void At(double d, out double x, out double y)
        {
            if (d > Last) AppendStraight(d + 8);
            if (d < First) PrependStraight(d - 8);
            int i = Find(d);
            P a = pts[i], b = pts[i + 1];
            double f = b.D > a.D ? (d - a.D) / (b.D - a.D) : 0;
            x = a.X + (b.X - a.X) * f;
            y = a.Y + (b.Y - a.Y) * f;
        }

        // which way the head moves along x at distance d
        public int Direction(double d)
        {
            double x0, y0, x1, y1;
            At(d - 1, out x0, out y0);
            At(d + 1, out x1, out y1);
            return x1 >= x0 ? 1 : -1;
        }

        static int Sign(double v) { return v >= 0 ? 1 : -1; }

        void AppendStraight(double toD)
        {
            P end = pts[pts.Count - 1];
            if (Free) { Extend(end, pts[pts.Count - 2], toD - end.D, pts, false); return; }
            int dir = Sign(end.X - pts[pts.Count - 2].X);
            double off = end.Y - Wave(end.X), travel = 0, x = end.X, y = end.Y, d = end.D;
            while (d < toD)
            {
                double nx = x + dir * Step;
                travel += Step;
                double ny = Wave(nx) + off * (1 - Body.Smooth(travel, 0, Rejoin));
                d += Math.Sqrt((nx - x) * (nx - x) + (ny - y) * (ny - y));
                pts.Add(new P(nx, ny, d));
                x = nx; y = ny;
            }
        }

        void PrependStraight(double fromD)
        {
            P end = pts[0];
            if (Free)
            {
                List<P> more = new List<P>();
                Extend(end, pts[1], end.D - fromD, more, true);
                more.Reverse();
                pts.InsertRange(0, more);
                return;
            }
            int dir = Sign(end.X - pts[1].X);          // away from the track
            double off = end.Y - Wave(end.X), travel = 0, x = end.X, y = end.Y, d = end.D;
            List<P> add = new List<P>();
            while (d > fromD)
            {
                double nx = x + dir * Step;
                travel += Step;
                double ny = Wave(nx) + off * (1 - Body.Smooth(travel, 0, Rejoin));
                d -= Math.Sqrt((nx - x) * (nx - x) + (ny - y) * (ny - y));
                add.Add(new P(nx, ny, d));
                x = nx; y = ny;
            }
            add.Reverse();
            pts.InsertRange(0, add);
        }

        // Drop whatever was planned past distance d (keeps what is up to d).
        public void Truncate(double d)
        {
            if (d >= Last) return;
            double x, y;
            At(d, out x, out y);
            int i = Find(d);
            pts.RemoveRange(i + 1, pts.Count - i - 1);
            if (d > pts[i].D + 0.01) pts.Add(new P(x, y, d));
            for (int k = Bends.Count - 1; k >= 0; k--)
            {
                if (Bends[k].From >= d) Bends.RemoveAt(k);
                else if (Bends[k].To > d) Bends[k].To = d;
            }
        }

        // straight on from "end", away from "before"
        static void Extend(P end, P before, double length, List<P> into, bool backwards)
        {
            double tx = end.X - before.X, ty = end.Y - before.Y, m = Math.Sqrt(tx * tx + ty * ty);
            if (m < 1e-9) { tx = 1; ty = 0; m = 1; }
            for (double t = Step; t < length + Step; t += Step)
                into.Add(new P(end.X + tx / m * t, end.Y + ty / m * t, backwards ? end.D - t : end.D + t));
        }

        public void Add(double x, double y)
        {
            P end = pts[pts.Count - 1];
            pts.Add(new P(x, y, end.D + Math.Sqrt((x - end.X) * (x - end.X) + (y - end.Y) * (y - end.Y))));
        }

        // From the end of the track: ease into a lane, half circle at turnX, come back the other way and rejoin the wave.
        public void AppendTurn(double fromD, double turnX)
        {
            Truncate(fromD);
            if (fromD > Last) AppendStraight(fromD);
            P end = pts[pts.Count - 1];
            int dir = Sign(end.X - pts[pts.Count - 2].X);
            double lead = (turnX - end.X) * dir;
            if (lead < 0) { turnX = end.X; lead = 0; }
            double R = Cfg.TurnRadius;
            double lane = Cfg.CentreY + R;                                 // lower lane first, then up (as in clip.py)
            if (lead < 30)
            {
                // little room: take whichever lane is nearer, with a short run-in
                if (end.Y < Cfg.CentreY) lane = Cfg.CentreY - R;
                if (lead < 20) { turnX = end.X + dir * 20; lead = 20; }
            }
            double far = Math.Min(78, lead), near = Math.Min(14, lead * 0.2);
            double x = end.X, off = end.Y - Wave(end.X);
            while ((turnX - x) * dir > Step)
            {
                x += dir * Step;
                double dist = (turnX - x) * dir;
                double low = Body.Smooth(dist, far, near);                 // 0 far away, 1 close to the turn
                double wave = Wave(x) + off * (1 - Body.Smooth((x - end.X) * dir, 0, Rejoin));
                Add(x, wave * (1 - low) + lane * low);
            }
            Add(turnX, lane);

            Bend bend = new Bend();
            bend.From = Last;
            double other = lane > Cfg.CentreY ? lane - 2 * R : lane + 2 * R;
            double mid = (lane + other) / 2;
            int steps = (int)Math.Ceiling(Math.PI * R / 1.0);
            for (int i = 1; i <= steps; i++)
            {
                double th = Math.PI * i / steps;
                Add(turnX + dir * R * Math.Sin(th), mid + (lane - mid) * Math.Cos(th));
            }
            bend.To = Last;
            Bends.Add(bend);

            int back = -dir;
            for (double t = Step; t <= 100; t += Step)
            {
                double bx = turnX + back * t;
                double up = Body.Smooth(t, 95, 12);
                Add(bx, Wave(bx) * (1 - up) + other * up);
            }
        }

        // A turn is in the way if part of it lies between the tail and the head.
        public bool BendInBody(double headD, double length)
        {
            foreach (Bend b in Bends)
                if (b.From < headD + 1 && b.To > headD - length + 1) return true;
            return false;
        }

        // Forget what is far behind the tail or ahead of a finished slide.
        public void Prune(double headD, double length)
        {
            double keep = headD - length - 700;
            if (pts.Count < 1500 || keep <= First) return;
            foreach (Bend b in Bends) if (b.From < keep && b.To > keep) keep = b.From - 4;
            int i = Find(keep);
            if (i > 0) pts.RemoveRange(0, i);
            for (int k = Bends.Count - 1; k >= 0; k--) if (Bends[k].To < First) Bends.RemoveAt(k);
        }
    }
}
