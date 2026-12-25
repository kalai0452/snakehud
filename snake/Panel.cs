// The details panel: a second layered window, opened by key. It takes clicks but never the focus.
// Drawn with System.Drawing only when it is opened, scrolled or new data arrives; everything is freed on close.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;

namespace SnakeHud
{
    class Row
    {
        public string Title, Sub, Right, Right2;
        public int Colour, RightColour;
        public bool Nested;
        public double Prog = -1;
        public Session Session;                 // double-click: its terminal tab
        public AntiTask Task;                   // double-click: its log
        public float Height { get { return Nested ? Cfg.PanelNestedRow : Cfg.PanelRow; } }
    }

    // one of the things that can be picked at the bottom of the panel
    class Choice
    {
        public const int Snake = 0, Size = 1, Move = 2, Names = 3, Brain = 4, Corner = 5, Toggle = 6, Motion = 7, Calm = 8, Mouse = 9;
        public static bool Pet;                  // no sessions to wait for
        public int Row, Index;                   // Size and Names: -1 smaller, 0 back to usual, 1 bigger
        public RectangleF Box;                   // within the choices area
        public string Name;

        // "Snake settings" alone when folded; open: the snakes three to a line, size of the snake and of its names, way of
        // moving, the corner (only for the coil or while resting), brain, and a line that explains what the mouse is on
        public static List<Choice> Layout(bool open, bool corners)
        {
            List<Choice> l = new List<Choice>();
            Add(l, Toggle, 0, open ? "Snake settings  \u25BE" : "Snake settings  \u25B8", 0, 0);
            l[0].Box = new RectangleF(16, 6, Cfg.PanelWidth - 162, Cfg.PanelChoiceLine - 4);
            Add(l, Toggle, 1, "Turn snake off", 0, 0);                     // always in sight, folded or not
            l[1].Box = new RectangleF(Cfg.PanelWidth - 136, 6, 120, Cfg.PanelChoiceLine - 4);
            if (!open) return l;
            for (int i = 0; i < Skins.All.Length; i++) Add(l, Snake, i, Skins.All[i].Name, i % 3, 1 + i / 3);
            int line = 1 + (Skins.All.Length + 2) / 3;
            foreach (int row in new int[] { Size, Names })
            {
                Add(l, row, -1, "\u2212  smaller", 0, line);
                Add(l, row, 0, "", 1, line);
                Add(l, row, 1, "+  bigger", 2, line++);
            }
            if (!Pet)
            {
                Add(l, Calm, 1, "Until needed", 0, line);
                Add(l, Calm, 0, "Always", 1, line++);
            }
            for (int i = 0; i < Cfg.PanelWays.Length; i++) Add(l, Move, Cfg.PanelWays[i], Cfg.PanelWayNames[i], i, line);
            line++;
            if (corners)
            {
                for (int i = 0; i < Cfg.CornerNames.Length; i++)
                {
                    Add(l, Corner, i, Cfg.CornerNames[i], i, line);
                    l[l.Count - 1].Box = new RectangleF(62 + i * 89, 6 + line * Cfg.PanelChoiceLine, 84, Cfg.PanelChoiceLine - 4);
                }
                line++;
            }
            for (int i = 0; i < Cfg.MotionNames.Length; i++) Add(l, Motion, i, Cfg.MotionNames[i], i, line);
            line++;
            Add(l, Mouse, 1, "Dodge", 0, line);
            Add(l, Mouse, 0, "Ignore", 1, line);
            line++;
            for (int i = 0; i < Cfg.BrainNames.Length; i++) Add(l, Brain, i, Cfg.BrainNames[i], i, line);
            return l;
        }

