// The layered window: click-through, never active, always on top; the picture goes in with UpdateLayeredWindow.
using System;
using System.Runtime.InteropServices;

namespace SnakeHud
{
    class SnakeWindow : IDisposable
    {
        public IntPtr Handle;
        public string AffinityReport = "not asked";
        public bool Changed;                       // screen layout or scaling changed
        readonly Native.WndProc proc;              // must stay alive as long as the window
        static bool registered;
        static Native.WndProc classProc;
        static SnakeWindow current;
        Native.Dib dib;

        public SnakeWindow(bool clickThrough, bool hideFromCapture)
        {
            proc = WndProc;
            current = this;
            if (!registered)
            {
                classProc = proc;
                Native.WNDCLASSEX c = new Native.WNDCLASSEX();
                c.Size = Marshal.SizeOf(typeof(Native.WNDCLASSEX));
                c.Proc = classProc;
                c.ClassName = Cfg.WindowClass;
                if (Native.RegisterClassExW(ref c) == 0) throw new InvalidOperationException("RegisterClassEx failed " + Marshal.GetLastWin32Error());
                registered = true;
            }
            int ex = Native.WS_EX_LAYERED | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
            if (clickThrough) ex |= Native.WS_EX_TRANSPARENT;
            Handle = Native.CreateWindowExW(ex, Cfg.WindowClass, "Snake HUD", Native.WS_POPUP, -32000, -32000, 1, 1, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (Handle == IntPtr.Zero) throw new InvalidOperationException("CreateWindowEx failed " + Marshal.GetLastWin32Error());
            if (hideFromCapture)
            {
                bool ok = Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
                int error = ok ? 0 : Marshal.GetLastWin32Error();
                uint back;
                bool read = Native.GetWindowDisplayAffinity(Handle, out back);
                AffinityReport = (ok ? "accepted" : "REFUSED (error " + error + ")") + ", read back " + (read ? "0x" + back.ToString("x") : "failed");
            }
            Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
        }

        IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            if (msg == Native.WM_DISPLAYCHANGE || msg == Native.WM_DPICHANGED || msg == Native.WM_SETTINGCHANGE)
            {
                if (current != null) current.Changed = true;
            }
            if (msg == Native.WM_CLOSE) { Native.PostQuitMessage(0); return IntPtr.Zero; }
            return Native.DefWindowProcW(h, msg, w, l);
        }

        public void Show(bool on)
        {
            Native.ShowWindow(Handle, on ? Native.SW_SHOWNOACTIVATE : Native.SW_HIDE);
            if (on) Topmost();
        }

        public void Topmost()
        {
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        // Draw the snake into a bitmap just wide enough for it and put that on the screen.
        public unsafe void Present(Screen screen, Snake snake, Skin skin, Renderer renderer, int shiftX)
        {
            // the window is only as big as the snake; on the top edge it is the 32 px strip, as ever
            double k = screen.Scale, minX, maxX, minY, maxY;
            snake.Bounds(out minX, out maxX, out minY, out maxY);
            double margin = (Cfg.SkinHalf + 3) * snake.Z;
            snake.TagBounds(ref minX, ref maxX, ref minY, ref maxY, margin);
            int lo = snake.Spanning ? -20000 : 0, hiX = snake.Spanning ? 20000 : screen.Width;       // over the border while it goes across
            int left = Math.Max(lo, Math.Min(hiX - 1, (int)Math.Floor((minX - margin) * k)));
            int right = Math.Max(left + 1, Math.Min(hiX, (int)Math.Ceiling((maxX + margin) * k)));
            int top = 0, h = (int)Math.Ceiling(Cfg.Height * k);
            if (snake.Out)
            {
                top = Math.Max(0, Math.Min(screen.Height - 1, (int)Math.Floor((minY - margin) * k)));
                h = Math.Max(1, Math.Min(screen.Height, (int)Math.Ceiling((maxY + margin) * k)) - top);
                // sizes in steps of 32, so the window is not resized on every frame
                right = Math.Min(hiX, left + (right - left + 31) / 32 * 32);
                h = Math.Min(screen.Height - top, (h + 31) / 32 * 32);
            }
            int w = right - left;
            if (dib == null || dib.Width < w || dib.Height < h)             // one bitmap, grown only when needed
            {
                int nw = Math.Max(dib == null ? 0 : dib.Width, (w + 255) / 256 * 256), nh = Math.Max(dib == null ? 0 : dib.Height, (h + 63) / 64 * 64);
                if (dib != null) dib.Dispose();
                dib = new Native.Dib(nw, nh);
            }

            uint* bits = (uint*)dib.Bits;
            for (int y = 0; y < h; y++)
            {
                uint* row = bits + y * dib.Width;
                for (int x = 0; x < w; x++) row[x] = 0;
            }
            renderer.Draw(bits, dib.Width, w, h, snake, skin, left / k, k, top / k);

            Native.POINT dst = new Native.POINT(screen.Left + left + shiftX, screen.Top + top), src = new Native.POINT(0, 0);
            Native.SIZE size = new Native.SIZE(w, h);
            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
            blend.Alpha = (byte)Math.Round(255 * snake.Alpha); blend.Format = 1;
            if (!Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, dib.Dc, ref src, 0, ref blend, 2))
                throw new InvalidOperationException("UpdateLayeredWindow failed " + Marshal.GetLastWin32Error());
        }

        public void Dispose()
        {
            if (dib != null) dib.Dispose();
            if (Handle != IntPtr.Zero) Native.DestroyWindow(Handle);
            Handle = IntPtr.Zero;
        }
    }
}
