// "Snake CPG": the spinal rhythm of a snake as a chain of amplitude-controlled phase oscillators (Ijspeert's form),
// head first. The wave travels from head to tail. The phase is advanced by the distance the head has gone, so the curves
// stay where they were laid and nothing slides. Lengths here are body units (px at size 1), so every size behaves alike.
// Nothing is allocated after the constructor.
using System;

namespace SnakeHud
{
    struct AcpNode
    {
        public float Phi, R, Dr, X, Dx, Y, Dy;  // phase, amplitude, bias as a screen vector (body units), and their speeds
        public float XTarget, YTarget, Env;
    }

    class Cpg
    {
        public const int N = 28;
        const float Alpha = 4f, Ar = 6f, Ax = 24f, MaxSub = 1f / 120f, MaxFrame = 0.05f;
        const float Lag = (float)(2 * Math.PI * Cfg.CpgWaves / (N - 1));

        readonly AcpNode[] node = new AcpNode[N];
        readonly float[] dPhi = new float[N];
        readonly double p1, p2;
        double time;
        public float Arousal = 1;               // amplitude asked of the whole body, 0..1

        public Cpg(int seed)
        {
            Random random = new Random(seed);
            p1 = random.NextDouble() * 2 * Math.PI; p2 = random.NextDouble() * 2 * Math.PI;
            for (int i = 0; i < N; i++)
            {
                node[i].Env = Envelope(i / (float)(N - 1));
                node[i].R = node[i].Env;
                node[i].Phi = -i * Lag;
            }
        }

        // the head is held steady, the middle swings fully, the tail less again
        public static float Envelope(float f)
        {
            if (f < 0.35f) return 0.35f + 0.65f * Smooth(f / 0.35f);
            if (f < 0.65f) return 1f;
            return 1f - 0.45f * Smooth((f - 0.65f) / 0.35f);
        }

        static float Smooth(float t) { return t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t); }

        // slow uneven drift, within +/- 8 %, so it never looks like a plain sine
        public double Drift { get { return 1 + 0.08 * (0.6 * Math.Sin(2 * Math.PI * time / 5.3 + p1) + 0.4 * Math.Sin(2 * Math.PI * time / 7.7 + p2)); } }

        // dt seconds have passed and the head has moved the wave on by "advance" radians
        public void Step(double dt, double advance)
        {
            float frame = (float)Math.Max(0, Math.Min(MaxFrame, dt));
            time += frame;
            int steps = Math.Max(1, (int)Math.Ceiling(frame / MaxSub));
            float h = frame / steps, each = (float)(advance / steps), drift = (float)Drift;
            for (int s = 0; s < steps; s++)
            {
                for (int i = 0; i < N; i++)
                {
                    float d = 0;
                    if (i > 0) d += node[i - 1].R * (float)Math.Sin(node[i - 1].Phi - node[i].Phi - Lag);
                    if (i < N - 1) d += node[i + 1].R * (float)Math.Sin(node[i + 1].Phi - node[i].Phi + Lag);
                    dPhi[i] = each + Alpha * d * h;
                }
                for (int i = 0; i < N; i++)
                {
                    float target = node[i].Env * Arousal * drift;
                    node[i].Phi += dPhi[i];
                    node[i].Dr += h * Ar * (Ar * 0.25f * (target - node[i].R) - node[i].Dr);
                    node[i].R += h * node[i].Dr;
                    node[i].Dx += h * Ax * (Ax * 0.25f * (node[i].XTarget - node[i].X) - node[i].Dx);
                    node[i].X += h * node[i].Dx;
                    node[i].Dy += h * Ax * (Ax * 0.25f * (node[i].YTarget - node[i].Y) - node[i].Dy);
                    node[i].Y += h * node[i].Dy;
                }
            }
            if (node[0].Phi > 1000f || node[0].Phi < -1000f)        // the same whole turns off every node
            {
                float off = (float)(2 * Math.PI * Math.Round(node[0].Phi / (2 * Math.PI)));
                for (int i = 0; i < N; i++) node[i].Phi -= off;
            }
        }

        public void Aim(int i, float x, float y) { node[i].XTarget = x; node[i].YTarget = y; }
        public float TargetSize(int i) { return Math.Abs(node[i].XTarget) + Math.Abs(node[i].YTarget); }
        public float BiasX(int i) { return node[i].X; }
        public float BiasY(int i) { return node[i].Y; }
        public float Amplitude(int i) { return node[i].R; }
        public float Phase(int i) { return node[i].Phi; }
        public float MidAmplitude { get { return node[N / 2].R; } }
    }
}
