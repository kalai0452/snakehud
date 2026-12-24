// Names, drawn with GDI (it honours the variable-font instance "SemiBold SemiCondensed"; GDI+ does not).
using System;
using System.Text;

namespace SnakeHud
{
    class TextPainter : IDisposable
    {
        public readonly string Face;
        public readonly double Size, Em;        // 1 = usual; em in logical px
        const double MeasureScale = 8;          // measure big, so the layout is the same at every screen scaling
        readonly IntPtr dc;

        public TextPainter(int percent = Cfg.Usual)
        {
            Size = percent / 100.0; Em = Cfg.NamePx * Size;
            dc = Native.CreateCompatibleDC(IntPtr.Zero);
            foreach (string name in Cfg.Fonts)
            {
                IntPtr f = Make(name, Em * MeasureScale);
                IntPtr old = Native.SelectObject(dc, f);
                StringBuilder got = new StringBuilder(64);
                Native.GetTextFaceW(dc, got.Capacity, got);
                Native.SelectObject(dc, old);
                Native.DeleteObject(f);
                if (string.Equals(got.ToString(), name, StringComparison.OrdinalIgnoreCase)) { Face = name; break; }
            }
            if (Face == null) Face = Cfg.Fonts[Cfg.Fonts.Length - 1];
        }

        static IntPtr Make(string face, double emPx)
        {
            // negative height = em size; 4 = ANTIALIASED_QUALITY (grey coverage, no ClearType colour fringes)
            return Native.CreateFontW(-(int)Math.Round(emPx), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 4, 0, face);
        }

        public double Width(string s)
        {
            IntPtr f = Make(Face, Em * MeasureScale);
            IntPtr old = Native.SelectObject(dc, f);
            Native.SIZE size;
            Native.GetTextExtentPoint32W(dc, s, s.Length, out size);
            Native.SelectObject(dc, old);
            Native.DeleteObject(f);
            return size.CX / MeasureScale;
        }

        // Coverage 0..1 of the string in a w x h mask (row-major), starting at x0 with capitals centred on cy.
        public unsafe float[] Mask(string s, double scale, int w, int h, double x0, double cy)
        {
            double em = Em * scale;
            float[] m = new float[w * h];
            using (Native.Dib dib = new Native.Dib(w, h))
            {
                IntPtr f = Make(Face, em);
                IntPtr old = Native.SelectObject(dib.Dc, f);
                Native.SetBkMode(dib.Dc, 1);
                Native.SetTextColor(dib.Dc, 0x00FFFFFF);
                Native.SetTextAlign(dib.Dc, 24);      // TA_BASELINE
                Native.TextOutW(dib.Dc, (int)Math.Round(x0), (int)Math.Round(cy + 0.355 * em), s, s.Length);
                Native.GdiFlush();
                uint* p = (uint*)dib.Bits;
                for (int i = 0; i < w * h; i++) m[i] = ((p[i] >> 8) & 255) / 255f;
                Native.SelectObject(dib.Dc, old);
                Native.DeleteObject(f);
            }
            return m;
        }

        public void Dispose() { Native.DeleteDC(dc); }
    }
}