        public static string Hint(Choice c)
        {
            if (c == null) return null;
            if (c.Row == Move) return Cfg.PanelWayHints[Array.IndexOf(Cfg.PanelWays, c.Index)];
            if (c.Row == Calm) return Cfg.CalmHints[c.Index];
            if (c.Row == Mouse) return Cfg.MouseHints[c.Index];
            if (c.Row == Motion) return Cfg.MotionHints[c.Index];
            return c.Row == Brain ? Cfg.BrainHints[c.Index] : null;
        }

        static void Add(List<Choice> l, int row, int index, string name, int column, int line)
        {
            Choice c = new Choice();
            c.Row = row; c.Index = index; c.Name = name;
            c.Box = new RectangleF(62 + column * 118, 6 + line * Cfg.PanelChoiceLine, 112, Cfg.PanelChoiceLine - 4);
            l.Add(c);
        }

        public static float HeightOf(bool open, bool corners)
        {
            if (!open) return 10 + Cfg.PanelChoiceLine;
            // toggle, snakes, size, names, out, move, motion, mouse, brain, hint; one more for the corners
            return 10 + ((Skins.All.Length + 2) / 3 + 9 + (corners ? 1 : 0)) * Cfg.PanelChoiceLine;
        }
    }

    // what the panel says; no drawing here
    class PanelContent
    {
        public int[] Picked = { 0, Cfg.Usual, 0, Cfg.Usual, 0, 3, 0, 0, 0, 1 };   // snake, size in percent, way, names in percent, brain, corner, -, motion, calm
        public bool Open;                                           // the settings are unfolded
        public string Hint;                                         // about what the mouse is on
        public bool Corners { get { return Picked[Choice.Move] == (int)Way.Corner || Picked[Choice.Calm] == 1; } }
        public List<Choice> Choices { get { return Choice.Layout(Open, Corners); } }
        public float ChoicesHeight { get { return Choice.HeightOf(Open, Corners); } }
        int anti = Cfg.PanelAnti, antiInk = Cfg.PanelAntiInk;
        public string Headline = "no data";
        public double Use5 = -1, UseWeek = -1;
        public readonly List<Row> Rows = new List<Row>();
        public int AntiInk { get { return antiInk; } }
        public bool All;

