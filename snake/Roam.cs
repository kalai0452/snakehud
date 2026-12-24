// Roaming over the whole work area. The head steers a smooth random path and the body follows it (the same Track as
// on the top edge, only free-form). "Out" = on such a path; on the top edge the code in Snake.cs runs as before.
// Positions are logical px of the monitor; Z is the snake's size (1 on the top edge), body distances are times Z.
using System;
using System.Collections.Generic;

namespace SnakeHud
{
    partial class Snake
    {
        public bool Out;
        public double Alpha = 1;                        // faded out when there is no way past the mouse
        public double Z = 1;                            // size now
        public double X0, Y0, X1, Y1;                   // work area of the monitor
        double size = Cfg.Sizes[Cfg.SizeDefault];
        Way way = Way.Top;
        double alphaTarget = 1, speed, heading, goal, pitch, nextPitch, planAt, homeFrom;
        int homeStage;                                  // 0 up to the top, 1 turning level, 2 along the top edge
        bool turning, emerging;
        Mode resume = Mode.Roam;

        public Way Way
        {
            get { return way; }
            set
            {
                if (way == value) return;
                way = value;
                Uncoil();
                if (Out && Mode == Mode.Rest) { Mode = resume = Mode.Roam; restAt = 0; }
                Settle(); dirty = true;
            }
        }
        public double Size { get { return size; } set { size = value; dirty = true; } }
        // the mouse
        enum Flight { Glide, Bolt }
        Flight flight;
        double look, lookAim, recoil, whip;
        double mouseVx, mouseVy, mouseX, mouseY, mouseAt = -10, mouseMoved = -10;
        bool hadMouse;
        double alertSince, calmSince = -1, waryUntil, boltAt = -10, boltSpeed, boltDecel, replanAt;
        double exitX, exitY;                            // where it left the screen
        bool tooNear, hunted;                           // the mouse is inside 70 px / still coming, right now
        public int Exits, Startles, Strays;             // counted for the checks
        double goneAt = -1;

        public bool WantsOut
        {
            get
            {
                if (Curling) return !asleep && (Out || Body.Spans.Count > 0);                   // out to its corner; a sleeping one stays asleep
                // with the spinal brain a session that needs you keeps it out and alert, not up on the top edge
                return Roaming && (Cpg != null && Has(State.Needs) || !Has(State.Needs) && (Has(State.Working) || Has(State.Anti)));
            }
        }
        double TargetZ { get { return !Out ? 1 : Mode == Mode.Home || (resume == Mode.Home && Mode != Mode.Away) ? 1 : Mode == Mode.Exit || Mode == Mode.Away ? Z : size; } }
        public bool GoingHome { get { return Out && Mode == Mode.Home; } }

        // what the snake should be doing, when roaming is in play; false = the top-edge rules apply
        bool SettleOut()
        {
            if (asleep) return false;
            if (Mode == Mode.Flee || Mode == Mode.Exit || Mode == Mode.Alert) return true;       // the mouse comes first
            if (WantsOut)
            {
                if (Out && Mode == Mode.Rest && coilStage == 2 && !Curling) { Uncoil(); Mode = resume = Mode.Roam; restAt = 0; }    // work again
                if (!Out) Leave();
                else if (Mode == Mode.Still || Mode == Mode.Home) Resume();
                return true;
            }
            if (!Out) return false;
            if (LiesDown && AllIn()) { Mode = Mode.Still; resume = Mode.Still; }     // lies where it is
            else if (LiesDown) { if (Mode == Mode.Still || Mode == Mode.Home) Resume(); }                 // first comes in with all of its length
            else if (Mode != Mode.Home) GoHome();
            return true;
        }

        bool LiesDown { get { return Roaming && !WantsOut && !Has(State.Needs) && Has(State.Done); } }

        bool AllIn()
        {
            if (emerging) return false;
            for (double s = 0; s <= Body.Length; s += Body.Length / 8)
            {
                Point p = At(s);
                if (p.X < X0 || p.X > X1 || p.Y < Y0 || p.Y > Y1) return false;
            }
            return true;
        }

        // take the level direction the head has and set off
        void Leave()
        {
            Uncoil();
            Track.Truncate(D);
            Track.Bends.Clear();
            turnPlanned = false;
            heading = Track.Direction(D) > 0 ? 0 : Math.PI;
            Track.Free = true;
            ResetShape();
            Out = true; emerging = true; Hidden = 0; hiddenTarget = 0;
            goal = heading; turning = false;
            pitch = Cfg.RoamPitch; nextPitch = -1;
            Mode = resume = Mode.Roam;
        }

        // out of the sleeping head: the body comes down over the top edge and curves to level
        void Emerge()
        {
            double length = Body.Length * Cfg.Biggest + 80;
            Track = Track.Straight(SleepX, Cfg.SleepSnoutY, Math.PI / 2, length);
            D = Track.Last;
            ResetShape();
            Out = true; emerging = true; Z = 1; Alpha = 1; alphaTarget = 1; Hidden = 0; hiddenTarget = 0; turnPlanned = false;
            heading = Math.PI / 2;
            goal = SleepX < ScreenW / 2 ? 0 : Math.PI;
            turning = true;
            pitch = 0; nextPitch = -1;
            Mode = resume = Mode.Roam;
        }

