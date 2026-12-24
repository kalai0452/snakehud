// The movement: crawl, rest, turn round, dodge the cursor, slip over the top edge, come back, flick the tongue, sleep.
// Time is passed in (seconds), so the same code runs live and in the simulated dodge check.
using System;
using System.Collections.Generic;

namespace SnakeHud
{
    enum Mode { Crawl, Rest, Still, Sleep, Slide, Away, Return, Roam, Home, Alert, Flee, Exit }
    enum Way { Roam, Top, Still, Edge, Corner }   // the five ways to move, chosen by key or in the panel

    struct Cursor
    {
        public bool Present; public double X, Y;     // logical px from the monitor's top-left corner
        public Cursor(double x, double y) { Present = true; X = x; Y = y; }
    }

    // One cross-section of the body: centre, tangent towards the tail, head lift.
    struct Point { public double X, Y, Tx, Ty; }

    partial class Snake
    {
        public Body Body;
        public Track Track;
        public double D;                     // distance of the snout along the track
        public double Hidden;                // px slid up over the top edge
        public double Lift, Tongue;
        public double SleepX;
        public Mode Mode;
        public bool RestsAllowed = true;
        public double ScreenW;

        double hiddenTarget;
        bool asleep, falling;
        double slideTo, sleepTo;
        double lastTime = -1, nextCursor, lastThreat = -100, restAt, restEnd, flickAt, flickEnd = -1;
        int returnNeed;
        bool turnPlanned;
        double turnBendTo;
        Cursor cursor;
        readonly Random random;
        bool dirty = true;

        public Snake(Body body, double screenW, double now, int seed)
        {
            ScreenW = screenW;
            X1 = screenW; Y1 = 1000;
            random = new Random(seed);
            SleepX = screenW / 2;
            SetBody(body, now);
            double half = body.Length / 2;
            Track = new Track(screenW / 2 - half, -1, body.Length + screenW * 0.1);
            D = Track.Last;
            restAt = now + Rand(Cfg.RestEveryMin, Cfg.RestEveryMax);
            flickAt = now + Rand(Cfg.FlickMin, Cfg.FlickMax);
        }

        public void SetBody(Body body, double now)
        {
            bool first = Track == null, empty = body.Spans.Count == 0;
            Body = body;
            if (first) asleep = empty;
            else if (asleep && !empty) Wake();
            else
            {
                if (falling && !empty) hiddenTarget = 0;
                falling = empty && !asleep;                // it goes to the top edge first, then slips up and sleeps
            }
            Settle();
            Lift = !Out && Has(State.Needs) ? 1 : 0;
            dirty = true;
        }

        void Wake()
        {
            asleep = false; falling = false;
            if (WantsOut) { Emerge(); return; }
            // start again in the middle, coming in over the top edge
            Place(ScreenW / 2 - Body.Length / 2, -1);
            SleepX = ScreenW / 2;
            Hidden = Cfg.Height + Cfg.ShadowDrop + 4; hiddenTarget = 0;
            Mode = BaseMode();
        }

        // the bare snake has slipped over the edge: from now on only the sleeping head peeks out
        void FallAsleep()
        {
            double x, y;
            Track.At(D, out x, out y);
            SleepX = Math.Max(20, Math.Min(ScreenW - 20, x));
            asleep = true; falling = false;
            Mode = Mode.Sleep;
            Hidden = Cfg.SleepSnoutY + 14; hiddenTarget = 0;
            dirty = true;
        }

        // place the head at headX moving dir, on a fresh straight track (pictures and checks)
        public void Place(double headX, int dir)
        {
            Track = new Track(headX, dir, Body.Length + 80);
            D = Track.Last;
            turnPlanned = false;
            Out = false; Z = 1; Alpha = 1;
            dirty = true;
        }

        double Rand(double a, double b) { return a + random.NextDouble() * (b - a); }

        bool Has(State s)
        {
            foreach (Span p in Body.Spans) if (p.Band.State == s) return true;
            return false;
        }


