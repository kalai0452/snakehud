// The choice of snakes. One row each: a new snake is a new row. Needs you, finished and failed look the same on every
// snake (Config.cs), so a state never changes its meaning.
using System;

namespace SnakeHud
{
    enum Pattern { Rings, Blotches, Sheen, Saddles, Edges, Viper }

    class SnakeKind
    {
        public string Key, Name;                 // key in hud-settings.json, name in the panel
        public Pattern Pattern;
        public int Working, Ink;                 // a working session and its name
        public bool DarkInk;                     // dark letters on a light band
        public int Accent;                       // blotches, sheen, edges, pale flank
        public int Head, Cap, RingDark, RingLight, Snout;
        public int EyeRim, Eye, Pupil;
        public bool Slit;                        // slit pupil, brow ridge and heat pit
        public double ScaleLen = 3.6, Gloss = 1.0, Keel;
        public double[] HeadWidth;               // half widths at Skins.HeadAt, from the snout back
        // a snake that looks and moves like the real animal: its own long outline, plain scales, tags instead of paint
        public bool Natural;
        public int Back, Flank, Belly, ScaleCentre, Skin, TailColour, Iris, Lip;
        public double MinLength, TailShare, HeadLength, NamesTo;      // NamesTo: share of the length where the last name ends (thinner behind it)
        public double[] OutlineHeadAt, OutlineHead, OutlineAt, Outline;       // head: units from the snout; body: share of the length
        public bool OneColour;                   // every band in the working colour, except "needs you"
        public int Anti = Cfg.Anti, AntiInk = Cfg.AntiInk, PanelAnti = Cfg.PanelAnti, PanelAntiInk = Cfg.PanelAntiInk;
    }

    static class Skins
    {
        public const string Real = "viper-real";          // the one that looks and moves like the real animal
        public static readonly double[] HeadAt = { 0, 3, 8, 12.5, 17, 23, 34, 52, 64 };
        static readonly double[] Slim = { 4.3, 5.2, 6.9, 7.6, 6.9, 5.5, 6.0, 6.8, 7.0 };
        static readonly double[] Boa = { 3.9, 5.0, 6.8, 7.8, 7.4, 5.8, 6.4, 7.0, 7.0 };
        static readonly double[] Triangle = { 2.4, 4.4, 7.6, 9.6, 9.2, 4.2, 4.8, 6.6, 7.0 };       // wide jaws, narrow neck