        void Resume()
        {
            double x0, y0, x1, y1;
            Track.At(D - 3, out x0, out y0);
            Track.At(D, out x1, out y1);
            heading = Math.Atan2(y1 - y0, x1 - x0) - WaveNow;
            Track.Truncate(D);
            Track.Free = true;
            goal = heading; turning = false; planAt = 0;
            if (WantsOut || LiesDown) { Mode = resume = Mode.Roam; restAt = 0; }
            else GoHome();
        }

        void GoHome()
        {
            Uncoil();
            Track.Truncate(D);
            Track.Free = true;
            homeStage = 0;
            Mode = resume = Mode.Home;
            double x, y;
            Track.At(D, out x, out y);
            goal = Near(-Math.PI / 2, heading);
            turning = true;
            if (y <= Cfg.CentreY + Cfg.RoamRadius) LevelHome(x);
        }

        void LevelHome(double x)
        {
            int dir = x < ScreenW / 2 ? 1 : -1;
            if (homeStage == 0 && Math.Abs(Math.Cos(heading)) > 0.5)
            {
                int on = Math.Cos(heading) > 0 ? 1 : -1;
                if ((on > 0 ? X1 - x : x - X0) > Body.Length + 60 + 2 * Cfg.RoamRadius) dir = on;
            }
            goal = Near(dir > 0 ? 0 : Math.PI, heading);
            homeStage = 1;
            turning = true;
        }

        // the same direction as "angle", within half a turn of "of"
        static double Near(double angle, double of) { return angle + 2 * Math.PI * Math.Round((of - angle) / (2 * Math.PI)); }

        static double Limit(double v, double by) { return v > by ? by : v < -by ? -by : v; }

        // one 2 px step of new path
        bool Grow(Track t, ref double a, double to, double radius, double wiggle)
        {
            double was = a;
            a += Limit(to - a, 2 / radius);
            if (Nat || Smooth) wiggle = 0;
            double w = a + wiggle * Math.Cos(2 * Math.PI * t.Last / (Cfg.WaveLen * Z));
            if (Cpg != null && wiggle != 0 && t == Track) w = CpgWave(t, a, t.Last);
            if (Fly != null && wiggle != 0 && t == Track)
            {
                Fly.Gait.Travel(2, Cfg.WaveLen * Z);
                double ex_, ey_, open = 110 * Z;
                t.End(out ex_, out ey_);
                // near an edge the usual even curve stays: an uneven one can carry the head over it
                if (ex_ > X0 + open && ex_ < X1 - open && ey_ > Y0 + open && ey_ < Y1 - open)
                    w = a + wiggle * Math.Max(-1.1, Math.Min(1.1, Fly.Gait.Out));
            }
            double x, y;
            t.End(out x, out y);
            x += 2 * Math.Cos(w);
            y += 2 * Math.Sin(w);
            // the planner keeps far inside; this is the last word: a step that would leave is bent back to the inside
            double m = 4 + (Nat && Mode != Mode.Home ? 0.8 * Cfg.NaturalMargin : Cfg.BodyHalf + Cfg.FatExtra) * Z;
            double dx = Math.Cos(w), dy = Math.Sin(w), slip = Mode == Mode.Flee ? 0 : -0.35;                 // coming in: over the edge, but not outwards
            // the steeper it runs at an edge, the earlier it must begin to turn
            double r = Nat ? 0 : radius * 0.4, ex = m + r * (1 - Math.Abs(dy)), ey = m + r * (1 - Math.Abs(dx));
            double left = dx < 0 ? ex : m, right = dx > 0 ? ex : m, up = dy < 0 ? ey : m, down = dy > 0 ? ey : m;
            bool inside = Mode == Mode.Exit || Crossing || ((x >= X0 + left || (emerging && dx >= slip)) && (x <= X1 - right || (emerging && -dx >= slip))
                && (y <= Y1 - down || (emerging && -dy >= slip)) && (y >= Y0 + up || (emerging && dy >= slip)));
            if (!inside)
            {
                double ox, oy;
                t.End(out ox, out oy);
                a = was + Limit(TurnIn(ox, oy, was, m + radius), 2 / (radius * (Nat ? 0.6 : 0.4)));
                x = ox + 2 * Math.Cos(a); y = oy + 2 * Math.Sin(a);
            }
            t.Add(x, y);
            return inside;
        }

        // How far to turn, from heading a, to get back inside. It goes on the way it has begun to turn; only when it faces
        // the edge squarely does it take the side with more room.
        double TurnIn(double x, double y, double a, double deep)
        {
            double dx = Between(x, X0 + deep, X1 - deep) - x, dy = Between(y, Y0 + deep, Y1 - deep) - y;
            double back = Math.Atan2(dy, dx), turn = Near(back, a) - a;
            if (Math.Abs(turn) < 2.9) return turn;
            double room = -Math.Sin(back) * ((X0 + X1) / 2 - x) + Math.Cos(back) * ((Y0 + Y1) / 2 - y);
            return (Near(back + (room > 0 ? 1 : -1) * Math.PI / 2, a) - a) * 2;
        }

        static double Between(double v, double lo, double hi) { return lo > hi ? (lo + hi) / 2 : v < lo ? lo : v > hi ? hi : v; }