        // new bands or a new setting: a dodge or a way back that is under way goes on, everything else follows the bands
        void Settle()
        {
            if (Track == null) { Mode = BaseMode(); return; }
            if (Mode == Mode.Slide || Mode == Mode.Away || Mode == Mode.Return) return;
            if (SettleOut()) return;
            Mode m = BaseMode();
            if (Mode == Mode.Rest && m == Mode.Crawl) return;
            if (m == Mode.Still && turnPlanned && Track != null && !Track.BendInBody(D, Body.Length)) { Track.Truncate(D); turnPlanned = false; }
            Mode = m;
        }

        Mode BaseMode()
        {
            if (Body.Spans.Count == 0) return asleep ? Mode.Sleep : Mode.Still;
            if (way == Way.Still || Has(State.Needs)) return Mode.Still;
            return Has(State.Working) || Has(State.Anti) ? Mode.Crawl : Mode.Still;
        }

        public bool Asleep { get { return asleep; } }
        public double VisibleLength { get { return Asleep ? Cfg.HeadLen + 4 : Body.Length; } }

        // ---- shape ----
        void Raw(double s, double d, out double x, out double y)
        {
            Track.At(d - s * Z, out x, out y);
        }

        public Point At(double s, double d, double sleepX)
        {
            Point p = new Point();
            if (Flex) return Shifted(ShapeAt(s), s);
            if (Asleep)
            {
                p.X = sleepX; p.Y = Cfg.SleepSnoutY - s; p.Tx = 0; p.Ty = -1;
                return p;
            }
            double x0, y0, x1, y1, x, y;
            Raw(s, d, out x, out y);
            Raw(s - 2, d, out x0, out y0);
            Raw(s + 2, d, out x1, out y1);
            double tx = x1 - x0, ty = y1 - y0, m = Math.Sqrt(tx * tx + ty * ty);
            if (m < 1e-6) { tx = 1; ty = 0; m = 1; }
            tx /= m; ty /= m;
            if (s < 27)
            {
                // the head stays rigid
                double hx, hy, ax, ay, bx, by;
                Raw(11, d, out hx, out hy);
                Raw(9, d, out ax, out ay);
                Raw(13, d, out bx, out by);
                double htx = bx - ax, hty = by - ay, hm = Math.Sqrt(htx * htx + hty * hty);
                if (hm < 1e-6) { htx = 1; hty = 0; hm = 1; }
                htx /= hm; hty /= hm;
                double a = Body.Smooth(s, 27, 13);
                // standing upright mid-turn the snout would poke over the screen edge: slide the head back inside
                double snout = hy - 11 * hty, push = Out ? 0 : snout < 4 ? 4 - snout : snout > Cfg.Height - 4 ? Cfg.Height - 4 - snout : 0;
                x = x * (1 - a) + (hx + (s - 11) * Z * htx) * a;
                y = y * (1 - a) + (hy + (s - 11) * Z * hty + push) * a;
                tx = tx * (1 - a) + htx * a; ty = ty * (1 - a) + hty * a;
                m = Math.Sqrt(tx * tx + ty * ty);
                if (m < 1e-6) { tx = htx; ty = hty; m = 1; }
                tx /= m; ty /= m;
            }
            if (look != 0 && s < 34)
            {
                double px, py;
                Raw(34, d, out px, out py);
                double turn = look * Body.Smooth(s, 34, 10), cos = Math.Cos(turn), sin = Math.Sin(turn), rx = x - px, ry = y - py, ox = tx;
                x = px + rx * cos - ry * sin; y = py + rx * sin + ry * cos;
                tx = ox * cos - ty * sin; ty = ox * sin + ty * cos;
            }
            if (recoil > 0 && s > 6 && s < 62)
            {
                double side = Cfg.RecoilWave * Z * recoil * Math.Sin((s - 6) / 56 * 2 * Math.PI) * Math.Sin((s - 6) / 56 * Math.PI);
                x -= ty * side; y += tx * side;
            }
            double tail = Body.Length - Cfg.TailLen;
            if (whip > 0 && s > tail)
            {
                double side = Cfg.WhipWave * Z * whip * Body.Smooth(s, tail, Body.Length) * Math.Sin((d - s * Z) / (14 * Z));
                x -= ty * side; y += tx * side;
            }
            p.X = x; p.Y = y; p.Tx = tx; p.Ty = ty;
            return Shifted(p, s);
        }

