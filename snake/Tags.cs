// The session tags of a natural snake that is out: a small dark label beside its part of the body, name upright, a mark in
// the state colour. They follow softly, stay on the screen, keep off each other and off the head, and fade while it flees.
using System;
using System.Collections.Generic;

namespace SnakeHud
{
    class Tag
    {
        public Band Band;
        public double W, X, Y, ToX, ToY;      // centre, logical px
        public int Choice = -1;
        public double A = 1, FreeFor = 1;      // hidden while anything is under it
        public bool Placed;
    }

    partial class Snake
    {
        public readonly List<Tag> TagList = new List<Tag>();
        public double TagAlpha = 1;
        bool tagsMoving;
        Body tagsFor;
        public bool TagsMoving { get { return tagsMoving; } }

        static bool Overlap(double ax, double ay, double aw, double ah, double bx, double by, double bw, double bh)
        {
            return Math.Abs(ax - bx) < (aw + bw) / 2 && Math.Abs(ay - by) < (ah + bh) / 2;
        }

        void HeadBox(out double x, out double y, out double w, out double h)
        {
            Point a = At(0), b = At(Body.Kind.HeadLength);
            x = (a.X + b.X) / 2; y = (a.Y + b.Y) / 2;
            double half = 9 * Z;
            w = Math.Abs(a.X - b.X) + 2 * half; h = Math.Abs(a.Y - b.Y) + 2 * half;
        }

        bool Taken(double x, double y, double w, int upTo, double hx, double hy, double hw, double hh)
        {
            if (Overlap(x, y, w + 3, Cfg.TagHeight + 3, hx, hy, hw, hh)) return true;
            for (int j = 0; j < upTo; j++)
                if (Overlap(x, y, w + 4, Cfg.TagHeight + 4, TagList[j].ToX, TagList[j].ToY, TagList[j].W, Cfg.TagHeight)) return true;
            return false;
        }

        // is any part of the body under a label here (or within "room" of it)?
        public bool OnBody(double x, double y, double w, double room)
        {
            for (int i = 0; i < shapeN; i++)
            {
                double half = Body.Half(Math.Max(0.5, Math.Min(Body.Length - 0.5, StepS(i)))) * Z + room;
                double dx = Math.Max(0, Math.Abs(shape[i].X - x) - w / 2), dy = Math.Max(0, Math.Abs(shape[i].Y - y) - Cfg.TagHeight / 2);
                if (dx * dx + dy * dy < half * half) return true;
            }
            return false;
        }

        void SyncTags()
        {
            if (tagsFor == Body) return;
            tagsFor = Body;
            List<Tag> old = new List<Tag>(TagList);
            TagList.Clear();
            using (TextPainter text = new TextPainter())
                foreach (Span sp in Body.Spans)
                {
                    Tag t = new Tag();
                    t.Band = sp.Band;
                    t.W = Math.Ceiling(text.Width(sp.Band.Name) + 2 * Cfg.TagPad + Cfg.TagMark);
                    foreach (Tag o in old) if (o.Band.Name == sp.Band.Name) { t.X = o.X; t.Y = o.Y; t.Choice = o.Choice; t.Placed = o.Placed; }
                    TagList.Add(t);
                }
        }

        static readonly double[] TagAlong = { 0, 30, -30, 60, -60, 100, -100, 150, -150 };

        // where tag i would sit for choice c: a side, a distance out and a little way along the body
        void Candidate(int i, int c, out double x, out double y)
        {
            Span sp = Body.Spans[i];
            int side = c % 2, far = c / 2 % 4, along = c / 8;
            double s = Math.Max(30, Math.Min(Body.Length - 30, (sp.S0 + sp.S1) / 2 + TagAlong[along]));
            Point p = At(s);
            double nx = -p.Ty, ny = p.Tx;
            if (ny > 0 || (ny == 0 && nx < 0)) { nx = -nx; ny = -ny; }        // side 0 is above
            if (side == 1) { nx = -nx; ny = -ny; }
            double w = TagList[i].W;
            double reach = Body.Half(s) * Z + Cfg.TagGap + far * 16 + Math.Abs(nx) * w / 2 + Math.Abs(ny) * Cfg.TagHeight / 2;
            x = Math.Max(X0 + w / 2 + 2, Math.Min(X1 - w / 2 - 2, p.X + nx * reach));
            y = Math.Max(Y0 + Cfg.TagHeight / 2 + 2, Math.Min(Y1 - Cfg.TagHeight / 2 - 2, p.Y + ny * reach));
        }

