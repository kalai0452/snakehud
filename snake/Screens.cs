// Which monitor the snake lives on: the one holding the saved x in hud-settings.json, else the main one.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace SnakeHud
{
    class Screen
    {
        public int Left, Top, Width, Height;          // physical px
        public int WorkLeft, WorkTop, WorkRight, WorkBottom;        // without the taskbar
        public double Scale;                  // physical px per logical px
        public bool Primary;
        public double LogicalWidth { get { return Width / Scale; } }

        public bool Same(Screen s)
        {
            return s.Scale == Scale && s.Width == Width && s.Height == Height && s.Left == Left && s.Top == Top
                && s.WorkBottom == WorkBottom && s.WorkTop == WorkTop && s.WorkLeft == WorkLeft && s.WorkRight == WorkRight;
        }

        public static List<Screen> All()
        {
            List<Screen> all = new List<Screen>();
            Native.MonitorEnum each = delegate(IntPtr mon, IntPtr hdc, ref Native.RECT r, IntPtr data)
            {
                Native.MONITORINFO mi = new Native.MONITORINFO();
                mi.Size = Marshal.SizeOf(typeof(Native.MONITORINFO));
                if (!Native.GetMonitorInfoW(mon, ref mi)) return true;
                uint dx, dy;
                if (Native.GetDpiForMonitor(mon, 0, out dx, out dy) != 0) dx = 96;
                Screen s = new Screen();
                s.Left = mi.Monitor.Left; s.Top = mi.Monitor.Top; s.Width = mi.Monitor.Right - mi.Monitor.Left; s.Height = mi.Monitor.Bottom - mi.Monitor.Top;
                s.WorkLeft = mi.Work.Left; s.WorkTop = mi.Work.Top; s.WorkRight = mi.Work.Right; s.WorkBottom = mi.Work.Bottom;
                s.Scale = dx / 96.0; s.Primary = (mi.Flags & 1) != 0;
                all.Add(s);
                return true;
            };
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, each, IntPtr.Zero);
            GC.KeepAlive(each);
            return all;
        }

        public static Screen Pick(double? savedX)
        {
            List<Screen> all = All();
            if (all.Count == 0) throw new InvalidOperationException("no monitor found");
            if (savedX.HasValue)
            {
                double px = savedX.Value * Native.GetDpiForSystem() / 96.0;     // the old HUD saves device-independent px
                foreach (Screen s in all) if (px >= s.Left && px < s.Left + s.Width) return s;
                px = savedX.Value;                                            // or real px, when it was saved under another scaling (4150 on this PC)
                foreach (Screen s in all) if (px >= s.Left && px < s.Left + s.Width) return s;
            }
            foreach (Screen s in all) if (s.Primary) return s;
            return all[0];
        }
    }

    class Settings
    {
        public double? X;
        public double? PanelX, PanelY;           // where the panel was dragged to, physical px; null = its usual corner
        public bool HideFromCapture;                 // false: screenshots and screen recordings show the snake
        public bool Pet;                             // no Claude Code: just a snake
        public bool Calm = true, Sound = true, Dodge = true;      // dodge: it keeps out of the mouse's way      // calm: rest in a corner until a session needs you
        public Way Way = Way.Roam;
        public int Size = Cfg.Usual, Names = Cfg.Usual;      // percent
        public bool Smooth;
        public int Brain = 2, Corner = 3;            // index into Cfg.BrainKeys, Cfg.CornerKeys
        public string Skin = "viper";            // as written in the file

        public static Settings Load(string path)
        {
            Settings s = new Settings();
            if (!File.Exists(path)) return s;
            Dictionary<string, object> d = Json.Parse(Data.ReadShared(path)) as Dictionary<string, object>;
            if (d == null) throw new FormatException("hud-settings.json: not an object");
            object v;
            if (d.TryGetValue("x", out v) && v is double) s.X = (double)v;
            if (d.TryGetValue("panel_x", out v) && v is double) s.PanelX = (double)v;
            if (d.TryGetValue("panel_y", out v) && v is double) s.PanelY = (double)v;
            if (d.TryGetValue("hide_from_capture", out v) && v is bool) s.HideFromCapture = (bool)v;
            if (d.TryGetValue("calm", out v) && v is bool) s.Calm = (bool)v;
            if (d.TryGetValue("sound", out v) && v is bool) s.Sound = (bool)v;
            if (d.TryGetValue("pet", out v) && v is bool) s.Pet = (bool)v;
            if (d.TryGetValue("dodge", out v) && v is bool) s.Dodge = (bool)v;
            if (d.TryGetValue("move", out v)) s.Way = (Way)Index(Cfg.WayKeys, v, (int)s.Way, "move");
            if (d.TryGetValue("size", out v)) s.Size = Percent(v, Cfg.SizeMin, Cfg.SizeMax, "size");
            if (d.TryGetValue("names", out v)) s.Names = Percent(v, Cfg.NamesMin, Cfg.NamesMax, "names");
            if (d.TryGetValue("brain", out v)) s.Brain = Index(Cfg.BrainKeys, v, 0, "brain");
            if (d.TryGetValue("wave", out v)) s.Smooth = Index(Cfg.MotionKeys, v, 0, "wave") == 1;
            if (d.TryGetValue("corner", out v)) s.Corner = Index(Cfg.CornerKeys, v, 3, "corner");
            if (d.TryGetValue("skin", out v)) s.Skin = v as string ?? "";
            return s;
        }

        static int Percent(object value, int min, int max, string what)
        {
            int p = Cfg.Percent(value);
            if (p >= min && p <= max) return p;
            Program.Log("settings", new FormatException("hud-settings.json: " + what + " \"" + value + "\" is not " + min + ".." + max));
            return Cfg.Usual;
        }

        static int Index(string[] keys, object value, int otherwise, string what)
        {
            int i = Array.IndexOf(keys, value as string);
            if (i >= 0) return i;
            Program.Log("settings", new FormatException("hud-settings.json: unknown " + what + " \"" + value + "\""));
            return otherwise;
        }

        // changes one key and keeps all the others; written beside the file first, then swapped in
        public static void Save(string path, string key, object value)
        {
            Dictionary<string, object> d = File.Exists(path) ? Json.Parse(Data.ReadShared(path)) as Dictionary<string, object> : new Dictionary<string, object>();
            if (d == null) throw new FormatException("hud-settings.json: not an object");
            d[key] = value;
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, Json.Write(d));
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
    }
}