        // the oscillator chain's small sideways shift of the drawn body
        Point Shifted(Point p, double s)
        {
            if (!shifted || noShift || !Out) return p;
            double side = Along(shift, s) * Z;
            double bx = Along(bendX, s) * Z, by = Along(bendY, s) * Z;
            // the body's direction turns with what moves it, or the scales and names break at a bow
            double slope = (Along(shift, s + 6) - Along(shift, s - 6)) / 12;
            double tx = p.Tx - p.Ty * slope + (Along(bendX, s + 6) - Along(bendX, s - 6)) / 12;
            double ty = p.Ty + p.Tx * slope + (Along(bendY, s + 6) - Along(bendY, s - 6)) / 12, m = Math.Sqrt(tx * tx + ty * ty);
            p.X += bx - p.Ty * side; p.Y += by + p.Tx * side;
            if (m > 1e-6) { p.Tx = tx / m; p.Ty = ty / m; }
            return p;
        }

        public Point At(double s) { return At(s, D, SleepX); }

        // ---- cursor distances ----
        // distance from the cursor to the nearest visible part of the body (its edge, not its centre line)
        public double Distance(Cursor c, double d, double sleepX, double hidden)
        {
            if (!c.Present) return 1e9;
            double best = 1e9, len = VisibleLength;
            for (double s = 0; ; s += 4)
            {
                if (s > len) s = len;
                Point p = At(s, d, sleepX);
                double half = Body.Half(Math.Min(Math.Max(s, 0.5), Body.Length - 0.5)) * Z;
                double y = p.Y - hidden;
                if (y + half > 0 && p.X > -half && p.X < ScreenW + half && (!Out || y < Y1 + 60))
                {
                    double dx = c.X - p.X, dy = c.Y - y, dist = Math.Sqrt(dx * dx + dy * dy) - half;
                    if (dist < best) best = dist;
                }
                if (s >= len) break;
            }
            return best;
        }

        // no body part within 70 px (plus margin) of the cursor, and the whole body on the screen
        bool Clear(Cursor c, double d, double sleepX, double margin)
        {
            double len = VisibleLength, need = Cfg.DodgeDist + margin;
            for (double s = 0; ; s += 8)
            {
                if (s > len) s = len;
                Point p = At(s, d, sleepX);
                double half = Body.Half(Math.Min(Math.Max(s, 0.5), Body.Length - 0.5)) * Z;
                if (p.X < Cfg.EdgeMargin || p.X > ScreenW - Cfg.EdgeMargin) return false;
                if (Out && (p.X < X0 + half || p.X > X1 - half || p.Y > Y1 - half || (p.Y < Y0 + half && !emerging))) return false;
                double dx = c.X - p.X, dy = c.Y - p.Y;
                if (Math.Sqrt(dx * dx + dy * dy) - half < need) return false;
                if (s >= len) break;
            }
            return true;
        }

        public void Extent(out double minX, out double maxX)
        {
            double minY, maxY;
            Bounds(out minX, out maxX, out minY, out maxY);
        }

        // of the centre line
        public void Bounds(out double minX, out double maxX, out double minY, out double maxY)
        {
            minX = minY = 1e9; maxX = maxY = -1e9;
            double len = VisibleLength;
            for (double s = 0; ; s += 6)
            {
                if (s > len) s = len;
                Point p = At(s);
                if (p.X < minX) minX = p.X;
                if (p.X > maxX) maxX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Y > maxY) maxY = p.Y;
                if (s >= len) break;
            }
        }