        static string K(double n)
        {
            if (n >= 1e6) return (n / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + "M";
            if (n >= 1000) return Math.Round(n / 1000).ToString(CultureInfo.InvariantCulture) + "k";
            return Math.Round(n).ToString(CultureInfo.InvariantCulture);
        }

        static string Minutes(double seconds)
        {
            int m = (int)(seconds / 60);
            if (m < 1) return "<1 min";
            return m < 60 ? m + " min" : (m / 60) + " h " + (m % 60) + " min";
        }

        static int Rank(Session s, double late)
        {
            if (s.Auto) return 4;
            State? st = Board.StateOf(s, late);
            return st == State.Needs ? 0 : st == State.Working ? 1 : st == State.Done ? 2 : 3;
        }

        // m == null: no data (never show old data as live)
        public static PanelContent From(Model m, double now, bool all, SnakeKind kind = null)
        {
            PanelContent c = new PanelContent();
            if (kind != null && kind.Anti != Cfg.Anti) { c.anti = kind.PanelAnti; c.antiInk = kind.PanelAntiInk; }
            c.All = all;
            if (m == null) return c;
            double late = Math.Max(0, now - m.T);
            if (late > Cfg.StaleSeconds) return c;
            c.Use5 = m.Use5; c.UseWeek = m.UseWeek;

            int working = 0, waiting = 0;
            foreach (Session s in m.Sessions)
            {
                if (s.Auto) continue;
                State? st = Board.StateOf(s, late);
                if (st == State.Working) working++;
                else if (st == State.Needs) waiting++;
            }
            c.Headline = working + " working, " + waiting + " waiting for you";

            List<AntiTask> tasks = new List<AntiTask>();
            foreach (AntiTask a in m.Tasks)
                if (all || a.Status == "running" || a.Bad || (a.Background && a.Status != "done") || Board.StateOf(a, late) == State.Done) tasks.Add(a);

            HashSet<AntiTask> nested = new HashSet<AntiTask>();
            for (int rank = 0; rank <= 4; rank++)
                foreach (Session s in m.Sessions)
                {
                    if (Rank(s, late) != rank || (rank >= 3 && !all)) continue;
                    c.Rows.Add(SessionRow(s, late));
                    foreach (AntiTask a in tasks)
                        if (!a.Bad && a.Owner == s.Id) { c.Rows.Add(NestedRow(a, late)); nested.Add(a); }
                }
            foreach (AntiTask a in tasks) if (a.Bad) c.Rows.Add(TaskRow(a, m.T, late));
            foreach (AntiTask a in tasks) if (!a.Bad && !nested.Contains(a)) c.Rows.Add(TaskRow(a, m.T, late));
            c.Recolour();
            return c;
        }

        static Row SessionRow(Session s, double late)
        {
            Row r = new Row();
            r.Session = s;
            r.Title = s.Title;
            r.Sub = (s.Proj.Length > 0 ? s.Proj + "  \u00B7  " : "") + K(s.Fresh) + " in, " + K(s.Out) + " out";
            State? st = Board.StateOf(s, late);
            string since = s.Since > 0 ? " " + Minutes(s.Since + late) : "";
            if (st == State.Needs) { r.Right = "needs you" + since; r.Colour = r.RightColour = Cfg.Needs; }
            else if (st == State.Working) { r.Right = "working" + since; r.Colour = Cfg.PanelWorking; r.RightColour = Cfg.PanelWorkingInk; }
            else if (st == State.Done) { r.Right = "finished"; r.Colour = Cfg.PanelDone; r.RightColour = Cfg.PanelDoneInk; }
            else { r.Right = "idle " + Minutes(s.Age + late); r.Colour = Cfg.PanelIdle; r.RightColour = Cfg.PanelMuted; }
            if (s.Auto) r.Right = "auto, " + r.Right;
            if (s.Ctx >= 0) r.Right2 = Math.Round(s.Ctx).ToString(CultureInfo.InvariantCulture) + "% full";
            return r;
        }

        static string TaskTitle(AntiTask a) { return a.Kind == "task" || a.Kind == "" ? "#" + a.Id + " " + a.Title : a.Title; }

        static Row NestedRow(AntiTask a, double late)
        {
            Row r = new Row();
            r.Task = a; r.Nested = true;
            r.Title = TaskTitle(a);
            r.Prog = a.Status == "done" ? 1 : Math.Max(0, a.Prog);
            r.Right = a.Status == "running" ? Minutes(a.Elapsed + late) : a.Status == "idle" ? "idle" : "done";
            r.Colour = a.Status == "done" ? Cfg.PanelDone : Cfg.PanelAnti;
            r.RightColour = a.Status == "done" ? Cfg.PanelDoneInk : Cfg.PanelMuted;
            return r;
        }

        static Row TaskRow(AntiTask a, double t, double late)
        {
            Row r = new Row();
            r.Task = a;
            r.Title = TaskTitle(a);
            r.Right2 = "anti, account " + a.Acct;
            r.Sub = a.Last;
            if (a.Bad)
            {
                DateTime when = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(t - a.Age).ToLocalTime();
                r.Right = a.Status + " " + when.ToString("HH:mm", CultureInfo.InvariantCulture);
                if (a.Auth) r.Sub = "not logged in";
                else if (a.Quota) r.Sub = "quota finished";
                r.Colour = r.RightColour = Cfg.FailedInk;
            }
            else if (a.Status == "running") { r.Right = "running " + Minutes(a.Elapsed + late); r.Colour = Cfg.PanelAnti; r.RightColour = Cfg.PanelAntiInk; }
            else if (a.Status == "done") { r.Right = "done"; r.Colour = Cfg.PanelDone; r.RightColour = Cfg.PanelDoneInk; }
            else { r.Right = a.Status; r.Colour = Cfg.PanelIdle; r.RightColour = Cfg.PanelMuted; }
            return r;
        }

        public float ListHeight
        {
            get
            {
                if (Rows.Count == 0) return Cfg.PanelRow;
                float h = 0;
                foreach (Row r in Rows) h += r.Height;
                return h;
            }
        }

        public float FullHeight { get { return Cfg.PanelHeader + ListHeight + ChoicesHeight + Cfg.PanelFooter; } }

        // the anti-task colour of the chosen snake
        void Recolour()
        {
            foreach (Row r in Rows)
            {
                if (r.Colour == Cfg.PanelAnti) r.Colour = anti;
                if (r.RightColour == Cfg.PanelAntiInk) r.RightColour = antiInk;
            }
        }
    }

