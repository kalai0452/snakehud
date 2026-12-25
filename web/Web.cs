// The browser side of the snake: what Window.cs, Text.cs and Program.cs do on Windows. The snake itself is ../snake.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices.JavaScript;

namespace SnakeHud
{
    static partial class Js
    {
        [JSImport("measure", "main")] public static partial double Measure(string text, double em);
        [JSImport("mask", "main")] [return: JSMarshalAs<JSType.Array<JSType.Number>>] public static partial byte[] Mask(string text, double em, int w, int h, double x, double baseline);
        [JSImport("present", "main")] public static partial void Present([JSMarshalAs<JSType.MemoryView>] Span<byte> rgba, int x, int y, int w, int h);
    }

    // the same class as Text.cs, lettering with a canvas instead of GDI
    class TextPainter : IDisposable
    {
        public readonly string Face = Cfg.Fonts[0];
        public readonly double Size, Em;

        public TextPainter(int percent = Cfg.Usual) { Size = percent / 100.0; Em = Cfg.NamePx * Size; }

        public double Width(string s) { return Js.Measure(s, Em * 8) / 8; }

        public float[] Mask(string s, double scale, int w, int h, double x0, double cy)
        {
            double em = Em * scale;
            byte[] a = Js.Mask(s, em, w, h, x0, cy + 0.355 * em);
            float[] m = new float[w * h];
            for (int i = 0; i < m.Length; i++) m[i] = a[i] / 255f;
            return m;
        }

        public void Dispose() { }
    }

    static partial class Api
    {
        static readonly string[] Names = { "Web app", "API tests", "Docs" };
        static readonly State[] states = { State.Working, State.Working, State.Working };
        static readonly Renderer renderer = new Renderer();
        static Snake snake;
        static Skin skin;
        static int skinAt = Skins.Index("viper"), size = 100, names = 100, brain = 2, seed = 7, way = 0, corner = 3;
        static bool smooth, calm = true;                // calm: rest in the corner until a session needs you, as on the desktop
        static double width = 1280, height = 720, ratio = 1, bakedR, clock;
        static Cursor cursor;
        static uint[] buffer = new uint[0];
        static byte[] rgba = new byte[0];

        [JSExport]
        public static void Start(string fly, double w, double h, double dpr, int s)
        {
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fly.txt"), fly);
            width = w; height = h; ratio = dpr; seed = s;
            Build();
        }

        static List<Band> Roster()
        {
            List<Band> list = new List<Band>();
            for (int i = 0; i < Names.Length; i++) list.Add(new Band(Names[i], states[i], 0.2 + 0.15 * i));
            return list;
        }

        static void Apply()
        {
            bool needed = Array.IndexOf(states, State.Needs) >= 0;
            Way want = calm && !needed ? Way.Corner : (Way)way;
            if (snake.Way != want) snake.Way = want;
        }

        static double SkinR { get { return ratio * (snake != null && snake.Out && !snake.GoingHome ? Math.Max(2, 1.3 * snake.Size) : 2); } }

        static void Bake(Body body, TextPainter text)
        {
            bakedR = SkinR;
            skin = new Skin(body, text, bakedR, true, true);
        }

        static void Build()
        {
            using (TextPainter text = new TextPainter(names))
            {
                Body body = new Body(Roster(), text, Skins.All[skinAt]);
                if (snake == null)
                {
                    snake = new Snake(body, width, clock, seed);
                    Area();
                    UseBrain();
                    snake.Size = Cfg.SizeOf(size);
                    snake.Corner = corner;
                    snake.Smooth = smooth;
                    Apply();
                }
                else { Area(); snake.SetBody(body, clock); }
                Bake(body, text);
            }
        }

        static void Area() { snake.ScreenW = width; snake.X0 = 0; snake.Y0 = 0; snake.X1 = width; snake.Y1 = height; }

        static void UseBrain()
        {
            snake.Cpg = brain == 2 ? new Cpg(seed) : null;
            snake.Fly = brain == 1 ? Brain.Load(seed) : null;
        }

        [JSExport]
        public static void Resize(double w, double h, double dpr)
        {
            width = w; height = h; ratio = dpr;
            Point head = snake.At(0);
            if (head.X > w || head.Y > h) snake = null;          // the window shrank past it: it comes in again
            else Area();
            Build();
        }