        // keep a little path ready in front of the head
        void Ahead(double now)
        {
            while (Track.Last < D + (Nat ? 16 + Cfg.NaturalAhead * Z : 16))
            {
                if (Mode == Mode.Home)
                {
                    double x, y;
                    Track.End(out x, out y);
                    if (homeStage == 0 && y <= Math.Max(Y0, Cfg.CentreY) + Cfg.RoamRadius && y > -200) LevelHome(x);
                    if (homeStage == 1 && Math.Abs(goal - heading) < 0.02) { Track.Free = false; homeStage = 2; homeFrom = Track.Last; }
                    if (homeStage == 2) { double px, py; Track.At(D + 16, out px, out py); return; }      // the top-edge wave
                    Grow(Track, ref heading, goal, Nat ? Cfg.NaturalRadius : Cfg.RoamRadius, 0);
                    continue;
                }
                if (Mode == Mode.Exit) { Grow(Track, ref heading, goal, Cfg.ExitRadius * (Out && Z > 1 ? Z : 1), 0); continue; }
                if (Mode == Mode.Flee)
                {
                    double weave = flight == Flight.Bolt && Track.Last - boltPath > 200 * Z ? Cfg.Weave * Math.Sin(2 * Math.PI * Track.Last / (Cfg.WeaveLength * Z)) : 0;
                    double radius = (Nat ? fleeRadius : flight == Flight.Bolt ? Cfg.BoltRadius : Cfg.GlideRadius) * Z;
                    if (Nat) weave = 0;
                    if (!emerging && Track.Last >= wallAt)                     // a wall coming up: choose again, however fast
                    {
                        wallAt = Track.Last + 24;
                        if (!Room(goal, radius, 150 + 40 * Z)) Away(now, false);
                        if (Mode != Mode.Flee) continue;
                    }
                    Grow(Track, ref heading, goal + weave, radius, 0);
                    continue;
                }
                if (Curling && Mode != Mode.Home && !emerging && !Crossing)
                {
                    if (!CoilGrow()) return;
                    continue;
                }
                if (way == Way.Edge && !Curling && !emerging && !Crossing) { goal = EdgeGoal(); turning = false; Grow(Track, ref heading, goal, Radius * Z, Cpg == null ? 0 : Cfg.RoamWiggle); continue; }     // classic keeps to the edge
                if (turning && Math.Abs(goal - heading) < 0.02) turning = false;
                if (!Crossing && !turning && Track.Last >= planAt) TryCross(now);
                if (!Crossing && !turning && Track.Last >= planAt) { Plan(now); planAt = Track.Last + 20; }
                Grow(Track, ref heading, goal, Radius * Z, turning ? Cfg.RoamWiggle * 0.3 : Cfg.RoamWiggle);
            }
        }

        // Try a few ways on (level-ish, up, down, U-turn either way) and take the one that stays inside, clear of its own
        // body and of the mouse, and is nearest to what it fancies.
        void Plan(double now)
        {
            if (now >= nextPitch)
            {
                // head for some height of the screen, so that in time it gets everywhere
                double hx, hy;
                Track.End(out hx, out hy);
                if (nextPitch >= 0) pitch = Limit((Rand(Y0 + 40, Y1 - 40) - hy) / 500, Cfg.RoamPitch);
                nextPitch = now + Rand(4, 9);
            }
            double radius = Radius * Z, len = Body.Length * Z;
            int dir = Math.Cos(heading) >= 0 ? 1 : -1;
            double level = Near(dir > 0 ? 0 : Math.PI, heading);
            List<double> bx = new List<double>(), by = new List<double>(), bd = new List<double>();
            for (double d = Math.Max(Track.First, Track.Last - len); d <= Track.Last; d += 14)
            {
                double x, y;
                Track.At(d, out x, out y);
                bx.Add(x); by.Add(y); bd.Add(d);
            }
            double margin = Cfg.RoamMargin + (Nat ? Cfg.NaturalMargin : Cfg.BodyHalf + Cfg.FatExtra) * Z;
            if (Cpg != null)
            {
                margin = Math.Max(margin, Math.Min(0.25 * len, Math.Min(Y1 - Y0, X1 - X0) / 5));
                if (Has(State.Needs))
                {
                    double hx2, hy2;
                    Track.End(out hx2, out hy2);
                    pitch = Limit(((Y0 + Y1) / 2 - hy2) / 300, Cfg.RoamPitch);
                }
            }
            double best = 1e18, chosen = level;
            bool uturn = false;
            for (int c = 0; c < 9; c++)
            {
                double to, cost, far;
                if (c < 7) { double p = c == 0 ? pitch : (c - 4) * Cfg.RoamPitch / 2; to = level + dir * p; cost = Math.Abs(p - (Fly == null ? pitch : Limit(pitch + Fly.Steer * Cfg.RoamPitch, Cfg.RoamPitch))) * 60; far = radius + margin + 50; }
                else { to = level + (c == 7 ? dir : -dir) * Math.PI; cost = 500; far = Math.PI * radius + 40; }
                double a = heading, x, y;
                Track.End(out x, out y);
                for (double s = 8; s <= far; s += 8)
                {
                    a += Limit(to - a, 8 / radius);
                    x += 8 * Math.Cos(a); y += 8 * Math.Sin(a);
                    double soon = 1.5 - s / far;
                    double outside = Math.Max(0, X0 + margin - x) + Math.Max(0, x - (X1 - margin)) + Math.Max(0, y - (Y1 - margin));
                    if (!emerging || Math.Sin(a) < 0) outside += Math.Max(0, Y0 + margin - y);
                    if (outside > 0) cost += (400 + outside * 40) * soon;
                    double here = Track.Last + s;
                    for (int i = 0; i < bx.Count; i++)
                        if (bd[i] < here - 90 * Z && bd[i] > here - len && (bx[i] - x) * (bx[i] - x) + (by[i] - y) * (by[i] - y) < 484 * Z * Z) { cost += 200 * soon; break; }
                    if (cursor.Present)
                    {
                        double near = Math.Sqrt((cursor.X - x) * (cursor.X - x) + (cursor.Y - y) * (cursor.Y - y));
                        double want = Cfg.DodgeDist + Cfg.DodgeGoal + Cfg.BodyHalf * Z;
                        if (near < want) cost += (want - near) * 15 * soon;
                    }
                }
                if (cost < best) { best = cost; chosen = to; uturn = c >= 7; }
            }
            goal = chosen;
            turning = uturn;
            if (uturn) pitch = 0;                               // come back on its own lane for a while
            if (uturn) nextPitch = now + len / Cfg.RoamSpeed;
        }