        // ---- dodge ----
        // Slide the way the head points if that gets clear without passing under the cursor, else back along the
        // track; if neither side has room, slip up over the screen edge.
        void Dodge(Cursor c)
        {
            if (Mode == Mode.Slide && Clear(c, Asleep ? D : slideTo, Asleep ? sleepTo : SleepX, Cfg.DodgeMargin)) return;
            if (!Asleep)
            {
                // a turn that is planned but not reached is dropped: the snake slides straight
                double keep = D;
                foreach (Track.Bend b in Track.Bends) if (D >= b.From - 1 && D < b.To) keep = b.To + 30;
                Track.Truncate(keep);
                turnPlanned = false;
            }
            Point head = At(0);
            int dir = Asleep ? (c.X > SleepX ? -1 : 1) : Track.Direction(D);
            bool cursorAhead = !Asleep && (c.X - head.X) * dir > 0;
            double max = VisibleLength + 2 * (Cfg.DodgeDist + Cfg.DodgeGoal) + 60;
            for (int pass = 0; pass < 2; pass++)
            {
                double margin = pass == 0 ? Cfg.DodgeGoal : Cfg.DodgeMargin;      // little room: settle for less
                for (int attempt = 0; attempt < (Asleep ? 2 : cursorAhead ? 0 : 1); attempt++)
                {
                    // a snake only goes head first; only the sleeping head may move either way
                    int way = !Asleep || (attempt == 0) != cursorAhead ? 1 : -1;
                    for (double shift = 4; shift <= max; shift += 4)
                    {
                        double d = D + (Asleep ? 0 : way * shift);
                        double x = SleepX + (Asleep ? way * dir * shift : 0);
                        if (!Clear(c, d, x, margin)) continue;
                        slideTo = d; sleepTo = x;
                        Mode = Mode.Slide; hiddenTarget = 0;
                        return;
                    }
                }
            }
            if (!Asleep) { OverTheTop(); return; }
            hiddenTarget = Cfg.Height + Cfg.ShadowDrop + 4;
            Mode = Mode.Away;
        }

        // ---- one step ----
        public double NextCursorTime { get { return nextCursor; } }

        public bool Animating
        {
            get
            {
                if (Mode == Mode.Slide || Math.Abs(Hidden - hiddenTarget) > 0.01 || Alpha != alphaTarget) return true;
                return !Out && (Mode == Mode.Return || (Moving && Track.BendInBody(D, Body.Length)));
            }
        }

        // a snake that must lie still first finishes the turn it is in, so its names are readable
        bool Moving { get { return Mode == Mode.Crawl || Mode == Mode.Return || (Mode == Mode.Still && !Asleep && Track.BendInBody(D, Body.Length)); } }
        bool Flicking(double now) { return now < flickEnd; }

        // how long until the next picture is needed, seconds (huge = nothing is moving)
        public double FrameInterval(double now)
        {
            if (Animating || Mode == Mode.Flee || Mode == Mode.Exit) return 1.0 / Cfg.FastFps;
            if (Out && Nat)
                return Mode == Mode.Away ? 1e9 : dirty || moving || Flicking(now) || Mode == Mode.Alert || Mode == Mode.Home || TagsMoving || Z != TargetZ || Alpha != alphaTarget
                    || (coilK > 0 && coilK < 1) ? 1.0 / Cfg.RoamFps : 1e9;
            if (Out && (speed > 0 || Mode == Mode.Roam || Mode == Mode.Home || Mode == Mode.Alert || Z != TargetZ)) return 1.0 / Cfg.RoamFps;
            if (Mode == Mode.Crawl || Flicking(now)) return 1.0 / Cfg.CrawlFps;
            return 1e9;
        }