    // logical px throughout; the Graphics is scaled to real pixels
    static class PanelPainter
    {
        static Color C(int rgb) { return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }

        static void Text(Graphics g, string s, Font f, int colour, float x, float y, float w, bool right)
        {
            if (string.IsNullOrEmpty(s) || w < 8) return;
            using (SolidBrush b = new SolidBrush(C(colour)))
            using (StringFormat fmt = new StringFormat(StringFormat.GenericTypographic))
            {
                fmt.FormatFlags |= StringFormatFlags.NoWrap;
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                if (right) fmt.Alignment = StringAlignment.Far;
                g.DrawString(s, f, b, new RectangleF(x, y, w, f.Size * 1.45f), fmt);
            }
        }

        static float Width(Graphics g, string s, Font f)
        {
            return string.IsNullOrEmpty(s) ? 0 : g.MeasureString(s, f, 1000, StringFormat.GenericTypographic).Width + 2;
        }

        static void Fill(Graphics g, int colour, float x, float y, float w, float h)
        {
            if (w <= 0) return;
            using (SolidBrush b = new SolidBrush(C(colour))) g.FillRectangle(b, x, y, w, h);
        }

        static void Pill(Graphics g, int colour, float x, float y, float w, float h)
        {
            if (w <= 0) return;
            using (GraphicsPath p = Rounded(x, y, w, h, Math.Min(w, h) / 2))
            using (SolidBrush b = new SolidBrush(C(colour))) g.FillPath(b, p);
        }