        double Radius { get { return Nat ? Cfg.NaturalRadius : Cfg.RoamRadius; } }

        // speeds grow with the snake
        double Scale { get { return (Z > 1 ? Z : 1) / Cfg.Sizes[Cfg.SizeDefault]; } }

        // a big snake is allowed longer to get clear, rather than looking like a blur
        double Peak { get { return Cfg.BoltPeak * Math.Sqrt(Math.Max(1, Scale)); } }

        void Ease(double want, double by) { speed = speed < want ? Math.Min(want, speed + by) : Math.Max(want, speed - by); }

        void MoveOut(double now, double dt)
        {
            CrossStep(dt);
            double z = TargetZ;
            if (Z != z) { Z = Z < z ? Math.Min(z, Z + Cfg.GrowPerSecond * dt) : Math.Max(z, Z - Cfg.GrowPerSecond * dt); dirty = true; }
            if (Alpha != alphaTarget)
            {
                double step = Math.Max(dt, 1.0 / Cfg.FastFps) / Cfg.FadeSeconds;
                Alpha = Alpha < alphaTarget ? Math.Min(alphaTarget, Alpha + step) : Math.Max(alphaTarget, Alpha - step);
                dirty = true;
            }
            if (Nat)
            {
                NatMove(now, dt);
                AfterMove(now);
                return;
            }
            // head, neck and tail ease towards what the moment asks for
            double aim = Mode == Mode.Alert ? lookAim : 0;
            // while it waits it looks about, at two uneven paces
            if (Fly != null && (Mode == Mode.Rest || Mode == Mode.Alert) && ClearOfEdges()) { aim += 0.3 * Math.Sin(1.7 * now) * Math.Sin(0.6 * now); dirty = true; }
            if (look != aim) { double turn = (Fly == null || Mode == Mode.Alert || Mode == Mode.Flee ? 4 : 0.6) * dt;    // unhurried when only looking about
                look = look < aim ? Math.Min(aim, look + turn) : Math.Max(aim, look - turn); dirty = true; }
            double since = now - boltAt;
            double s = since < Cfg.RecoilSeconds ? Body.Smooth(since, 0, Cfg.RecoilSeconds * 0.8) : 1 - Body.Smooth(since, Cfg.RecoilSeconds, Cfg.RecoilSeconds + 0.14);
            if (recoil != s) { recoil = s; dirty = true; }
            double w = Mode == Mode.Flee || Mode == Mode.Exit ? Body.Smooth(speed, 120, 700) : 0;
            if (whip != w) { whip = whip < w ? Math.Min(w, whip + 8 * dt) : Math.Max(w, whip - 3 * dt); dirty = true; }
            if (Mode == Mode.Away) return;

            if (Mode == Mode.Roam && !Curling && way != Way.Edge && RestsAllowed && !turning && !emerging && now >= waryUntil)
            {
                if (restAt <= 0) restAt = now + Rand(Cfg.RestEveryMin, Cfg.RestEveryMax);
                else if (now >= restAt) { Mode = resume = Mode.Rest; restEnd = now + Rand(Cfg.RestMin, Cfg.RestMax); }
            }
            else if (Mode == Mode.Rest && now >= restEnd) { Mode = resume = Mode.Roam; restAt = 0; }

            double accel = Cfg.RoamAccel * dt;
            if (Mode == Mode.Flee && flight == Flight.Bolt)
            {
                if (since < Cfg.RecoilSeconds) speed = 0;                               // the draw-back: the head holds still
                else
                {
                    boltSpeed = Math.Max(0, boltSpeed - boltDecel * dt);                // the burst eases out
                    // hunted: keep running; left alone: slow down soon after the burst
                    double chase = (hunted || calmSince < 0 || now - calmSince < 0.7 ? Math.Min(Cfg.FleeMax, Math.Max(Cfg.FleeSpeed, 1.25 * Math.Sqrt(mouseVx * mouseVx + mouseVy * mouseVy))) : 1.5 * Cfg.GlideSpeed) * Scale;
                    speed = Math.Max(boltSpeed, speed > chase ? Math.Max(chase, speed - 4000 * dt) : Math.Min(chase, speed + 3000 * dt));
                    if (tooNear) speed = Math.Max(speed, 0.7 * Peak);     // not clear yet: keep going hard
                }
            }
            else if (Mode == Mode.Flee) Ease(Cfg.GlideSpeed * Scale, accel * 4);
            else if (Mode == Mode.Exit) { if (since >= Cfg.RecoilSeconds) Ease(Math.Max(speed, Peak), 30000 * dt); else speed = 0; }
            else if (Mode == Mode.Alert) Ease(0, accel * 5);
            else if (Mode == Mode.Home) Ease(Cfg.HurrySpeed, accel * 3);
            else if (Mode == Mode.Roam && Curling) Ease(coilStage == 0 ? Cfg.HurrySpeed : Cfg.CpgWindSpeed * Scale, accel * 3);
            else if (Mode == Mode.Roam) Ease(Cfg.RoamSpeed * Scale * CpgPace * (now < waryUntil ? Cfg.WarySpeed : 1), speed > Cfg.HurrySpeed ? accel * 8 : accel);
            else Ease(0, accel);

            if (speed <= 0) return;
            if (coilStage == 2 && D + speed * dt >= coilEnd)                     // wound up: it lies there
            {
                D = coilEnd; speed = 0; Mode = resume = Mode.Rest; restEnd = 1e12; dirty = true;
                return;
            }
            // creeping in surges, with the rhythm (never while fleeing or going home)
            D += speed * dt * (Fly != null && Mode == Mode.Roam ? 0.8 + 0.3 * Math.Min(1, Math.Abs(Fly.Gait.Out)) : 1);
            if (Mode == Mode.Roam || Mode == Mode.Home || Mode == Mode.Flee || Mode == Mode.Exit) Ahead(now);
            else if (D > Track.Last - 1) Ahead(now);                                    // coasting to a stop, still head first
            dirty = dirty || dt > 0;
            AfterMove(now);
        }