        // the next moment something happens by itself
        public double NextEvent(double now)
        {
            double t = nextCursor;
            if (!Asleep && Hidden < 1) t = Math.Min(t, Flicking(now) ? flickEnd : flickAt);
            if (Mode == Mode.Rest) t = Math.Min(t, restEnd);
            if (Mode == Mode.Away) t = Math.Min(t, lastThreat + Cfg.ReturnAfter);
            if (Mode == Mode.Flee || Mode == Mode.Exit) t = Math.Min(t, now + 1.0 / Cfg.FastFps);
            if (Out && Nat && Mode != Mode.Away) t = Math.Min(t, now + (FrameInterval(now) < 1e8 ? 1.0 / Cfg.RoamFps : 0.1));
            if (Out && !Nat && (Mode == Mode.Roam || Mode == Mode.Home || Mode == Mode.Alert || speed > 0 || Z != TargetZ || Alpha != alphaTarget)) t = Math.Min(t, now + 1.0 / Cfg.RoamFps);
            return t;
        }

        public bool Dirty { get { return dirty; } }
        public void Drawn() { dirty = false; }

        public delegate Cursor CursorSource(double now);

        public void Update(double now, CursorSource source)
        {
            double dt = lastTime < 0 ? 0 : Math.Max(0, Math.Min(0.25, now - lastTime));
            lastTime = now;
            bool polled = false;
            if (now >= nextCursor - 0.001)
            {
                cursor = source(now);
                polled = true;
                bool close = cursor.Present && (Out ? Distance(cursor, D, SleepX, Hidden) < 2 * Cfg.CursorNearTop : cursor.Y < Cfg.CursorNearTop);
                nextCursor = now + (close ? Cfg.CursorFast : Cfg.CursorSlow);
            }

            // tongue
            double tongue = 0;
            if (Nat) tongue = Asleep ? 0 : NatTongue(now);
            else
            {
                if (!Asleep && now >= flickAt) { flickEnd = now + Cfg.FlickSeconds; flickAt = now + Rand(Cfg.FlickMin, Cfg.FlickMax);
                    // hesitating: it tastes the air again, sometimes twice running
                    if (Fly != null && (Mode == Mode.Rest || Mode == Mode.Alert)) flickAt = flickEnd + (random.NextDouble() < 0.5 ? 0.12 : Rand(0.6, 1.6));
                }
                tongue = Flicking(now) ? Math.Sin(Math.PI * (1 - (flickEnd - now) / Cfg.FlickSeconds)) : 0;
            }
            if (tongue != Tongue) { Tongue = tongue; dirty = true; }

            if (Out) MoveOut(now, dt); else Move(now, dt);

            CpgStep(now, dt);

            // cursor
            if (Out)
            {
                CursorOut(now, polled);
                if (Out && Nat && Mode != Mode.Away) { NatShape(now, dt); LayTags(dt); }
            }
            else if (cursor.Present)
            {
                double near = Distance(cursor, D, SleepX, Hidden);
                if (near < Cfg.DodgeDist) { lastThreat = now; Dodge(cursor); }
                else if (polled && (Mode == Mode.Away || Mode == Mode.Slide))
                {
                    // "gone" = away from where the snake is and from where it would come back to
                    double reach = Cfg.DodgeDist + Cfg.DodgeMargin;
                    double span = VisibleLength / 2 + reach;
                    bool nearHome = cursor.Y < Cfg.Height + reach && Math.Abs(cursor.X - ScreenW / 2) < span;
                    if (nearHome || Distance(cursor, D, SleepX, 0) < reach) lastThreat = now;
                }
            }

            if (!Out && Mode == Mode.Away && now - lastThreat >= Cfg.ReturnAfter)
            {
                hiddenTarget = 0;
                Mode = Mode.Return;
                returnNeed = 0;
            }

            double lift = !Out && Has(State.Needs) ? 1 : 0;
            if (Lift != lift) { Lift = lift; dirty = true; }
            if (falling && !Out && Mode != Mode.Slide && Mode != Mode.Away && Mode != Mode.Return)
            {
                hiddenTarget = Cfg.Height + Cfg.ShadowDrop + 4;          // slip up, then only the head comes back
                if (Hidden >= hiddenTarget) FallAsleep();
            }

            // slip over the edge and back
            if (Hidden != hiddenTarget)
            {
                double step = (Cfg.Height + Cfg.ShadowDrop + 4) / Cfg.HideSeconds * Math.Max(dt, 1.0 / Cfg.FastFps);
                Hidden = hiddenTarget > Hidden ? Math.Min(hiddenTarget, Hidden + step) : Math.Max(hiddenTarget, Hidden - step);
                dirty = true;
            }
        }

