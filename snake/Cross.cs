// Going from one monitor to the one beside it. The snake always lives on one screen (its scaling, its edges); while it
// crosses, its body is drawn over both, and once the head is through, its path is converted to the next screen's px.
using System;
using System.Collections.Generic;

namespace SnakeHud
{
    partial class Snake
    {
        public bool GateLeft, GateRight;                       // a screen joins on that side
        public double LeftLo, LeftHi, RightLo, RightHi;        // heights at which one can go through
        public bool Crossing, Spanning;
        public int Crossings;
        double crossAt = -1;
        double waveK = 1, waveC;                               // the real snake's curves keep their place while its size changes over

        // near an open side and due: go on straight through it
        bool TryCross(double now)
        {
            if (Crossing) return true;
            if (!GateLeft && !GateRight) return false;
            if (way == Way.Edge || Curling) return false;
            if (crossAt < 0) crossAt = now + Rand(Cfg.CrossMin, Cfg.CrossMax);
            if (now < crossAt || emerging || !WantsOut || Mode != Mode.Roam) return false;
            double x, y;
            Track.End(out x, out y);
            bool right = Math.Cos(heading) >= 0;
            if (right ? !GateRight : !GateLeft) return false;
            double lo = right ? RightLo : LeftLo, hi = right ? RightHi : LeftHi, side = 60 * Z;
            if (y < lo + side || y > hi - side) { pitch = Limit(((lo + hi) / 2 - y) / 300, Cfg.RoamPitch); nextPitch = now + 4; return false; }
            if ((right ? X1 - x : x - X0) > (Radius + 100) * Z + Cfg.RoamMargin) return false;
            Crossing = Spanning = emerging = turning = true;
            goal = Near(right ? 0 : Math.PI, heading);
            return true;
        }

        void CrossStep(double dt)
        {
            if (waveK != 1)
            {
                double k = Toward(waveK, 1, dt * Cfg.GrowPerSecond / size);
                waveC += D / size * (waveK - k);
                waveK = k;
            }
            if (Crossing && Mode != Mode.Roam) Crossing = false;                   // scared or called home: the edges hold again
            if (Spanning && !Crossing && (Mode == Mode.Away || !Out || AllIn())) Spanning = false;
        }

        // which side the head has gone through: -1 left, 1 right, 0 not yet
        public int Through
        {
            get
            {
                if (!Crossing) return 0;
                double x, y;
                Track.At(D, out x, out y);
                return x < -40 * Z ? -1 : x > ScreenW + 40 * Z ? 1 : 0;
            }
        }

        // the same place on the glass, in the px of another screen: new = old * ratio + offset
        public void Shift(double ratio, double ox, double oy, double now)
        {
            Track.Shift(ratio, ox, oy);
            D *= ratio; Z *= ratio; waveK /= ratio;
            for (int i = 0; i < shapeN; i++) { shape[i].X = shape[i].X * ratio + ox; shape[i].Y = shape[i].Y * ratio + oy; }
            for (int i = 0; i < dispX.Length; i++) { dispX[i] *= ratio; dispY[i] *= ratio; }
            tailAt *= ratio; reachBase *= ratio; reachD *= ratio; shapeKey = null;
            planAt = wallAt = 0; boltPath *= ratio; homeFrom *= ratio;
            Crossing = false; Spanning = emerging = true;
            crossAt = now + Rand(Cfg.CrossMin, Cfg.CrossMax);
            Crossings++;
            hadMouse = false;
            dirty = true;
        }
    }

    static class Gates
    {
        public static Screen Beside(Screen s, List<Screen> all, int side)
        {
            foreach (Screen o in all)
                if ((side < 0 ? o.Left + o.Width == s.Left : o.Left == s.Left + s.Width) && Math.Min(o.WorkBottom, s.WorkBottom) - Math.Max(o.WorkTop, s.WorkTop) > 300) return o;
            return null;
        }

        public static void Open(Snake snake, Screen s, Screen left, Screen right)
        {
            snake.GateLeft = left != null; snake.GateRight = right != null;
            if (left != null) { snake.LeftLo = (Math.Max(left.WorkTop, s.WorkTop) - s.Top) / s.Scale; snake.LeftHi = (Math.Min(left.WorkBottom, s.WorkBottom) - s.Top) / s.Scale; }
            if (right != null) { snake.RightLo = (Math.Max(right.WorkTop, s.WorkTop) - s.Top) / s.Scale; snake.RightHi = (Math.Min(right.WorkBottom, s.WorkBottom) - s.Top) / s.Scale; }
        }

        public static void Area(Snake snake, Screen s)
        {
            snake.ScreenW = s.LogicalWidth;
            snake.X0 = (s.WorkLeft - s.Left) / s.Scale; snake.Y0 = (s.WorkTop - s.Top) / s.Scale;
            snake.X1 = (s.WorkRight - s.Left) / s.Scale; snake.Y1 = (s.WorkBottom - s.Top) / s.Scale;
        }

        public static void Hand(Snake snake, Screen from, Screen to, double now)
        {
            snake.Shift(from.Scale / to.Scale, (from.Left - to.Left) / to.Scale, (from.Top - to.Top) / to.Scale, now);
            Area(snake, to);
        }
    }
}