        void AfterMove(double now)
        {
            double hx, hy;
            Track.At(D, out hx, out hy);
            double inset = 6 + (Cfg.BodyHalf + Cfg.FatExtra) * Z;                      // once inside, the edges hold again
            if (emerging && !Crossing && Mode != Mode.Exit && hx > X0 + inset && hx < X1 - inset && hy > Y0 + inset && hy < Y1 - inset) emerging = false;
            if (Mode == Mode.Exit && Gone()) { Mode = Mode.Away; speed = 0; look = 0; whip = 0; lastThreat = now; }
            if (Mode == Mode.Roam && LiesDown && AllIn()) SettleOut();
            // whatever took it out of sight: it does not stay there
            if (Mode == Mode.Exit || Mode == Mode.Away || !Gone()) goneAt = -1;
            else if (goneAt < 0) goneAt = now;
            else if (now - goneAt > Cfg.ComeBackAfter) { goneAt = -1; Strays++; Mode = Mode.Away; speed = 0; look = 0; whip = 0; lastThreat = now - Cfg.ComeBackAfter; }
            if (Mode == Mode.Home && homeStage == 2 && D - homeFrom >= Body.Length * Z + 60 && Z <= 1.001) Arrive(now);
            Track.Prune(D, Body.Length * Cfg.Biggest);
        }

        // nothing of it is left on the screen
        bool Gone()
        {
            double a, b, c, d;
            Bounds(out a, out b, out c, out d);
            double m = (Cfg.BodyHalf + Cfg.FatExtra + 6) * Z;
            return b < -m || a > ScreenW + m || d < -m || c > Y1 + 60 + m;
        }

        bool ClearOfEdges()
        {
            Point h = At(0);
            double m = 60 * Z;
            return h.X > X0 + m && h.X < X1 - m && h.Y > Y0 + m && h.Y < Y1 - m;
        }

        // the whole body is on the top edge: from here the top-edge rules take over
        void Arrive(double now)
        {
            Out = false; emerging = false; speed = 0; Z = 1;
            Track.Bends.Clear();
            turnPlanned = false;
            Mode = resume = Mode.Still;
            Mode = BaseMode();
            restAt = now + Rand(Cfg.RestEveryMin, Cfg.RestEveryMax);
        }