        static GraphicsPath Rounded(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = 2 * r;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Draw(Graphics g, PanelContent c, float height, float scroll, string note)
        {
            float w = Cfg.PanelWidth;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (GraphicsPath box = Rounded(0.5f, 0.5f, w - 1, height - 1, 10))
            using (SolidBrush back = new SolidBrush(C(Cfg.PanelBack)))
            using (Pen edge = new Pen(C(Cfg.PanelEdge), 1))
            using (Font head = new Font(Cfg.PanelFont, 17, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font title = new Font(Cfg.PanelFont, 14.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font small = new Font(Cfg.PanelFont, 12.5f, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.FillPath(back, box);
                g.DrawPath(edge, box);

                Text(g, c.Headline, head, Cfg.PanelText, 16, 18, w - 196, false);
                double[] use = { c.Use5, c.UseWeek };
                string[] label = { "5 h", "week" };
                for (int i = 0; i < 2; i++)
                {
                    float x = w - 172 + i * 84;
                    Text(g, label[i] + "  " + (use[i] < 0 ? "-" : Math.Round(use[i]) + "%"), small, Cfg.PanelMuted, x, 12, 80, false);
                    Pill(g, Cfg.PanelTrack, x, 34, 68, 6);
                    if (use[i] > 0) Pill(g, Cfg.Cream, x, 34, (float)Math.Max(6, 68 * Math.Min(100, use[i]) / 100), 6);
                }
                Fill(g, Cfg.PanelLine, 16, Cfg.PanelHeader - 1, w - 32, 1);

                float foot = height - Cfg.PanelFooter, bottom = foot - c.ChoicesHeight;      // the list ends where the choices begin
                GraphicsState saved = g.Save();
                g.SetClip(new RectangleF(0, Cfg.PanelHeader, w, bottom - Cfg.PanelHeader));
                float y = Cfg.PanelHeader - scroll;
                if (c.Rows.Count == 0) Text(g, c.Headline == "no data" ? "! no data from the collector" : Choice.Pet ? "Not watching anything" : "Nothing running", title,
                    c.Headline == "no data" ? Cfg.FailedInk : Cfg.PanelMuted, 16, y + 16, w - 32, false);
                bool first = true;
                foreach (Row r in c.Rows)
                {
                    float h = r.Height;
                    if (!r.Nested && !first) Fill(g, Cfg.PanelLine, 16, y, w - 32, 1);
                    first = false;
                    if (y + h >= Cfg.PanelHeader && y <= bottom)
                    {
                        if (r.Nested)
                        {
                            Fill(g, r.Colour, 36, y - 4, 1, 18);
                            Fill(g, r.Colour, 36, y + 13, 9, 1);
                            float rw = Width(g, r.Right, small);
                            Text(g, r.Title, small, c.AntiInk, 50, y + 5, 210, false);
                            Pill(g, Cfg.PanelTrack, 268, y + 10, 78, 6);
                            if (r.Prog > 0) Pill(g, r.Colour, 268, y + 10, (float)Math.Max(6, 78 * r.Prog), 6);
                            Text(g, r.Right, small, r.RightColour, w - 16 - rw, y + 5, rw, true);
                        }
                        else
                        {
                            Pill(g, r.Colour, 16, y + 9, 6, h - 18);
                            float rw = Width(g, r.Right, title), rw2 = Width(g, r.Right2, small);
                            Text(g, r.Title, title, Cfg.PanelText, 34, y + 8, w - 34 - rw - 26, false);
                            Text(g, r.Right, title, r.RightColour, w - 16 - rw, y + 8, rw, true);
                            Text(g, r.Sub, small, Cfg.PanelMuted, 34, y + 29, w - 34 - rw2 - 26, false);
                            Text(g, r.Right2, small, Cfg.PanelMuted, w - 16 - rw2, y + 29, rw2, true);
                        }
                    }
                    y += h;
                }
                g.Restore(saved);
                Choices(g, c, small, bottom);
                bottom = foot;

                Fill(g, Cfg.PanelLine, 16, bottom, w - 32, 1);
                string right = c.All ? "Ctrl+Alt+Shift+J  close" : "Ctrl+Alt+Shift+J  show all";
                Text(g, note ?? "Ctrl+Shift+H  close", small, note != null ? Cfg.FailedInk : Cfg.PanelMuted, 16, bottom + 7, 240, false);
                Text(g, right, small, Cfg.PanelMuted, w - 176, bottom + 7, 160, true);
            }
        }

        static void Choices(Graphics g, PanelContent c, Font small, float top)
        {
            Fill(g, Cfg.PanelLine, 16, top, Cfg.PanelWidth - 32, 1);
            string[] label = { "Snake", "Size", "Move", "Names", "Brain", "Corner", "", "Motion", "Out", "Mouse" };
            using (Font bold = new Font(Cfg.PanelFont, 12.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                foreach (Choice o in c.Choices)
                {
                    if (o.Row == Choice.Toggle)
                    {
                        float inset = 0;
                        if (o.Index == 1)
                        {
                            inset = 9;
                            using (GraphicsPath p = Rounded(o.Box.X, top + o.Box.Y, o.Box.Width, o.Box.Height, 5))
                            using (Pen pen = new Pen(C(Cfg.PanelMuted), 1f)) g.DrawPath(pen, p);
                        }
                        Text(g, o.Name, bold, Cfg.PanelText, o.Box.X + inset, top + o.Box.Y + 4, o.Box.Width - inset, false);
                        continue;
                    }
                    float x = o.Box.X, y = top + o.Box.Y, h = o.Box.Height;
                    if (o.Box.X < 63 && (o.Row != Choice.Snake && o.Row != Choice.Move || o.Index == 0)) Text(g, label[o.Row], small, Cfg.PanelMuted, 16, y + 4, 44, false);
                    bool steps = o.Row == Choice.Size || o.Row == Choice.Names, picked = steps ? o.Index == 0 : c.Picked[o.Row] == o.Index;
                    int percent = c.Picked[o.Row], ink = picked ? Cfg.PanelText : Cfg.PanelMuted;
                    string name = !steps || o.Index != 0 ? o.Name : percent + "%" + (percent == Cfg.Usual ? "" : "  reset");
                    if (steps && o.Index != 0)                              // at the end of its range
                    {
                        bool names = o.Row == Choice.Names;
                        if (Cfg.Stepped(percent, o.Index, names ? Cfg.NamesMin : Cfg.SizeMin, names ? Cfg.NamesMax : Cfg.SizeMax) == percent) ink = Cfg.PanelIdle;
                    }
                    if (picked)                                              // a frame and bold letters, not colour alone
                        using (GraphicsPath p = Rounded(x, y, o.Box.Width, h, 5))
                        using (Pen pen = new Pen(C(Cfg.PanelText), 1.5f))
                            g.DrawPath(pen, p);
                    float text = x + 8;
                    if (o.Row == Choice.Snake)
                    {
                        SnakeKind k = Skins.All[o.Index];
                        Pill(g, k.Pattern == Pattern.Edges || k.Pattern == Pattern.Blotches ? k.Accent : k.RingDark, x + 7, y + 5, 14, h - 10);
                        Pill(g, k.Working, x + 9, y + 7, 10, h - 14);
                        text = x + 27;
                    }
                    Text(g, name, picked ? bold : small, ink, text, y + 4, x + o.Box.Width - text - 2, false);
                }
            if (c.Open && c.Hint != null) Text(g, c.Hint, small, Cfg.PanelMuted, 16, top + c.ChoicesHeight - Cfg.PanelChoiceLine, Cfg.PanelWidth - 32, false);
        }

        // into a premultiplied 32-bit buffer (the window's bitmap, or a picture)
        public static void Paint(IntPtr bits, int w, int h, double k, PanelContent c, float scroll, string note)
        {
            using (Bitmap bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.ScaleTransform((float)k, (float)k);
                Draw(g, c, (float)(h / k), scroll, note);
            }
        }
    }

    class Panel : IDisposable
    {
        const string ClassName = "SnakeHudPanel";
        static Native.WndProc classProc;            // one for the life of the program
        static Panel current;

        public IntPtr Handle;
        public Action<Row> DoubleClick;
        public Action<Choice> Clicked;
        public Action<int, int> Dropped;            // dragged to here (left, top, physical px)
        int? placeX, placeY;                        // where the user put it
        int left, top, width, height, grabX, grabY;
        bool pressed, dragging;
        readonly Screen screen;
        readonly int shiftX;
        PanelContent content;
        Native.Dib dib;
        float scroll;
        string note;
        bool shown;

        public bool All { get { return content.All; } }

        public Panel(Screen on, bool hideFromCapture, int shift, PanelContent first, int? x = null, int? y = null)
        {
            screen = on; shiftX = shift; content = first; placeX = x; placeY = y;
            current = this;
            if (classProc == null)
            {
                classProc = Proc;
                Native.WNDCLASSEX c = new Native.WNDCLASSEX();
                c.Size = Marshal.SizeOf(typeof(Native.WNDCLASSEX));
                c.Style = 8;                                          // CS_DBLCLKS
                c.Proc = classProc;
                c.Cursor = Native.LoadCursorW(IntPtr.Zero, new IntPtr(32512));
                c.ClassName = ClassName;
                if (Native.RegisterClassExW(ref c) == 0) throw new InvalidOperationException("RegisterClassEx (panel) failed " + Marshal.GetLastWin32Error());
            }
            Handle = Native.CreateWindowExW(Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST,
                ClassName, "Snake HUD details", Native.WS_POPUP, -32000, -32000, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (Handle == IntPtr.Zero) throw new InvalidOperationException("CreateWindowEx (panel) failed " + Marshal.GetLastWin32Error());
            if (hideFromCapture && !Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE))
                Program.Log("panel", new InvalidOperationException("hiding from capture refused, error " + Marshal.GetLastWin32Error()));
            Redraw();
        }

        public void Set(PanelContent c) { c.Hint = content.Hint; content = c; Redraw(); }

        public void Note(string text) { note = text; Redraw(); }

        int Top { get { return screen.Top + (int)Math.Round((Cfg.Height + 4) * screen.Scale); } }

        float ShownHeight
        {
            get { return (float)Math.Min(content.FullHeight, screen.Height / screen.Scale - Cfg.Height - 4 - Cfg.PanelBottomGap); }
        }

        float MaxScroll { get { return Math.Max(0, content.FullHeight - ShownHeight); } }

        void Redraw()
        {
            double k = screen.Scale;
            int w = (int)Math.Round(Cfg.PanelWidth * k), h = (int)Math.Round(ShownHeight * k);
            if (dib == null || dib.Width != w || dib.Height != h)
            {
                if (dib != null) dib.Dispose();
                dib = new Native.Dib(w, h);
            }
            scroll = Math.Max(0, Math.Min(scroll, MaxScroll));
            PanelPainter.Paint(dib.Bits, w, h, k, content, scroll, note);
            left = placeX ?? screen.Left + screen.Width - w - (int)Math.Round(Cfg.PanelMargin * k);
            top = placeY ?? Top;
            if (placeX != null)                                            // never lost: enough of it stays on the screens
            {
                int vx = Native.GetSystemMetrics(76), vy = Native.GetSystemMetrics(77), vw = Native.GetSystemMetrics(78), vh = Native.GetSystemMetrics(79);
                int hold = (int)(100 * k);
                left = Math.Max(vx - w + hold, Math.Min(vx + vw - hold, left));
                top = Math.Max(vy, Math.Min(vy + vh - hold, top));
            }
            width = w; height = h;
            Native.POINT dst = new Native.POINT(left + shiftX, top), src = new Native.POINT(0, 0);
            Native.SIZE size = new Native.SIZE(w, h);
            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
            blend.Alpha = 255; blend.Format = 1;
            if (!Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, dib.Dc, ref src, 0, ref blend, 2))
                throw new InvalidOperationException("UpdateLayeredWindow (panel) failed " + Marshal.GetLastWin32Error());
            if (!shown) { shown = true; Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE); }
        }

        Choice ChoiceAt(float x, float y)
        {
            float top = ShownHeight - Cfg.PanelFooter - content.ChoicesHeight;
            foreach (Choice c in content.Choices) if (c.Box.Contains(x, y - top)) return c;
            return null;
        }

        Row RowAt(float y)
        {
            if (y < Cfg.PanelHeader || y >= ShownHeight - Cfg.PanelFooter - content.ChoicesHeight) return null;
            float top = Cfg.PanelHeader - scroll;
            foreach (Row r in content.Rows)
            {
                if (y >= top && y < top + r.Height) return r;
                top += r.Height;
            }
            return null;
        }

        static IntPtr Proc(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            Panel p = current;
            try
            {
                if (msg == 0x21) return new IntPtr(3);                  // WM_MOUSEACTIVATE -> MA_NOACTIVATE
                // drag it by anything that is not a button
                if (p != null && h == p.Handle && msg == 0x201)
                {
                    int x = (short)(l.ToInt64() & 0xFFFF), y = (short)((l.ToInt64() >> 16) & 0xFFFF);
                    if (p.ChoiceAt((float)(x / p.screen.Scale), (float)(y / p.screen.Scale)) == null) { p.pressed = true; p.grabX = x; p.grabY = y; Native.SetCapture(h); }
                    return IntPtr.Zero;
                }
                if (p != null && h == p.Handle && msg == 0x200 && p.pressed)
                {
                    int dx = (short)(l.ToInt64() & 0xFFFF) - p.grabX, dy = (short)((l.ToInt64() >> 16) & 0xFFFF) - p.grabY;
                    if (p.dragging || Math.Abs(dx) + Math.Abs(dy) > 4)       // a click or a double click is not a drag
                    {
                        p.dragging = true;
                        p.placeX = p.left + dx; p.placeY = p.top + dy;
                        p.Redraw();
                    }
                    return IntPtr.Zero;
                }
                if (p != null && h == p.Handle && msg == 0x202 && p.pressed)
                {
                    bool moved = p.dragging;
                    p.pressed = p.dragging = false;
                    Native.ReleaseCapture();
                    if (moved && p.Dropped != null) p.Dropped(p.left, p.top);
                    return IntPtr.Zero;
                }
                if (p != null && h == p.Handle && msg == 0x215) { p.pressed = p.dragging = false; return IntPtr.Zero; }   // capture taken away
                if (p != null && h == p.Handle && msg == 0x20A)          // wheel
                {
                    int delta = (short)((w.ToInt64() >> 16) & 0xFFFF);
                    if (p.MaxScroll > 0) { p.scroll -= delta / 120f * Cfg.PanelRow; p.Redraw(); }
                    return IntPtr.Zero;
                }
                if (p != null && h == p.Handle && msg == 0x203)          // double click
                {
                    Row r = p.RowAt((float)((short)((l.ToInt64() >> 16) & 0xFFFF) / p.screen.Scale));
                    if (r != null && p.DoubleClick != null) p.DoubleClick(r);
                    return IntPtr.Zero;
                }
                if (p != null && h == p.Handle && (msg == 0x200 || msg == 0x2A3))      // mouse moves, mouse leaves
                {
                    string hint = null;
                    if (msg == 0x200)
                    {
                        Native.TRACKMOUSEEVENT t = new Native.TRACKMOUSEEVENT();
                        t.Size = Marshal.SizeOf(typeof(Native.TRACKMOUSEEVENT)); t.Flags = 2; t.Track = h;     // TME_LEAVE
                        Native.TrackMouseEvent(ref t);
                        hint = Choice.Hint(p.ChoiceAt((float)((short)(l.ToInt64() & 0xFFFF) / p.screen.Scale), (float)((short)((l.ToInt64() >> 16) & 0xFFFF) / p.screen.Scale)));
                    }
                    if (hint != p.content.Hint) { p.content.Hint = hint; p.Redraw(); }
                    return IntPtr.Zero;
                }
                if (p != null && h == p.Handle && msg == 0x202)          // click
                {
                    Choice c = p.ChoiceAt((float)((short)(l.ToInt64() & 0xFFFF) / p.screen.Scale), (float)((short)((l.ToInt64() >> 16) & 0xFFFF) / p.screen.Scale));
                    if (c != null && p.Clicked != null) p.Clicked(c);
                    return IntPtr.Zero;
                }
            }
            catch (Exception e) { Program.Log("panel", e); if (p != null) p.note = "! error, see crash.log"; }    // shown at the next redraw
            return Native.DefWindowProcW(h, msg, w, l);
        }

        public void Topmost()
        {
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        public void Dispose()
        {
            if (dib != null) dib.Dispose();
            dib = null;
            if (Handle != IntPtr.Zero) Native.DestroyWindow(Handle);
            Handle = IntPtr.Zero;
            if (current == this) current = null;
        }
    }
}