        void LayTags(double dt)
        {
            if (Cfg.NaturalNamesOnBody) return;
            SyncTags();
            bool gone = Mode == Mode.Flee || Mode == Mode.Exit;
            double alpha = Toward(TagAlpha, gone ? 0 : 1, dt * (gone ? 6 : 1.5));
            tagsMoving = alpha != TagAlpha;
            if (tagsMoving) dirty = true;
            TagAlpha = alpha;
            if (shapeN < 2) return;
            double hx, hy, hw, hh;
            HeadBox(out hx, out hy, out hw, out hh);
            int choices = TagAlong.Length * 8;
            for (int i = 0; i < TagList.Count && i < Body.Spans.Count; i++)
            {
                Tag t = TagList[i];
                double x = 0, y = 0;
                int pick = -1;
                // the place it has, if that is still free; else the first free one: the other side, further out, along the body
                for (int c = t.Choice >= 0 ? -1 : 0; c < choices; c++)
                {
                    int q = c < 0 ? t.Choice : c;
                    Candidate(i, q, out x, out y);
                    if (!Taken(x, y, t.W, i, hx, hy, hw, hh) && !OnBody(x, y, t.W, Cfg.TagClear)) { pick = q; break; }
                }
                bool none = pick < 0;
                if (none) pick = Math.Max(0, t.Choice);
                t.Choice = pick;
                Candidate(i, pick, out x, out y);
                // a small wobble of the body does not move the label
                if (!t.Placed || Math.Abs(x - t.ToX) + Math.Abs(y - t.ToY) > Cfg.TagDead || OnBody(t.ToX, t.ToY, t.W, 2)) { t.ToX = x; t.ToY = y; }
                if (!t.Placed || TagAlpha <= 0 || t.A <= 0) { t.X = t.ToX; t.Y = t.ToY; t.Placed = true; continue; }
                double k = 1 - Math.Exp(-dt * Cfg.TagFollow), mx = (t.ToX - t.X) * k, my = (t.ToY - t.Y) * k;
                if (Math.Abs(t.ToX - t.X) + Math.Abs(t.ToY - t.Y) > 0.7) { t.X += mx; t.Y += my; tagsMoving = true; dirty = true; }
            }
            // while one glides to its place it must still not cover another or the head
            for (int i = 0; i < TagList.Count; i++)
                for (int again = 0; again < 4; again++)
                {
                    Tag t = TagList[i];
                    double ox = hx, oy = hy, ow = hw, oh = hh;
                    bool hit = Overlap(t.X, t.Y, t.W, Cfg.TagHeight, ox, oy, ow, oh);
                    for (int j = 0; j < i && !hit; j++)
                    {
                        ox = TagList[j].X; oy = TagList[j].Y; ow = TagList[j].W; oh = Cfg.TagHeight;
                        hit = Overlap(t.X, t.Y, t.W, Cfg.TagHeight, ox, oy, ow, oh);
                    }
                    if (!hit) break;
                    double gap = (oh + Cfg.TagHeight) / 2 + 1, y = t.Y >= oy ? oy + gap : oy - gap;
                    if (y < Y0 + Cfg.TagHeight / 2 || y > Y1 - Cfg.TagHeight / 2) y = t.Y >= oy ? oy - gap : oy + gap;
                    t.Y = y; dirty = true;
                }
            // the last word: a label with the body under it is not shown; it comes back softly once its place is free
            for (int i = 0; i < TagList.Count; i++)
            {
                Tag t = TagList[i];
                bool covers = OnBody(t.X, t.Y, t.W, 1) || Overlap(t.X, t.Y, t.W, Cfg.TagHeight, hx, hy, hw, hh);
                for (int j = 0; j < i && !covers; j++) covers = TagList[j].A > 0 && Overlap(t.X, t.Y, t.W, Cfg.TagHeight, TagList[j].X, TagList[j].Y, TagList[j].W, Cfg.TagHeight);
                double was = t.A;
                if (covers) { t.A = 0; t.FreeFor = 0; }
                else
                {
                    t.FreeFor += dt;
                    double want = OnBody(t.X, t.Y, t.W, Cfg.TagClear * 0.6) ? 0.35 : t.FreeFor > 0.25 ? 1 : 0;       // fades before it is reached
                    t.A = Toward(t.A, want, dt * (want < t.A ? 8 : 3));
                }
                if (t.A != was) { dirty = true; tagsMoving = true; }
                else if (t.A < 1) tagsMoving = true;
            }
        }

        public void TagBounds(ref double minX, ref double maxX, ref double minY, ref double maxY, double margin)
        {
            if (!Out || !Body.Kind.Natural || TagAlpha <= 0) return;
            foreach (Tag t in TagList)
            {
                minX = Math.Min(minX, t.X - t.W / 2 + margin); maxX = Math.Max(maxX, t.X + t.W / 2 - margin);
                minY = Math.Min(minY, t.Y - Cfg.TagHeight / 2 + margin); maxY = Math.Max(maxY, t.Y + Cfg.TagHeight / 2 - margin);
            }
        }
    }

    unsafe partial class Renderer
    {
        class TagBitmap { public int W, H; public uint[] Px; }
        readonly Dictionary<string, TagBitmap> tagCache = new Dictionary<string, TagBitmap>();