        // ---- the mouse ----
        // How a roaming snake takes it: notices, glides off, or recoils and bolts. It only ever goes head first.
        void CursorOut(double now, bool polled)
        {
            if (polled) Watch(now);
            if (Mode == Mode.Away)
            {
                if (cursor.Present && now - mouseMoved < 0.3 && Math.Abs(cursor.X - exitX) + Math.Abs(cursor.Y - exitY) < 250) lastThreat = now;
                if (now - lastThreat >= Cfg.ComeBackAfter) ComeBack(now);
                return;
            }
            if (Mode == Mode.Exit) { if (Nat && cursor.Present) { double qx, qy; mouseGap = Nearest(cursor, out qx, out qy); tooNear = mouseGap < Cfg.DodgeDist; } return; }

            double d = 1e9, approach = 0;
            if (cursor.Present)
            {
                double nx, ny;
                d = Nearest(cursor, out nx, out ny);
                double ux = nx - cursor.X, uy = ny - cursor.Y, m = Math.Sqrt(ux * ux + uy * uy);
                if (m > 1) approach = (mouseVx * ux + mouseVy * uy) / m;
            }
            tooNear = d < Cfg.DodgeDist;
            mouseGap = d;
            double wary = now < waryUntil ? Cfg.WaryReach : 1;
            bool moving = now - mouseMoved < 0.2;
            bool bolting = Mode == Mode.Flee && flight == Flight.Bolt && now - boltAt < 0.5;
            if (Cpg != null && CpgCursor(now, d, approach)) return;
            if (Fly != null)
            {
                FlyCursor(now, d, approach, wary, moving, bolting);
                return;
            }

            // startle: it comes fast, or it has landed
            if (!bolting && ((d < Cfg.DodgeDist && moving) || (d < Cfg.NoticeDist * wary && approach > Cfg.FastApproach)))
            {
                Startle(now, Mode != Mode.Flee && now >= waryUntil);      // already on the move, or still wary: no second draw-back
                return;
            }
            bool threatened = hunted = cursor.Present && ((d < Cfg.GlideDist * wary && moving) || d < Cfg.DodgeDist || (d < Cfg.NoticeDist * wary && approach > Cfg.NoticeSpeed));
            if (Mode == Mode.Flee)
            {
                if (moving && (d < Cfg.NoticeDist || (approach > 80 && d < 3 * Cfg.NoticeDist))) threatened = hunted = true;   // still after it
                if (threatened) calmSince = -1; else if (calmSince < 0) calmSince = now;
                bool burst = flight == Flight.Bolt && boltSpeed > 0;
                if (calmSince >= 0 && now - calmSince >= Cfg.CalmAfter && !burst && !emerging && !(Nat && d < Cfg.DodgeDist + Cfg.ClearBy)) { Settle(now); return; }
                if (now >= replanAt && !burst && !emerging) { replanAt = now + (Nat ? Cfg.ReplanSeconds : 0.15); Away(now, false); }
                return;
            }
            if (Mode == Mode.Alert)
            {
                if (Nat && tooNear) { Glide(now); return; }
                if (cursor.Present) lookAim = Look();
                if (d < Cfg.GlideDist * wary && approach > 20) { Glide(now); return; }
                if (threatened) alertSince = Math.Max(alertSince, now - Cfg.SettleSeconds * 0.5);
                if (now - alertSince >= Cfg.SettleSeconds) { Mode = resume == Mode.Still ? Mode.Still : Mode.Roam; SettleOut(); if (Mode == Mode.Roam || Mode == Mode.Home) Resume(); }
                return;
            }
            if (!cursor.Present) return;
            // calm: a mouse that rests is only steered round (the planner does that); one that comes near is another matter
            if ((d < Cfg.GlideDist * wary && approach > 20) || d < Cfg.DodgeDist) { if (approach > 5 || d < Cfg.DodgeDist * 0.6) Glide(now); return; }
            if (d < Cfg.NoticeDist * wary && approach > Cfg.NoticeSpeed && Mode != Mode.Home)
            {
                Mode = Mode.Alert;
                alertSince = now;
                lookAim = Look();
                flickAt = now;
            }
        }

        void Watch(double now)
        {
            if (!cursor.Present) { hadMouse = false; mouseVx = mouseVy = 0; return; }
            double dt = now - mouseAt;
            if (hadMouse && dt > 0.001 && dt < 0.5)
            {
                double vx = (cursor.X - mouseX) / dt, vy = (cursor.Y - mouseY) / dt;
                mouseVx = 0.3 * mouseVx + 0.7 * vx; mouseVy = 0.3 * mouseVy + 0.7 * vy;
                if (Math.Abs(cursor.X - mouseX) + Math.Abs(cursor.Y - mouseY) > 0.5) mouseMoved = now;
            }
            else { mouseVx = mouseVy = 0; mouseMoved = now; }       // it has just appeared
            mouseX = cursor.X; mouseY = cursor.Y; mouseAt = now; hadMouse = true;
        }

        // distance from the body edge to the mouse, and the nearest point of the centre line
        double Nearest(Cursor c, out double nx, out double ny)
        {
            double best = 1e9, len = Body.Length;
            nx = ny = 0;
            for (double at = 0; ; at += Nat ? 2 : 5)
            {
                if (at > len) at = len;
                Point p = At(at);
                if (p.X > -20 && p.X < ScreenW + 20 && p.Y > -20 && p.Y < Y1 + 60)
                {
                    double dist = Math.Sqrt((c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y)) - Body.Half(Math.Max(0.5, Math.Min(at, len - 0.5))) * Z;
                    if (dist < best) { best = dist; nx = p.X; ny = p.Y; }
                }
                if (at >= len) break;
            }
            return best;
        }

        // how far the head turns towards the mouse
        double Look()
        {
            if (Flex) return NatLook();
            Point head = At(30);
            double to = Math.Atan2(cursor.Y - head.Y, cursor.X - head.X), now = HeadingNow();
            return Limit(Near(to, now) - now, Cfg.LookBack);
        }

        double HeadingNow()
        {
            double x0, y0, x1, y1;
            Track.At(D - 3, out x0, out y0);
            Track.At(D, out x1, out y1);
            return Math.Atan2(y1 - y0, x1 - x0);
        }

        // drop the path planned ahead; the next step starts turning from the way the head points now
        void CutHere()
        {
            if (Mode != Mode.Flee && Mode != Mode.Alert) resume = Mode == Mode.Rest ? Mode.Roam : Mode;
            Uncoil();
            heading = HeadingNow() - WaveNow;
            Track.Truncate(D);
            Track.Free = true;
            goal = heading; turning = false; calmSince = -1;
        }

        void Glide(double now)
        {
            CutHere();
            Mode = Mode.Flee;
            flight = Flight.Glide;
            replanAt = now + 0.3;
            Away(now, false);
        }

