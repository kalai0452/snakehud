// One fixed run of the snake, compiled into both the web and the desktop build, to show they move the same.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SnakeHud
{
    static class Trace
    {
        public static string Run(TextPainter text)
        {
            List<Band> list = new List<Band> { new Band("", State.Working, 0.2), new Band("", State.Working, 0.35), new Band("", State.Working, 0.5) };
            Body body = new Body(list, text, Skins.All[Skins.Index("viper")]);
            Snake s = new Snake(body, 1280, 0, 7);
            s.X0 = 0; s.Y0 = 0; s.X1 = 1280; s.Y1 = 720; s.Cpg = new Cpg(7); s.Size = Cfg.SizeOf(100); s.Way = Way.Roam;
            double now = 0;
            Cursor c = new Cursor();
            Snake.CursorSource source = delegate(double t) { return c; };
            StringBuilder o = new StringBuilder();
            o.AppendFormat(CultureInfo.InvariantCulture, "length {0:0.0}\n", body.Length);
            for (int i = 1; i <= 60 * 40; i++)
            {
                now = i / 60.0;
                if (i == 60 * 25) { Point h = s.At(0); c = new Cursor(h.X, h.Y + 60); }        // a pointer arrives by the head
                if (i == 60 * 27) c = new Cursor();
                s.Update(now, source);
                if (i % 300 == 0) { Point p = s.At(0); o.AppendFormat(CultureInfo.InvariantCulture, "{0:0}s {1:0.0},{2:0.0} {3}\n", now, p.X, p.Y, s.Mode); }
            }
            return o.ToString();
        }
    }
}
