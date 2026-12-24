// --frames <dir> --scene actions: one sheet of pictures for each thing the snake does, with the Snake CPG brain.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace SnakeHud
{
    static partial class Frames
    {
        const int AreaW = 900, AreaH = 500;

        class Stage
        {
            public Picture P; public Snake S; public Cursor Mouse; public double T;
            public void Run(double seconds) { for (double end = T + seconds; T < end - 1e-9; ) { T += 1.0 / 60; Snake.CursorSource src = delegate(double now) { return Mouse; }; S.Update(T, src); } }
        }

        static Stage New(List<Band> bands, double size, Way way, double x, double y, double heading)
        {
            Stage a = new Stage();
            a.P = Make(bands, 1, AreaW);
            using (TextPainter text = new TextPainter()) a.P.Skin = new Skin(a.P.Snake.Body, text, 1.6 * size, true);
            a.S = a.P.Snake;
            a.S.Cpg = new Cpg(3);
            a.S.X0 = 0; a.S.Y0 = 0; a.S.X1 = AreaW; a.S.Y1 = AreaH; a.S.Size = size; a.S.RestsAllowed = false;
            a.S.Way = way;
            a.S.PlaceOut(x, y, heading);
            return a;
        }

        static unsafe void Shot(Graphics g, int cell, Stage a, string caption)
        {
            int cx = (cell % 2) * AreaW, cy = 48 + (cell / 2) * AreaH;
            uint[] buffer = new uint[AreaW * AreaH];
            fixed (uint* bits = buffer) a.P.Renderer.Draw(bits, AreaW, AreaW, AreaH, a.S, a.P.Skin, 0, 1, 0);
            Background = 0x2A2A2D;
            Flatten(buffer);
            fixed (uint* bits = buffer)
            using (Bitmap one = new Bitmap(AreaW, AreaH, AreaW * 4, PixelFormat.Format32bppArgb, (IntPtr)bits))
                g.DrawImageUnscaled(one, cx, cy);
            if (a.Mouse.Present)
            {
                float mx = cx + (float)a.Mouse.X, my = cy + (float)a.Mouse.Y;
                PointF[] arrow = { new PointF(mx, my), new PointF(mx, my + 24), new PointF(mx + 6, my + 18), new PointF(mx + 17, my + 17) };
                g.FillPolygon(Brushes.White, arrow);
                g.DrawPolygon(Pens.Black, arrow);
            }
            g.DrawRectangle(Pens.Gray, cx, cy, AreaW - 1, AreaH - 1);
            using (Font f = new Font("Segoe UI", 15, FontStyle.Bold)) g.DrawString(caption, f, Brushes.Gold, cx + 10, cy + 8);
        }

        static void Sheet(Options o, string name, string title, Action<Graphics> draw)
        {
            using (Bitmap sheet = new Bitmap(AreaW * 2, 48 + AreaH * 2, PixelFormat.Format32bppArgb))
            using (Graphics g = Graphics.FromImage(sheet))
            {
                g.Clear(Color.FromArgb(0x17, 0x13, 0x0F));
                using (Font f = new Font("Segoe UI", 15, FontStyle.Bold)) g.DrawString(title, f, Brushes.White, 10, 5);
                draw(g);
                sheet.Save(Path.Combine(o.Frames, name + ".png"), ImageFormat.Png);
            }
            Console.WriteLine(Path.Combine(o.Frames, name + ".png"));
        }

        static int Actions(Options o)
        {
            kind = Skins.All[Skins.Index("viper")];
            Sheet(o, "1_colours_and_states", "What each part means: only 'needs you' has its own colour", delegate(Graphics g)
            {
                string[] captions = { "Two sessions working", "A session NEEDS YOU (amber): it stays out, alert", "Finished (tick) and an anti task (#)", "A failed task (starts with !)" };
                List<Band>[] sets = {
                    List(new Band("Tron HUD", State.Working, 0.2), new Band("BOM", State.Working, 0.5)),
                    List(new Band("BOM needs you", State.Needs, 0.3), new Band("Tron HUD", State.Working, 0.2)),
                    List(new Band("CAM", State.Done, 0), new Band("#1641", State.Anti, 0)),
                    List(new Band("! 1693 failed", State.Failed, 0), new Band("Tron HUD", State.Working, 0.2)) };
                for (int i = 0; i < 4; i++)
                {
                    Stage a = New(List(new Band("Tron HUD", State.Working, 0.2)), 1.5, Way.Roam, 600, 260, Math.PI);
                    a.Run(3);
                    Body body;
                    using (TextPainter text = new TextPainter()) { body = new Body(sets[i], text, kind); a.P.Skin = new Skin(body, text, 2.4, true); }
                    a.S.SetBody(body, a.T);
                    a.Run(2);
                    Shot(g, i, a, captions[i]);
                }
            });
            Sheet(o, "2_roaming", "Roaming: long lazy curves, head held steady, wave running to the tail", delegate(Graphics g)
            {
                Stage a = New(Three(), 1.5, Way.Roam, 650, 250, Math.PI);
                for (int i = 0; i < 4; i++) { a.Run(i == 0 ? 6 : 4); Shot(g, i, a, (i == 0 ? "start" : "+" + 4 * i + " s")); }
            });
            Sheet(o, "3_pointer_on_body", "Pointer eased onto the body: it bows aside so you can click behind", delegate(Graphics g)
            {
                Stage a = New(Three(), 1.5, Way.Roam, 780, 260, Math.PI);
                a.Run(13);
                Point aim = a.S.At(a.S.Body.Length * 0.5);
                string[] captions = { "pointer coming", "arriving", "on the spot: the body has bowed", "a moment later" };
                double[] gap = { 130, 60, 0, 0 };
                for (int i = 0; i < 4; i++)
                {
                    double from = i == 0 ? 200 : gap[i - 1];
                    for (int k = 1; k <= 30; k++) { a.Mouse = new Cursor(aim.X, aim.Y + from + (gap[i] - from) * k / 30); a.Run(1.0 / 60); }
                    Shot(g, i, a, captions[i]);
                }
            });
            Sheet(o, "4_fast_swipe_at_head", "Fast swipe at the head: it pulls back and bolts", delegate(Graphics g)
            {
                Stage a = New(Three(), 1.5, Way.Roam, 450, 260, Math.PI);
                a.Run(4);
                Point head = a.S.At(4);
                for (double d = 300; d > 0; d -= 18) { a.Mouse = new Cursor(head.X, head.Y + d); a.Run(1.0 / 60); }
                a.Mouse = new Cursor(head.X, head.Y);
                double[] later = { 0.02, 0.12, 0.2, 0.5 };
                string[] captions = { "startled", "+0.1 s", "+0.3 s", "+0.8 s" };
                for (int i = 0; i < 4; i++) { a.Run(later[i]); Shot(g, i, a, captions[i]); }
            });
            Sheet(o, "5_corner_coil", "Corner coil: goes to the corner, winds a spiral, lies still", delegate(Graphics g)
            {
                Stage a = New(Three(), 1.5, Way.Corner, 250, 180, 0);
                a.S.Corner = 3;
                double[] later = { 1.5, 3, 3.5, 12 };
                string[] captions = { "on the way", "arriving at the corner", "winding up", "coiled and resting" };
                for (int i = 0; i < 4; i++) { a.Run(later[i]); Shot(g, i, a, captions[i]); }
            });
            Sheet(o, "6_edge_patrol", "Edge patrol: hugs the screen edges, out of your work", delegate(Graphics g)
            {
                Stage a = New(Three(), 1.0, Way.Edge, 300, 80, 0);
                for (int i = 0; i < 4; i++) { a.Run(i == 0 ? 8 : 9); Shot(g, i, a, (i == 0 ? "start" : "+" + 9 * i + " s")); }
            });
            return 6;
        }
    }
}