        double boltPath;

        void Startle(double now, bool recoils)
        {
            CutHere();
            Mode = Mode.Flee;
            flight = Flight.Bolt;
            wallAt = 0;
            Startles++;
            boltAt = recoils ? now : now - Cfg.RecoilSeconds;
            boltPath = Track.Last;
            replanAt = now + 0.45;
            flickAt = now;
            Away(now, true);
        }

        void Settle(double now)
        {
            Mode = Mode.Alert;
            alertSince = now;
            waryUntil = now + Cfg.WarySeconds;
            lookAim = cursor.Present ? Look() : 0;
            flickAt = now + 0.4;
        }

        double wallAt, fleeRadius = Cfg.NaturalFleeRadius;

        // does the path planned now stay on the screen for this far?
        bool Room(double to, double radius, double far)
        {
            double a = heading, x, y, m = (Cfg.BodyHalf + Cfg.FatExtra) * Z + 6;
            Track.End(out x, out y);
            double before = Outside(x, y, m);
            for (double s = 8; s <= far; s += 8)
            {
                a += Limit(to - a, 8 / radius);
                x += 8 * Math.Cos(a); y += 8 * Math.Sin(a);
                double now = Outside(x, y, m);
                if (now > 0 && (now > before + 4 || s > 64)) return false;
            }
            return true;
        }

        double Outside(double x, double y, double m)
        {
            return Math.Max(0, Math.Max(Math.Max(X0 + m - x, x - (X1 - m)), Math.Max(Y0 + m - y, y - (Y1 - m))));
        }

