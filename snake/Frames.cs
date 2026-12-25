// --frames <dir> --scene <name>: the real skin, movement and renderer, saved as PNG files without any window.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace SnakeHud
{
    static partial class Frames
    {
        static int Background = 0x2A2A2D;        // the title bar in the design picture
        const double PictureHeight = 44;         // a little more than the 32 px window

        class Picture
        {
            public Skin Skin; public Snake Snake; public double Scale;
            public Renderer Renderer = new Renderer();
        }

        static SnakeKind kind;

        static Picture Make(List<Band> bands, double scale, double width)
        {
            Picture p = new Picture();
            p.Scale = scale;
            using (TextPainter text = new TextPainter())
            {
                Body body = new Body(bands, text, kind);
                p.Skin = new Skin(body, text, 2 * scale, bands.Count > 0);
                p.Snake = new Snake(body, width, 0, 7);
            }
            p.Snake.RestsAllowed = false;
            return p;
        }

        static List<Band> List(params Band[] b) { return new List<Band>(b); }

        static List<Band> Three()
        {
            return List(new Band("Tron HUD", State.Working, 0.16), new Band("BOM", State.Working, 0.27), new Band("CAM", State.Working, 0.26));
        }

        public static int Run(Options o)
        {
            Directory.CreateDirectory(o.Frames);
            kind = Skins.All[Math.Max(0, Skins.Index(o.SkinName))];
            double width = o.Width > 0 ? o.Width : 1707;
            double scale = o.Scale > 0 ? o.Scale : Screen.Pick(Settings.Load(Path.Combine(o.BaseDir, Cfg.SettingsFile)).X).Scale;
            string want = o.Scene;
            int made = 0;
            Rows rows = new Rows();
            string tag = o.Scale > 0 ? "_" + (int)Math.Round(o.Scale * 100) : "";

            Action<Picture, string> save = delegate(Picture p, string name)
            {
                Save(p, Path.Combine(o.Frames, name + tag + ".png"), PictureHeight, null, null);
                rows.Look(p.Snake, p.Skin, p.Scale);
                made++;
            };

            if (want == "all" || want == "flow")
            {
                Picture p = Make(Three(), scale, width);
                p.Snake.Place(600, -1); p.Snake.Tongue = 1;
                save(p, "flow_left");
                p.Snake.Place(1100, 1);
                save(p, "flow_right");
            }
            if (want == "all" || want == "turn")
            {
                Picture p = Make(Three(), scale, width);
                double[] past = { 60, 200 };          // head this far past the start of the half circle
                for (int i = 0; i < past.Length; i++)
                {
                    p.Snake.Place(520, -1);
                    p.Snake.Track.AppendTurn(p.Snake.D, 420);
                    p.Snake.D = p.Snake.Track.Bends[p.Snake.Track.Bends.Count - 1].From + past[i];
                    save(p, "turn_" + (i + 1));
                }
                p.Scale = scale;
            }
            if (want == "all" || want == "states")
            {
                Picture p = Make(Three(), scale, width);
                p.Snake.Place(600, -1); p.Snake.Tongue = 1; save(p, "state_working");
                p = Make(List(new Band("BOM needs you", State.Needs, 0.3), new Band("Tron HUD", State.Working, 0.16)), scale, width);
                p.Snake.Place(600, -1); p.Snake.Tongue = 1; p.Snake.Lift = 1; save(p, "state_needs");
                p = Make(List(new Band("CAM", State.Done, 0.3), new Band("Tron HUD", State.Working, 0.16)), scale, width);
                p.Snake.Place(600, -1); p.Snake.Tongue = 1; save(p, "state_done");
                p = Make(List(new Band("Tron HUD", State.Working, 0.16), new Band("#1641", State.Anti, 0), new Band("CAM", State.Working, 0.26)), scale, width);
                p.Snake.Place(600, -1); save(p, "state_anti");
                p = Make(List(new Band("! 1636 failed", State.Failed, 0), new Band("BOM", State.Working, 0.27)), scale, width);
                p.Snake.Place(600, -1); save(p, "state_failed");
                p = Make(List(new Band("BOM needs you", State.Needs, 0.3), new Band("! 1636 failed", State.Failed, 0), new Band("Tron HUD", State.Working, 0.16),
                    new Band("CAM", State.Working, 0.26), new Band("#1641", State.Anti, 0), new Band("Quote to PR", State.Done, 0), new Band("+2", State.More, 0)), scale, width);
                p.Snake.Place(600, -1); save(p, "state_more");
                p = Make(Board.NoData(), scale, width);
                p.Snake.Place(600, -1); save(p, "state_nodata");
                p = Make(List(new Band("! error", State.Failed, 0)), scale, width);
                p.Snake.Place(600, -1); save(p, "state_error");
            }
            if (want == "all" || want == "ctx90")
            {
                Picture p = Make(List(new Band("Tron HUD", State.Working, 0.16), new Band("BOM", State.Working, 0.90), new Band("CAM", State.Working, 0.26)), scale, width);
                p.Snake.Place(600, -1); save(p, "ctx90");
                p = Make(List(new Band("Tron HUD", State.Working, 0.97), new Band("BOM", State.Working, 1.0), new Band("CAM", State.Working, 1.0)), scale, width);
                p.Snake.Place(520, -1);
                p.Snake.Track.AppendTurn(p.Snake.D, 420);
                p.Snake.D = p.Snake.Track.Bends[0].From + 110;
                save(p, "ctx100_turn");
            }
            if (want == "all" || want == "sleep")
            {
                Picture p = Make(new List<Band>(), scale, width);
                save(p, "sleep");
            }
            if (want == "all" || want == "closeup")
            {
                Picture p = Make(List(new Band("Tron HUD", State.Working, 0.16), new Band("BOM", State.Working, 0.88), new Band("#1641", State.Anti, 0),
                    new Band("CAM", State.Working, 0.26)), o.Scale > 0 ? o.Scale : 4, width);
                p.Snake.Place(600, -1); p.Snake.Tongue = 1; save(p, "closeup_4x");
            }
            if (want == "all" || want == "dodge") made += Dodge(o, scale, width, tag);
            if (want == "v2") made += V2(o, scale);
            if (want == "skins") made += AllSkins(o, scale, width);
            if (want == "actions") made += Actions(o);
            if (want == "strip") { Strip(o, scale, "strip_startle", 1100, 200, 12); Strip(o, scale, "strip_slow", 90, 190, 24); made += 2; }
            if (want == "all" || want == "roam") made += Roaming(o, scale, tag);
            if (want == "all" || want == "panel")
            {
                Model m = Data.Load(want == "panel" ? o.Hud : Path.Combine(o.ExeDir, "test", "fixture_panel.json"));
                for (int all = 0; all < 2; all++)
                {
                    PanelContent content = PanelContent.From(m, m.T, all == 1, kind);
                    content.Picked = new int[] { Math.Max(0, Skins.Index(o.SkinName)), o.SizeName == null ? Cfg.Usual : Cfg.Percent(o.SizeName), 0, o.Names, 2, 3, 0, 0, 1, 1 };
                    SavePanel(content, Path.Combine(o.Frames, (all == 1 ? "panel_j" : "panel_h") + tag + ".png"), scale);
                    content.Open = true;
                    content.Hint = Cfg.BrainHints[2];
                    SavePanel(content, Path.Combine(o.Frames, (all == 1 ? "panel_j" : "panel_h") + "_open" + tag + ".png"), scale);
                    content.Picked[Choice.Move] = (int)Way.Corner;
                    content.Hint = Cfg.PanelWayHints[2];
                    SavePanel(content, Path.Combine(o.Frames, (all == 1 ? "panel_j" : "panel_h") + "_coil" + tag + ".png"), scale);
                    made += 3;
                }
            }

            Console.WriteLine("frames=" + made + " scale=" + scale + " painted_rows_y=" + rows.Text + " of 0.." + Cfg.Height);
            return made > 0 ? 0 : 1;
        }

        // every snake: all states at medium, real size, on a dark and a light background; head and neck four times that
        static int AllSkins(Options o, double scale, double width)
        {
            int made = 0;
            foreach (SnakeKind k in Skins.All)
            {
                kind = k;
                List<Band> states = List(new Band("BOM needs you", State.Needs, 0.3), new Band("Tron HUD", State.Working, 0.16),
                    new Band("CAM", State.Done, 0), new Band("#1641", State.Anti, 0), new Band("! 1636 failed", State.Failed, 0));
                Picture p = Make(states, scale * Cfg.Sizes[Cfg.SizeDefault], width);
                p.Snake.Place(600, -1); p.Snake.Tongue = 1;
                Background = 0x1E1E1E; Save(p, Path.Combine(o.Frames, "skin_" + k.Key + "_dark.png"), PictureHeight, null, null);
                Background = 0xF3F3F3; Save(p, Path.Combine(o.Frames, "skin_" + k.Key + "_light.png"), PictureHeight, null, null);
                Background = 0x2A2A2D;
                p = Make(List(new Band("BOM", State.Working, 0.16)), scale * Cfg.Sizes[Cfg.SizeDefault] * 4, width);
                p.Snake.Place(600, -1); p.Snake.Tongue = 1;
                Save(p, Path.Combine(o.Frames, "head_" + k.Key + ".png"), Cfg.Height, null, new double[] { 589, 660 });
                made += 3;
            }
            return made;
        }

        // one picture every 80 ms while the mouse comes at the middle of a roaming snake from below
        static unsafe void Strip(Options o, double scale, string name, double speed, double from, int count)
        {
            Picture p = Make(Three(), scale, 1400);
            using (TextPainter text = new TextPainter()) p.Skin = new Skin(p.Snake.Body, text, scale * 1.6 * 1.5, true);
            Snake s = p.Snake;
            s.X0 = 0; s.Y0 = 0; s.X1 = 1400; s.Y1 = 800; s.Size = 1.5; s.RestsAllowed = false;
            s.Way = Way.Roam;
            Cursor mouse = new Cursor();
            Snake.CursorSource source = delegate(double now) { return mouse; };
            s.PlaceOut(850, 330, Math.PI);
            double t = 0;
            for (; t < 1.5; t += 1.0 / 60) s.Update(t, source);
            Point aim = s.At(s.Body.Length * 0.4);
            double left = 0, top = 0;
            int w = (int)(1400 * scale), h = (int)(640 * scale), sw = w / 2, sh = h / 2;            // the whole area, at half size
            using (Bitmap strip = new Bitmap(sw * 3, sh * ((count + 2) / 3), PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(strip))
            {
                double dist = from, start = t;
                for (int n = 0; n < count; n++)
                {
                    for (double end = t + 0.08; t < end - 1e-9; t += 1.0 / 100)
                    {
                        dist = Math.Max(10, dist - speed / 100);
                        mouse = new Cursor(aim.X, aim.Y + dist);
                        s.Update(t, source);
                    }
                    uint[] buffer = new uint[w * h];
                    fixed (uint* bits = buffer) p.Renderer.Draw(bits, w, w, h, s, p.Skin, left, scale, top);
                    Background = 0x2A2A2D;
                    Flatten(buffer);
                    fixed (uint* bits = buffer)
                    using (Bitmap one = new Bitmap(w, h, w * 4, PixelFormat.Format32bppArgb, (IntPtr)bits))
                    {
                        int x = (n % 3) * sw, y = (n / 3) * sh;
                        g.DrawImage(one, x, y, sw, sh);
                        float cx = x + (float)((mouse.X - left) * scale / 2), cy = y + (float)((mouse.Y - top) * scale / 2);
                        g.FillPolygon(Brushes.White, new PointF[] { new PointF(cx, cy), new PointF(cx, cy + 16), new PointF(cx + 11, cy + 11) });
                        g.DrawRectangle(Pens.Gray, x, y, sw, sh);
                        using (Font f = new Font("Arial", 11)) g.DrawString(((t - start) * 1000).ToString("0") + " ms  " + s.Mode, f, Brushes.Yellow, x + 4, y + 4);
                    }
                }
                strip.Save(Path.Combine(o.Frames, name + ".png"), ImageFormat.Png);
            }
            Console.WriteLine(Path.Combine(o.Frames, name + ".png"));
        }

        // the real roaming code: on a curve, at medium, on a light and a dark background
        static int Roaming(Options o, double scale, string tag)
        {
            Picture p = Make(Three(), scale, 1200);
            p.Skin = null;
            using (TextPainter text = new TextPainter())
                p.Skin = new Skin(p.Snake.Body, text, scale * 1.6 * Cfg.Sizes[Cfg.SizeDefault], true);
            Snake s = p.Snake;
            s.X0 = 0; s.Y0 = 0; s.X1 = 1200; s.Y1 = 500; s.Size = Cfg.Sizes[Cfg.SizeDefault];
            s.RestsAllowed = false;
            s.Way = Way.Roam;
            Snake.CursorSource none = delegate(double now) { return new Cursor(); };
            double t = 0;
            for (; t < 14; t += 1.0 / 30) s.Update(t, none);
            // on until it is in a bend
            for (; t < 120; t += 1.0 / 30)
            {
                s.Update(t, none);
                double a, b, c, d;
                s.Bounds(out a, out b, out c, out d);
                if (d - c > 75 && d - c < 130) break;
            }
            Background = 0x2A2A2D;
            SaveOut(p, Path.Combine(o.Frames, "roam_curve" + tag + ".png"));
            return 1;
        }

        static unsafe void SaveOut(Picture p, string path)
        {
            double k = p.Scale, a, b, c, d;
            p.Snake.Bounds(out a, out b, out c, out d);
            a -= 30; b += 30; c -= 30; d += 30;
            int w = (int)Math.Ceiling((b - a) * k), h = (int)Math.Ceiling((d - c) * k);
            uint[] buffer = new uint[w * h];
            fixed (uint* bits = buffer) p.Renderer.Draw(bits, w, w, h, p.Snake, p.Skin, a, k, c);
            Flatten(buffer);
            fixed (uint* bits = buffer)
            using (Bitmap bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppArgb, (IntPtr)bits)) bmp.Save(path, ImageFormat.Png);
            Console.WriteLine(path);
        }

        static void Flatten(uint[] buffer)
        {
            for (int i = 0; i < buffer.Length; i++)
            {
                uint s = buffer[i];
                uint keep = 255 - (s >> 24);
                uint r = ((s >> 16) & 255) + (uint)((Background >> 16) & 255) * keep / 255;
                uint g = ((s >> 8) & 255) + (uint)((Background >> 8) & 255) * keep / 255;
                uint bl = (s & 255) + (uint)(Background & 255) * keep / 255;
                buffer[i] = 0xFF000000u | (Math.Min(r, 255u) << 16) | (Math.Min(g, 255u) << 8) | Math.Min(bl, 255u);
            }
        }

        static void SavePanel(PanelContent c, string path, double k)
        {
            int w = (int)Math.Round(Cfg.PanelWidth * k), h = (int)Math.Round(c.FullHeight * k);
            using (Native.Dib dib = new Native.Dib(w, h))
            {
                PanelPainter.Paint(dib.Bits, w, h, k, c, 0, null);
                using (Bitmap bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, dib.Bits)) bmp.Save(path, ImageFormat.Png);
            }
            Console.WriteLine(path);
        }

        // the real movement code with a cursor that arrives from below onto the snake
        static int Dodge(Options o, double scale, double width, string tag)
        {
            Picture p = Make(Three(), scale, width);
            p.Snake.Place(700, -1);
            Cursor cursor = new Cursor(980, 110);
            Snake.CursorSource source = delegate(double now) { return cursor; };
            p.Snake.Update(0, source);
            double a, b;
            p.Snake.Extent(out a, out b);
            double[] view = { a - 420, b + 120 };       // wide enough to see where it slides to
            Save(p, Path.Combine(o.Frames, "dodge_1_before" + tag + ".png"), 130, cursor, view);
            cursor = new Cursor(a + (b - a) * 0.62, 24);
            double t = 1;
            p.Snake.Update(t, source);
            for (; t < 1.09; t += 1.0 / 60) p.Snake.Update(t, source);
            Save(p, Path.Combine(o.Frames, "dodge_2_during" + tag + ".png"), 130, cursor, view);
            for (; t < 1.7; t += 1.0 / 60) p.Snake.Update(t, source);
            Save(p, Path.Combine(o.Frames, "dodge_3_after" + tag + ".png"), 130, cursor, view);

            // no room on either side: a narrow screen, so it slips up over the edge
            Picture n = Make(Three(), scale, 520);
            n.Snake.Place(80, -1);
            cursor = new Cursor(260, 24);
            for (double u = 0; u < 0.1; u += 1.0 / 60) n.Snake.Update(u, source);
            double[] all = { 0, 520 };
            Save(n, Path.Combine(o.Frames, "slipup_1" + tag + ".png"), 130, cursor, all);
            return 4;
        }

        static unsafe void Save(Picture p, string path, double pictureHeight, Cursor? cursor, double[] view)
        {
            double k = p.Scale, a, b;
            p.Snake.Extent(out a, out b);
            double left = view != null ? view[0] : a - 24, right = view != null ? view[1] : b + 24;
            int w = (int)Math.Ceiling((right - left) * k), h = (int)Math.Ceiling(pictureHeight * k), sh = (int)Math.Ceiling(Cfg.Height * k);
            uint[] buffer = new uint[w * h];
            fixed (uint* bits = buffer) p.Renderer.Draw(bits, w, w, sh, p.Snake, p.Skin, left, k);
            Flatten(buffer);
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                for (int y = 0; y < h; y++)
                    fixed (uint* row = &buffer[y * w])
                    {
                        uint* to = (uint*)((byte*)data.Scan0 + y * data.Stride);
                        for (int x = 0; x < w; x++) to[x] = row[x];
                    }
                bmp.UnlockBits(data);
                if (cursor.HasValue && cursor.Value.Present)
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        float[,] arrow = { { 0, 0 }, { 0, 16.5f }, { 3.9f, 12.9f }, { 6.6f, 18.8f }, { 9.2f, 17.6f }, { 6.6f, 11.9f }, { 11.8f, 11.9f } };
                        PointF[] pts = new PointF[7];
                        for (int i = 0; i < 7; i++)
                            pts[i] = new PointF((float)((cursor.Value.X - left + arrow[i, 0]) * k), (float)((cursor.Value.Y + arrow[i, 1]) * k));
                        g.FillPolygon(Brushes.White, pts);
                        using (Pen pen = new Pen(Color.Black, (float)k)) g.DrawPolygon(pen, pts);
                    }
                bmp.Save(path, ImageFormat.Png);
            }
            Console.WriteLine(path);
        }
    }
}
