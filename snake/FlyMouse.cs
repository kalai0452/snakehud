// The mouse as the fly circuit takes it (Brain.cs). The thresholds on distance stay as a floor: whatever the circuit
// says, a mouse that is moving inside 70 px is always got out of the way of.
using System;

namespace SnakeHud
{
    partial class Snake
    {
        public Brain Fly;                               // null = the usual rules

        void FlyCursor(double now, double d, double approach, double wary, bool moving, bool bolting)
        {
            double left = 0, right = 0;
            if (cursor.Present && moving)
            {
                double near = Math.Max(0, Math.Min(1, (1.5 * Cfg.NoticeDist * wary - d) / Cfg.NoticeDist));
                double loom = near * Math.Max(0, Math.Min(1, approach / Cfg.FastApproach));
                if (d < Cfg.GlideDist * wary && approach > 20) loom = Math.Max(loom, 0.3);
                Point head = At(8);
                // screen y runs down, so + = the mouse is to the right of where the head points
                double side = Math.Sin(Math.Atan2(cursor.Y - head.Y, cursor.X - head.X) - HeadingNow());
                left = loom * Math.Min(1, 1 - side);
                right = loom * Math.Min(1, 1 + side);
            }
            Fly.Sense(now, left, right);

            if (!bolting && ((d < Cfg.DodgeDist && moving) || Fly.Escape > 120))
            {
                Startle(now, Mode != Mode.Flee && now >= waryUntil);
                return;
            }
            bool threatened = hunted = cursor.Present && (d < Cfg.DodgeDist || (moving && Fly.Escape > 10));
            if (Mode == Mode.Flee)
            {
                // still after it: the circuit forgets as soon as it gets ahead, the snake does not
                if (moving && (d < Cfg.NoticeDist || (approach > 80 && d < 3 * Cfg.NoticeDist))) threatened = hunted = true;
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
                if (Fly.Escape > 20) { Glide(now); return; }
                if (threatened) alertSince = Math.Max(alertSince, now - Cfg.SettleSeconds * 0.5);
                if (now - alertSince >= Cfg.SettleSeconds) { Mode = resume == Mode.Still ? Mode.Still : Mode.Roam; SettleOut(); if (Mode == Mode.Roam || Mode == Mode.Home) Resume(); }
                return;
            }
            if (!cursor.Present) return;
            if (Fly.Escape > 20 || d < Cfg.DodgeDist) { if (approach > 5 || d < Cfg.DodgeDist * 0.6) Glide(now); return; }
            if (Fly.Startle > 60 && Mode != Mode.Home)
            {
                Mode = Mode.Alert;
                alertSince = now;
                lookAim = Look();
                flickAt = now;
            }
        }
    }
}
