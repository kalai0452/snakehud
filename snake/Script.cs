// A scripted cursor for the checks. Lines (logical px from the monitor's top-left):
//   t x y              point; the cursor moves in a straight line between points
//   t away             no cursor from t
//   chase t x y speed until    from t the cursor starts at x,y and follows the snake's middle until "until"
//   hunt t speed until         like chase, but in both directions, from below the snake (a roaming one)
//   end t              length of the run
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace SnakeHud
{
    class CursorScript
    {
        struct Key { public double T, X, Y; public bool Away; }
        readonly List<Key> keys = new List<Key>();
        double chaseFrom = 1e9, chaseX, chaseY, chaseSpeed, chaseUntil, chaseAt = -1;
        bool hunt;
        public double End;

        public CursorScript(string path)
        {
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Split('#')[0].Trim();
                if (line.Length == 0) continue;
                string[] p = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p[0] == "end") { End = Num(p[1]); continue; }
                if (p[0] == "chase")
                {
                    chaseFrom = Num(p[1]); chaseX = Num(p[2]); chaseY = Num(p[3]); chaseSpeed = Num(p[4]); chaseUntil = Num(p[5]);
                    continue;
                }
                if (p[0] == "hunt") { chaseFrom = Num(p[1]); chaseSpeed = Num(p[2]); chaseUntil = Num(p[3]); hunt = true; continue; }
                Key k = new Key();
                k.T = Num(p[0]);
                if (p[1] == "away") k.Away = true; else { k.X = Num(p[1]); k.Y = Num(p[2]); }
                keys.Add(k);
                End = Math.Max(End, k.T);
            }
        }

        static double Num(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

        public Cursor At(double t, Snake snake)
        {
            if (hunt && t >= chaseFrom && t < chaseUntil)
            {
                Point m = snake.At(snake.Body.Length / 3);
                if (chaseAt < 0) { chaseAt = chaseFrom; chaseX = m.X; chaseY = m.Y + 250; }
                double dx = m.X - chaseX, dy = m.Y - chaseY, far = Math.Sqrt(dx * dx + dy * dy), go = Math.Min(far, chaseSpeed * (t - chaseAt));
                chaseAt = t;
                if (far > 1) { chaseX += dx / far * go; chaseY += dy / far * go; }
                return new Cursor(Math.Max(0, Math.Min(snake.ScreenW - 1, chaseX)), Math.Max(0, Math.Min(snake.Y1 - 1, chaseY)));
            }
            if (hunt) return new Cursor();
            if (t >= chaseFrom)
            {
                if (chaseAt < 0) chaseAt = chaseFrom;
                double until = Math.Min(t, chaseUntil);
                if (until > chaseAt)
                {
                    double minX, maxX;
                    snake.Extent(out minX, out maxX);
                    double target = (minX + maxX) / 2, step = chaseSpeed * (until - chaseAt);
                    chaseX += Math.Max(-step, Math.Min(step, target - chaseX));
                    chaseAt = until;
                }
                return new Cursor(chaseX, chaseY);
            }
            if (keys.Count == 0) return new Cursor();
            int i = 0;
            while (i + 1 < keys.Count && keys[i + 1].T <= t) i++;
            Key a = keys[i];
            if (a.Away) return new Cursor();
            if (i + 1 >= keys.Count || t < a.T || keys[i + 1].Away) return new Cursor(a.X, a.Y);
            Key b = keys[i + 1];
            double f = (t - a.T) / (b.T - a.T);
            return new Cursor(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f);
        }
    }
}