        // fast at first, gentle at the end; the target may move under it without the slide starting over
        static double Approach(double at, double target, double dt)
        {
            double gap = target - at, step = Math.Max(Math.Abs(gap) / Cfg.SlideTau, Cfg.SlideMinSpeed) * dt;
            return step >= Math.Abs(gap) ? target : at + Math.Sign(gap) * step;
        }

        void Move(double now, double dt)
        {
            if (falling) return;
            if (Mode == Mode.Slide)
            {
                D = Approach(D, slideTo, dt);
                SleepX = Approach(SleepX, sleepTo, dt);
                dirty = true;
                if (D == slideTo && SleepX == sleepTo) Mode = Mode.Away;
                return;
            }
            if (Mode == Mode.Rest)
            {
                if (now >= restEnd) { Mode = Mode.Crawl; restAt = now + Rand(Cfg.RestEveryMin, Cfg.RestEveryMax); }
                return;
            }
            if (Mode == Mode.Return && Asleep)
            {
                double step = Cfg.ReturnSpeed * dt, left = ScreenW / 2 - SleepX;
                SleepX += Math.Max(-step, Math.Min(step, left));
                dirty = true;
                if (Math.Abs(ScreenW / 2 - SleepX) < 0.5) Mode = Mode.Sleep;
                return;
            }
            if (!Moving) return;

            bool bend = Track.BendInBody(D, Body.Length);
            double speed = bend ? Cfg.TurnSpeed : Cfg.CrawlSpeed;
            if (Mode == Mode.Return) speed = bend ? Cfg.TurnSpeed : Cfg.ReturnSpeed;
            D += speed * dt;
            dirty = dirty || dt > 0;
            int dir = Track.Direction(D);
            double hx, hy;
            Track.At(D, out hx, out hy);
            if (turnPlanned && D > turnBendTo) turnPlanned = false;

            if (Mode == Mode.Return)
            {
                double minX, maxX;
                Extent(out minX, out maxX);
                double offset = ScreenW / 2 - (minX + maxX) / 2;
                if (returnNeed == 0)
                {
                    returnNeed = offset >= 0 ? 1 : -1;
                    if (Math.Abs(offset) < 30) offset = 0;
                    else if (dir != returnNeed) PlanTurn(hx, dir, hx + dir * 78);
                }
                if ((offset * returnNeed <= 0 || Math.Abs(offset) < 30) && !Track.BendInBody(D, Body.Length))
                {
                    Mode = BaseMode();
                    restAt = now + Rand(Cfg.RestEveryMin, Cfg.RestEveryMax);
                    SettleOut();
                    return;
                }
            }

            // turn round at the ends of the middle stretch
            double turnX = dir < 0 ? ScreenW * Cfg.MiddleFrom : ScreenW * Cfg.MiddleTo;
            if (Mode != Mode.Still && !turnPlanned && (turnX - hx) * dir <= 80) PlanTurn(hx, dir, (turnX - hx) * dir < 0 ? hx + dir * 78 : turnX);

            if (Mode == Mode.Crawl && RestsAllowed && !bend && !turnPlanned && now >= restAt)
            {
                Mode = Mode.Rest;
                restEnd = now + Rand(Cfg.RestMin, Cfg.RestMax);
            }
            Track.Prune(D, Body.Length * Cfg.Biggest);
        }

        void PlanTurn(double hx, int dir, double turnX)
        {
            if (turnPlanned || Track.BendInBody(D, 1)) return;
            double edge = dir < 0 ? Cfg.TurnRadius + 10 : ScreenW - Cfg.TurnRadius - 10;
            if ((turnX - edge) * dir > 0) turnX = edge;
            Track.AppendTurn(D, turnX);
            turnBendTo = Track.Bends[Track.Bends.Count - 1].To;
            turnPlanned = true;
        }
    }
}