        // Pick the way out: away from the mouse and from where it is heading, into the most open space, in an arc that
        // neither passes the mouse nor crosses the body. No open way at all: off the edge of the screen.
        void Away(double now, bool startle)
        {
            Point head = At(8);
            if (Nat) Track.At(D, out head.X, out head.Y);         // the line it travels, not the wave on it
            if (emerging) return;                                        // still coming in: straight on
            double start = HeadingNow(), m = (Cfg.BodyHalf + Cfg.FatExtra) * Z + 6, len = Body.Length * Z;
            double ax = 1, ay = 0;
            if (cursor.Present)
            {
                ax = head.X - cursor.X; ay = head.Y - cursor.Y;
                double n = Math.Sqrt(ax * ax + ay * ay), v = Math.Sqrt(mouseVx * mouseVx + mouseVy * mouseVy);
                if (n > 1) { ax /= n; ay /= n; }
                if (v > 100) { ax += 0.6 * mouseVx / v; ay += 0.6 * mouseVy / v; }
            }
            double prefer = Near(Math.Atan2(ay, ax), start);
            // the fly jumps away from the side that looms: lean the way out to the other side
            if (Fly != null) prefer += Limit((Fly.EscapeLeft - Fly.EscapeRight) / 150, 0.6);
            double need = Math.Min(len * 0.6 + 150, 520), radius = (Nat ? Cfg.NaturalFleeRadius : startle ? Cfg.BoltRadius : Cfg.GlideRadius) * Z;
            double best = -1e18, chosen = start, outside0 = Outside(head.X, head.Y, m);
            bool open0 = false;
            List<double> bx = new List<double>(), by = new List<double>();
            for (double d = Math.Max(Track.First, D - len); d < D - 90 * Z; d += 14) { double x, y; Track.At(d, out x, out y); bx.Add(x); by.Add(y); }
            if (Nat) fleeRadius = Cfg.NaturalFleeRadius;
            for (int pass = 0; pass < (Nat ? 2 : 1) && !open0; pass++)
            {
            if (pass == 1) radius = (fleeRadius = Cfg.NaturalTightRadius) * Z;
            for (int i = -7; i <= 7; i++)
            {
                double to = prefer + i * 0.4, a = start, x = head.X, y = head.Y, open = need, score = 0;
                double goalNear = Near(to, start);
                int past = 0, cross = 0;
                for (double s = 8; s <= need; s += 8)
                {
                    a += Limit(goalNear - a, 8 / radius);
                    x += 8 * Math.Cos(a); y += 8 * Math.Sin(a);
                    // a head that is already close to an edge (or beyond it) may use that room to get back in
                    double outside = Outside(x, y, m);
                    if (outside > 0 && (outside > outside0 + 4 || s > 64)) { open = s; break; }
                    if (cursor.Present)
                    {
                        double q = Math.Sqrt((x - cursor.X) * (x - cursor.X) + (y - cursor.Y) * (y - cursor.Y));
                        if (q < Cfg.DodgeDist + m && s > 24) { score -= 90; past++; }
                        else if (q < Cfg.NoticeDist) score -= (Cfg.NoticeDist - q) * 0.05;
                    }
                    for (int j = 0; j < bx.Count; j++) if ((bx[j] - x) * (bx[j] - x) + (by[j] - y) * (by[j] - y) < 400 * Z * Z) { score -= 60; cross++; break; }
                }
                score += 1500 * open / need - 120 * Math.Abs(to - prefer) - 160 * Math.Abs(goalNear - start);                                             // little turning: no circles
                // a way with room to go on that does not run through the mouse beats any that has not
                bool way = open >= Math.Min(need, Cfg.OpenWay) && (Nat || (past < 6 && cross == 0));
                if (way) score += 1e6;
                if (score > best) { best = score; chosen = goalNear; open0 = way; }
            }
            }
            if (!open0) { LeaveScreen(now, prefer); if (Mode == Mode.Exit) return; }      // cornered
            goal = chosen;
            if (!startle || Nat) return;

            // how far the head must go until the last of the body is past the mouse; a mouse that is still coming is taken
            // to be where it will meet the body
            double reach = len * 0.5;
            if (cursor.Present)
            {
                double mx = cursor.X, my = cursor.Y, v = Math.Sqrt(mouseVx * mouseVx + mouseVy * mouseVy), nx, ny;
                double gap = Nearest(cursor, out nx, out ny);
                if (v > Cfg.FastApproach && gap > 0 && (mouseVx * (nx - mx) + mouseVy * (ny - my)) > 0) { mx += mouseVx / v * (gap + 20); my += mouseVy / v * (gap + 20); }
                Track trial = Track.Clone();
                double a = heading;
                while (trial.Last < D + need) Grow(trial, ref a, goal, radius, 0);
                reach = 60;
                for (double d = D - len; d <= D + need; d += 8)
                {
                    double x, y;
                    trial.At(d, out x, out y);
                    double half = Body.Half(Math.Max(0.5, Math.Min(Body.Length - 0.5, (D - d) / Z))) * Z;
                    if (Math.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)) < Cfg.DodgeDist + Math.Max(half, Cfg.BodyHalf * Z))
                        reach = Math.Max(reach, d - (D - len) + 20);
                }
                reach = Math.Min(reach, len + 80);                                // once past it, that is enough
            }
            double peak = Peak, go = reach + 60 * Z;
            boltSpeed = Math.Min(peak, 2 * go / Cfg.BoltAim);
            boltDecel = boltSpeed * boltSpeed / (2 * go);
        }

        // cornered: head first over the edge that is not where the mouse is
        void LeaveScreen(double now, double prefer)
        {
            Point head = At(8);
            double[] dir = { Math.PI, 0, -Math.PI / 2, Math.PI / 2 }, room = { head.X - X0, X1 - head.X, head.Y - Y0, Y1 - head.Y };
            double best = 1e18, chosen = prefer;
            for (int i = 0; i < 4; i++)
            {
                double cost = room[i] + 160 * Math.Abs(Near(dir[i], prefer) - prefer);
                if (cursor.Present)
                {
                    double along = (cursor.X - head.X) * Math.Cos(dir[i]) + (cursor.Y - head.Y) * Math.Sin(dir[i]);
                    double side = Math.Abs(-(cursor.X - head.X) * Math.Sin(dir[i]) + (cursor.Y - head.Y) * Math.Cos(dir[i]));
                    if (along > 0 && side < Cfg.DodgeDist + 20) cost += 2000;          // never through the mouse
                }
                if (cost < best) { best = cost; chosen = dir[i]; }
            }
            Exit(Near(chosen, heading));
        }

        void Exit(double way)
        {
            Exits++;
            goal = way;
            Mode = Mode.Exit;
            emerging = true;
            Point head = At(0);
            exitX = head.X; exitY = head.Y;
        }

        // the way out of the 32 px of the top edge: up over the screen edge, head first
        void OverTheTop()
        {
            turnPlanned = false;
            int dir = Track.Direction(D);
            foreach (Track.Bend b in Track.Bends) if (D >= b.From && D < b.To) dir = Math.Cos(HeadingNow()) >= 0 ? 1 : -1;
            heading = HeadingNow();
            Track.Truncate(D);
            Track.Bends.Clear();
            Track.Free = true;
            Out = true; Z = 1; Hidden = 0; hiddenTarget = 0;
            resume = Mode.Home;
            speed = Cfg.BoltPeak * 0.5;
            boltAt = -10;
            Exit(Near(-Math.PI / 2, dir > 0 ? 0 : Math.PI));
        }

        // back in from an edge far from the mouse, head first
        void ComeBack(double now)
        {
            double length = Body.Length * Cfg.Biggest + 80;
            bool roam = WantsOut;
            double bestX = 0, bestY = 0, bestA = 0, far = -1;
            for (int i = 0; i < 12; i++)
            {
                double x, y, a;
                int edge = roam ? random.Next(3) : 2;                    // left, right, top
                if (edge == 0) { x = X0 - 24; y = Rand(Y0 + 120, Y1 - 120); a = 0; }
                else if (edge == 1) { x = X1 + 24; y = Rand(Y0 + 120, Y1 - 120); a = Math.PI; }
                else { x = Rand(ScreenW * 0.25, ScreenW * 0.75); y = -24; a = Math.PI / 2; }
                double q = cursor.Present ? Math.Abs(x - cursor.X) + Math.Abs(y - cursor.Y) : 1;
                if (q > far) { far = q; bestX = x; bestY = y; bestA = a; }
            }
            Track = Track.Straight(bestX, bestY, bestA, length);
            D = Track.Last;
            ResetShape();
            if (Nat) gain = 1;
            heading = goal = bestA; turning = false; emerging = true; speed = 0; planAt = 0;
            Z = roam ? size : 1;
            Alpha = alphaTarget = 1;
            dirty = true;
            if (roam) { Mode = resume = Mode.Roam; restAt = 0; moveUntil = 0; turning = true; speed = Cfg.RoamSpeed; if (Nat) Build(); }
            else
            {
                GoHome();
                speed = Cfg.HurrySpeed;
            }
        }
    }
}