        void Tags(Snake snake, double originX, double k)
        {
            if (snake.TagAlpha <= 0) return;
            uint fade = (uint)(snake.TagAlpha * 256);
            foreach (Tag t in snake.TagList)
            {
                if (!t.Placed || t.A <= 0) continue;
                uint own = (uint)(fade * t.A);
                string key = t.Band.Name + "|" + t.Band.State + "|" + k;
                TagBitmap b;
                if (!tagCache.TryGetValue(key, out b))
                {
                    if (tagCache.Count > 40) tagCache.Clear();
                    b = Label(t, snake.Body.Kind, k);
                    tagCache[key] = b;
                }
                int x0 = (int)Math.Round((t.X - originX) * k - b.W / 2.0), y0 = (int)Math.Round((t.Y - originY) * k - b.H / 2.0);
                for (int y = Math.Max(0, -y0); y < b.H && y0 + y < height; y++)
                    for (int x = Math.Max(0, -x0); x < b.W && x0 + x < width; x++)
                    {
                        uint p = b.Px[y * b.W + x];
                        if (p == 0) continue;
                        if (own < 256) p = Lerp(0, p, own);
                        if (p >= 0x01000000) Over(buf + (y0 + y) * stride + x0 + x, p);
                    }
            }
        }

        static double Cover(double d, double k) { double c = 0.5 - d * k; return c < 0 ? 0 : c > 1 ? 1 : c; }

        static double Segment(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay, t = Math.Max(0, Math.Min(1, ((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy + 1e-9)));
            return Math.Sqrt((px - ax - dx * t) * (px - ax - dx * t) + (py - ay - dy * t) * (py - ay - dy * t));
        }

        static TagBitmap Label(Tag t, SnakeKind kind, double k)
        {
            TagBitmap b = new TagBitmap();
            b.W = (int)Math.Ceiling(t.W * k); b.H = (int)Math.Ceiling(Cfg.TagHeight * k);
            b.Px = new uint[b.W * b.H];
            float[] ink;
            using (TextPainter text = new TextPainter()) ink = text.Mask(t.Band.Name, k, b.W, b.H, (Cfg.TagPad + Cfg.TagMark) * k, b.H / 2.0 + 0.35 * k);
            State s = t.Band.State;
            int mark = s == State.Needs ? Cfg.TagNeeds : s == State.Done ? Cfg.TagDone : s == State.Anti ? kind.PanelAnti : s == State.Failed ? Cfg.TagFailed : s == State.More ? Cfg.TagEdge : kind.Flank;
            int edge = s == State.Needs || s == State.Failed ? mark : Cfg.TagEdge, words = s == State.Failed ? Cfg.TagFailed : Cfg.TagText;
            double w = b.W / k, h = b.H / k, radius = 5.5;
            for (int j = 0; j < b.H; j++)
                for (int i = 0; i < b.W; i++)
                {
                    double x = (i + 0.5) / k, y = (j + 0.5) / k;
                    double qx = Math.Abs(x - w / 2) - (w / 2 - radius), qy = Math.Abs(y - h / 2) - (h / 2 - radius);
                    double d = Math.Sqrt(Math.Max(qx, 0) * Math.Max(qx, 0) + Math.Max(qy, 0) * Math.Max(qy, 0)) + Math.Min(Math.Max(qx, qy), 0) - radius;
                    double a = Cover(d, k);
                    if (a <= 0) continue;
                    int colour = Blend(Cfg.TagBack, edge, Cover(-(d + 1.0), k));
                    double mx = Cfg.TagPad + 2.5, my = h / 2, m;
                    if (s == State.Done) m = Cover(Math.Min(Segment(x, y, mx - 3, my, mx - 1, my + 2.4), Segment(x, y, mx - 1, my + 2.4, mx + 3.4, my - 2.6)) - 0.85, k);
                    else if (s == State.Failed || s == State.Needs) m = Cover(Math.Min(Segment(x, y, mx, my - 4, mx, my + 0.8) - 1.05, Segment(x, y, mx, my + 3.7, mx, my + 3.8) - 1.15), k);
                    else m = Cover(Math.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)) - 3.1, k);
                    colour = Blend(colour, mark, m);
                    colour = Blend(colour, words, ink[j * b.W + i]);
                    double alpha = a * 0.95;
                    b.Px[j * b.W + i] = ((uint)(alpha * 255) << 24) | ((uint)(((colour >> 16) & 255) * alpha) << 16) | ((uint)(((colour >> 8) & 255) * alpha) << 8) | (uint)((colour & 255) * alpha);
                }
            return b;
        }

        static int Blend(int a, int b, double t)
        {
            if (t <= 0) return a;
            if (t > 1) t = 1;
            int r = (int)(((a >> 16) & 255) * (1 - t) + ((b >> 16) & 255) * t), g = (int)(((a >> 8) & 255) * (1 - t) + ((b >> 8) & 255) * t), bl = (int)((a & 255) * (1 - t) + (b & 255) * t);
            return (r << 16) | (g << 8) | bl;
        }
    }
}