        // value: what the panel sends; steps for size and names are the desktop's
        [JSExport]
        public static int Set(string key, int value)
        {
            if (key == "skin") { skinAt = value; Build(); }
            else if (key == "size") { size = Cfg.Stepped(size, value, Cfg.SizeMin, Cfg.SizeMax); snake.Size = Cfg.SizeOf(size); return size; }
            else if (key == "names") { names = Cfg.Stepped(names, value, Cfg.NamesMin, Cfg.NamesMax); Build(); return names; }
            else if (key == "move") { way = value; Apply(); }
            else if (key == "calm") { calm = value == 1; Apply(); }
            else if (key == "smooth") { smooth = value == 1; snake.Smooth = smooth; }
            else if (key == "brain") { brain = value; UseBrain(); }
            else if (key == "corner") { corner = value; if (!calm) way = 4; snake.Corner = value; snake.Way = Way.Still; Apply(); }
            return value;
        }

        [JSExport]
        public static void Sessions(int a, int b, int c) { states[0] = (State)a; states[1] = (State)b; states[2] = (State)c; Build(); Apply(); }

        [JSExport]
        public static int StateNumber(string name) { return (int)Enum.Parse(typeof(State), name); }

        [JSExport]
        public static string Skins_() { List<string> l = new List<string>(); foreach (SnakeKind k in Skins.All) l.Add(k.Name + "|" + k.Working.ToString("x6")); return string.Join(";", l); }

        [JSExport]
        public static void Pointer(double x, double y, bool present) { cursor = present ? new Cursor(x, y) : new Cursor(); }

        static readonly Snake.CursorSource source = delegate(double now) { return cursor; };

        [JSExport]
        public static unsafe void Frame(double now)
        {
            clock = now;
            snake.Update(now, source);
            if (Math.Abs(SkinR - bakedR) > 0.01) using (TextPainter text = new TextPainter(names)) Bake(snake.Body, text);

            // only the box around the snake is drawn
            double l = 1e9, t = 1e9, r = -1e9, b = -1e9, pad = 40 + 30 * Math.Max(1, snake.Size);
            for (double s = -Cfg.SkinEnd; s <= snake.Body.Length + 8; s += 8)
            {
                Point p = snake.At(Math.Min(s, snake.Body.Length + Cfg.SkinEnd));
                l = Math.Min(l, p.X); r = Math.Max(r, p.X); t = Math.Min(t, p.Y); b = Math.Max(b, p.Y);
            }
            int x0 = (int)Math.Floor(Math.Max(0, l - pad) * ratio), y0 = (int)Math.Floor(Math.Max(0, t - pad) * ratio);
            int x1 = (int)Math.Ceiling(Math.Min(width, r + pad) * ratio), y1 = (int)Math.Ceiling(Math.Min(height, b + pad) * ratio);
            int w = x1 - x0, h = y1 - y0;
            if (w <= 0 || h <= 0) { Js.Present(Span<byte>.Empty, 0, 0, 0, 0); return; }
            if (buffer.Length < w * h) { buffer = new uint[w * h * 3 / 2]; rgba = new byte[buffer.Length * 4]; }
            Array.Clear(buffer, 0, w * h);
            fixed (uint* bits = buffer) renderer.Draw(bits, w, w, h, snake, skin, x0 / ratio, ratio, y0 / ratio);

            for (int i = 0, o = 0; i < w * h; i++, o += 4)        // premultiplied BGRA to the canvas's RGBA
            {
                uint c = buffer[i], a = c >> 24;
                if (a == 0) { rgba[o + 3] = 0; continue; }
                rgba[o] = (byte)Math.Min(255, ((c >> 16) & 255) * 255 / a);
                rgba[o + 1] = (byte)Math.Min(255, ((c >> 8) & 255) * 255 / a);
                rgba[o + 2] = (byte)Math.Min(255, (c & 255) * 255 / a);
                rgba[o + 3] = (byte)a;
            }
            Js.Present(rgba.AsSpan(0, w * h * 4), x0, y0, w, h);
        }

        [JSExport]
        public static string Trace_() { using (TextPainter text = new TextPainter()) return Trace.Run(text); }

        [JSExport]
        public static string Where()
        {
            Point p = snake.At(0);
            return p.X.ToString("0.0", CultureInfo.InvariantCulture) + "," + p.Y.ToString("0.0", CultureInfo.InvariantCulture) + " len=" + snake.Body.Length.ToString("0.0", CultureInfo.InvariantCulture) + " " + snake.Mode;
        }
    }

    // a page is one screen; Cross.cs (more than one) only needs the shape of Screens.cs
    class Screen { public int Left, Top, Width, WorkLeft, WorkTop, WorkRight, WorkBottom; public double Scale, LogicalWidth; }

    static class Program { static void Main() { } }
}
