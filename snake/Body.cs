// Where each band and ring sits along the body, and how thick the body is at every distance s behind the snout.
using System;
using System.Collections.Generic;

namespace SnakeHud
{
    enum Paint { Head, Cap, Black, Cream, Working, Needs, Done, Anti, Failed }

    struct Seg
    {
        public double From, To; public Paint Paint;
        public Seg(double from, double to, Paint paint) { From = from; To = to; Paint = paint; }
    }

    class Span
    {
        public Band Band;
        public double S0, S1, TextWidth;
    }

    class Body
    {
        public readonly List<Seg> Segs = new List<Seg>();
        public readonly List<Span> Spans = new List<Span>();
        public readonly double Length;
        public readonly SnakeKind Kind;
        const double Step = 0.25;
        readonly float[] half;

        public static double Smooth(double x, double a, double b)
        {
            double t = (x - a) / (b - a);
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            return t * t * (3 - 2 * t);
        }

        static double Interp(double x, double[] xs, double[] ys)
        {
            if (x <= xs[0]) return ys[0];
            for (int i = 1; i < xs.Length; i++)
                if (x <= xs[i]) return ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / (xs[i] - xs[i - 1]);
            return ys[ys.Length - 1];
        }

        public Body(List<Band> bands, TextPainter text, SnakeKind kind = null)
        {
            Kind = kind ?? Skins.All[0];
            if (Kind.Natural) { Length = LayNatural(bands, text); half = NaturalOutline(); return; }
            Segs.Add(new Seg(-99, 9, Paint.Head));
            Segs.Add(new Seg(9, 15.5, Paint.Cap));
            Segs.Add(new Seg(15.5, 22, Paint.Cream));
            Segs.Add(new Seg(22, Cfg.NeckEnd, Paint.Black));
            double s = Cfg.NeckEnd, ring = Cfg.RingBlack * 2 + Cfg.RingCream;
            foreach (Band b in bands)
            {
                double tw = text.Width(b.Name) + (b.State == State.Done ? Cfg.TickWidth * text.Size : 0);
                double n = tw + (b.State == State.Anti || b.State == State.More ? Cfg.BandPadAnti : Cfg.BandPad);
                Segs.Add(new Seg(s, s + n, PaintOf(b.State)));
                Span sp = new Span(); sp.Band = b; sp.S0 = s; sp.S1 = s + n; sp.TextWidth = tw; Spans.Add(sp);
                s += n;
                Segs.Add(new Seg(s, s + Cfg.RingBlack, Paint.Black));
                Segs.Add(new Seg(s + Cfg.RingBlack, s + Cfg.RingBlack + Cfg.RingCream, Paint.Cream));
                Segs.Add(new Seg(s + Cfg.RingBlack + Cfg.RingCream, s + ring, Paint.Black));
                s += ring;
            }
            double end = s;
            Length = s + Cfg.TailLen;
            for (int k = 0; s < Length && k < 7; k++)
            {
                double w = 17 - k * 2.2;
                Segs.Add(new Seg(s, s + w, Paint.Working)); s += w;
                Segs.Add(new Seg(s, s + 3.8, Paint.Black)); s += 3.8;
                Segs.Add(new Seg(s, s + 4.6, Paint.Cream)); s += 4.6;
                Segs.Add(new Seg(s, s + 3.8, Paint.Black)); s += 3.8;
            }

            // thickness along the body: base profile, smoothed, rounded snout, tapered tail, fatter when the chat is fuller
            double[] px = Skins.HeadAt, pw = Kind.HeadWidth;
            int count = (int)Math.Ceiling(Length / Step) + 1;
            double[] raw = new double[count];
            for (int i = 0; i < count; i++) raw[i] = Interp(i * Step, px, pw);
            int k2 = (int)(5 / Step);
            half = new float[count];
            for (int i = 0; i < count; i++)
            {
                double sum = 0;
                for (int j = -k2 / 2; j < k2 - k2 / 2; j++) sum += raw[Math.Max(0, Math.Min(count - 1, i + j))];
                double sv = i * Step, hw = sum / k2;
                if (sv < 5)
                {
                    double q = Math.Max(0, Math.Min(1, (5 - sv) / 5));
                    hw *= Math.Sqrt(Math.Max(0, 1 - Math.Pow(q, 2.4)));
                }
                if (sv > end) hw *= Math.Pow(Math.Max(0, Math.Min(1, (Length - sv) / Cfg.TailLen)), 0.62);
                foreach (Span b in Spans)
                {
                    double m = (b.S0 + b.S1) / 2, h = (b.S1 - b.S0) / 2 + 9, full = Smooth(b.Band.Ctx, Cfg.FatFrom, Cfg.FatTo);
                    double c = Math.Cos(Math.Max(-1, Math.Min(1, (sv - m) / h)) * Math.PI / 2);
                    hw += Cfg.FatExtra * full * c * c;
                }
                half[i] = (float)hw;
            }
        }