        public static readonly SnakeKind[] All =
        {
            new SnakeKind { Key = "milk", Name = "Milk", Pattern = Pattern.Rings, Working = Cfg.Working, Ink = Cfg.WorkingInk,
                Head = Cfg.HeadDark, Cap = Cfg.Cap, RingDark = Cfg.Black, RingLight = Cfg.Cream, Snout = Cfg.Snout,
                EyeRim = Cfg.EyeRim, Eye = Cfg.EyeAmber, Pupil = Cfg.Pupil, HeadWidth = Slim },
            new SnakeKind { Key = "python", Name = "Ball python", Pattern = Pattern.Blotches, Working = 0x5B3820, Ink = 0xFBEFD4, Accent = 0xA87C46,
                Head = 0x3B2616, Cap = 0x33200F, RingDark = 0x24170E, RingLight = 0xC29C62, Snout = 0x9A774F,
                EyeRim = 0x120A05, Eye = 0x7A5522, Pupil = 0x050302, HeadWidth = Boa },
            new SnakeKind { Key = "rainbow", Name = "Rainbow boa", Pattern = Pattern.Sheen, Working = 0x6C3A9C, Ink = 0xF6EDFF, Accent = 0x9A2F7E,
                Head = 0x3A2250, Cap = 0x2B193C, RingDark = 0x1C1028, RingLight = 0xD3B2E6, Snout = 0xA48BBE,
                EyeRim = 0x0F0816, Eye = 0xA58AC2, Pupil = 0x08040C, Gloss = 1.6, HeadWidth = Boa },
            new SnakeKind { Key = "albino", Name = "Albino", Pattern = Pattern.Saddles, Working = 0xE9A79F, Ink = 0x3A0F14, DarkInk = true, Accent = 0xF7DFC4,
                Head = 0xF0D2B4, Cap = 0xE9B9A6, RingDark = 0xC8746C, RingLight = 0xFBF0D8, Snout = 0xF8E6D2,
                EyeRim = 0xE59A8E, Eye = 0xD01F33, Pupil = 0x5E000A, HeadWidth = Slim },
            new SnakeKind { Key = "tron", Name = "Tron", Pattern = Pattern.Edges, Working = 0x06343D, Ink = 0xF0FFFF, Accent = 0x20DCE6,
                Head = 0x062229, Cap = 0x041A20, RingDark = 0x031216, RingLight = 0x17BFCB, Snout = 0x1D6B74,
                EyeRim = 0x020A0C, Eye = 0x3CF2FA, Pupil = 0x021416, HeadWidth = Slim },
            new SnakeKind { Key = "viper", OneColour = true, Name = "Blue viper", Pattern = Pattern.Viper, Working = 0x14A6C6, Ink = 0xFFFFFF, Accent = 0xC4ECF3,
                Head = 0x1593BA, Cap = 0x118AB2, RingDark = 0x86CFE0, RingLight = 0x0E6B99, Snout = 0x6FC4D8,
                EyeRim = 0x0A3A52, Eye = 0xD5E0E4, Pupil = 0x0A1216, Slit = true, ScaleLen = 4.6, Gloss = 0.18, Keel = 1,
                Anti = 0x64459A, AntiInk = 0xF1EBFF, PanelAnti = 0x9A7FD4, PanelAntiInk = 0xC3AEF2,     // blue would pass for working
                HeadWidth = Triangle },
            // the realistic one: colours measured from the reference photos (dark 326C6A .. light A5E4E5), a little fuller on the back
            new SnakeKind { Key = Real, Name = "Real viper", Pattern = Pattern.Viper, Working = 0x67BBBC, Ink = 0x04181A, DarkInk = true, Accent = 0xE6F0DE,
                Head = 0x62B5B7, Cap = 0x62B5B7, RingDark = 0x3D8784, RingLight = 0x93CCCB, Snout = 0x8CCBCB,
                EyeRim = 0x1C2E2C, Eye = 0x77714A, Pupil = 0x141408, Slit = true, ScaleLen = 4.8, Gloss = 0.12, Keel = 1,
                Anti = 0x64459A, AntiInk = 0xF1EBFF, PanelAnti = 0x9A7FD4, PanelAntiInk = 0xC3AEF2,     // blue would pass for working
                Natural = true, Back = 0x66BBBE, Flank = 0x86C8C8, Belly = 0xE9F0DC, ScaleCentre = 0xB9E8E6, Skin = 0x27595A, TailColour = 0x8C4A37, Iris = 0x77714A, Lip = 0xDDEBDD,
                MinLength = 624, TailShare = 0.18, HeadLength = 26, NamesTo = 0.76,
                OutlineHeadAt = new double[] { 0, 1, 3, 7, 9.5, 12, 17, 21, 24, 27, 34 },
                OutlineHead = new double[] { 1.6, 3.0, 4.2, 5.2, 6.3, 6.5, 7.6, 7.1, 5.2, 3.8, 3.7 },
                OutlineAt = new double[] { 0.13, 0.27, 0.45, 0.60, 0.72, 0.82, 0.86, 0.93, 1.0 },
                Outline = new double[] { 5.0, 6.3, 7.0, 6.5, 5.3, 3.3, 2.2, 1.2, 0.35 },
                HeadWidth = Triangle },
        };

        public static int Index(string key)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Key == key) return i;
            return -1;
        }
    }
}
