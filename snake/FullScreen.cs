// Rule 14: is a full-screen app, video or game on the snake's monitor?
// Looks from the top window down; the first real window over the middle of the monitor decides.
using System;
using System.Text;

namespace SnakeHud
{
    static class FullScreen
    {
        static Screen screen; static IntPtr own; static bool found;
        static readonly StringBuilder name = new StringBuilder(80);
        static readonly Native.WindowEnum each = Each;           // one delegate for the life of the program

        public static bool On(Screen s, IntPtr ownWindow)
        {
            screen = s; own = ownWindow; found = false;
            Native.EnumWindows(each, IntPtr.Zero);
            return found;
        }

        static bool Each(IntPtr h, IntPtr data)
        {
            if (h == own || !Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            int ex = Native.GetWindowLongW(h, -20);
            if ((ex & (Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW)) != 0) return true;      // overlays
            Native.RECT r;
            if (!Native.GetWindowRect(h, out r)) return true;
            int cx = screen.Left + screen.Width / 2, cy = screen.Top + screen.Height / 2;
            if (cx < r.Left || cx >= r.Right || cy < r.Top || cy >= r.Bottom) return true;
            int cloaked = 0;
            Native.DwmGetWindowAttribute(h, 14, out cloaked, 4);                                     // hidden store apps, other desktops
            if (cloaked != 0) return true;
            name.Length = 0;
            Native.GetClassNameW(h, name, name.Capacity);
            string cls = name.ToString();
            if (Array.IndexOf(Cfg.ShellClasses, cls) >= 0) return true;
            bool caption = (Native.GetWindowLongW(h, -16) & 0xC00000) == 0xC00000;
            found = Decide(r, screen, caption, Native.IsZoomed(h));
            return false;
        }

        // the window that decides is full-screen when it covers the monitor and is not just maximised (that keeps its caption)
        public static bool Decide(Native.RECT r, Screen s, bool caption, bool zoomed)
        {
            bool covers = r.Left <= s.Left && r.Top <= s.Top && r.Right >= s.Left + s.Width && r.Bottom >= s.Top + s.Height;
            return covers && (!caption || !zoomed);
        }
    }
}