        // the natural snake is long however few sessions there are; the sessions are spread from the neck to the tail
        double LayNatural(List<Band> bands, TextPainter text)
        {
            List<double> wide = new List<double>();
            double sum = 0;
            foreach (Band b in bands)
            {
                double tw = text.Width(b.Name) + (b.State == State.Done ? Cfg.TickWidth * text.Size : 0);
                double n = tw + (b.State == State.Anti || b.State == State.More ? Cfg.BandPadAnti : Cfg.BandPad);
                wide.Add(n); sum += n + Cfg.NaturalGap;
                Span sp = new Span(); sp.Band = b; sp.TextWidth = tw; Spans.Add(sp);
            }
            double length = Math.Max(Kind.MinLength, (Kind.HeadLength + 20 + sum) / Kind.NamesTo);
            double from = Kind.HeadLength + 20, to = length * Kind.NamesTo, share = (to - from) / Math.Max(1, Spans.Count);
            for (int i = 0; i < Spans.Count; i++)
            {
                Spans[i].S0 = from + i * share + (share - wide[i]) / 2;
                Spans[i].S1 = Spans[i].S0 + wide[i];
                Segs.Add(new Seg(Spans[i].S0, Spans[i].S1, PaintOf(bands[i].State)));
            }
            return length;
        }

        float[] NaturalOutline()
        {
            int count = (int)Math.Ceiling(Length / Step) + 1;
            double[] raw = new double[count];
            double[] at = new double[Kind.OutlineAt.Length + Kind.OutlineHeadAt.Length], w = new double[at.Length];
            int n = Kind.OutlineHeadAt.Length;
            Array.Copy(Kind.OutlineHeadAt, at, n); Array.Copy(Kind.OutlineHead, w, n);
            for (int i = 0; i < Kind.OutlineAt.Length; i++) { at[n + i] = Kind.OutlineAt[i] * Length; w[n + i] = Kind.Outline[i]; }
            for (int i = 0; i < count; i++) raw[i] = Interp(i * Step, at, w);
            float[] result = new float[count];
            const int reach = 4;                 // one unit each way: the step from the jaw to the neck stays sharp
            for (int i = 0; i < count; i++)
            {
                double sum = 0, sv = i * Step;
                for (int j = -reach; j <= reach; j++) sum += raw[Math.Max(0, Math.Min(count - 1, i + j))];
                double hw = sum / (2 * reach + 1);
                if (sv < 3) hw *= Math.Sqrt(Math.Max(0, 1 - Math.Pow((3 - sv) / 3, 2.4)));
                foreach (Span b in Spans)
                {
                    double m = (b.S0 + b.S1) / 2, h = (b.S1 - b.S0) / 2 + 40, full = Smooth(b.Band.Ctx, Cfg.FatFrom, Cfg.FatTo);
                    double c = Math.Cos(Math.Max(-1, Math.Min(1, (sv - m) / h)) * Math.PI / 2);
                    hw += Cfg.FatExtra * full * c * c * (hw / 7.0);
                }
                result[i] = (float)hw;
            }
            return result;
        }

        static Paint PaintOf(State s)
        {
            switch (s)
            {
                case State.Working: return Paint.Working;
                case State.Needs: return Paint.Needs;
                case State.Done: return Paint.Done;
                case State.Anti: return Paint.Anti;
                default: return Paint.Failed;
            }
        }

        public double Half(double s)
        {
            if (s < 0 || s > Length) return 0;
            double f = s / Step;
            int i = (int)f;
            if (i >= half.Length - 1) return half[half.Length - 1];
            return half[i] + (half[i + 1] - half[i]) * (f - i);
        }
    }
}
