// A small circuit of the fruit fly's brain (FlyWire wiring, file fly.txt, made by fly_extract.py): looming detectors
// LC4/LPLC2 -> escape neurons DNp01, DNp02, DNp11, plus steering neurons DNa01/DNa02. Leaky integrate-and-fire,
// 1 ms steps, constants as in Shiu et al. 2024. The cursor goes in as looming, spike rates come out.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace SnakeHud
{
    class Brain
    {
        const int Delay = 3, StepLimit = 100;           // ms; a long gap is not caught up
        readonly int n;
        readonly int[] first, post;
        readonly float[] weight, v, g;
        readonly float[][] queue = new float[Delay][];
        readonly int[] rest;
        readonly int[][] loom = new int[2][];           // 0 left, 1 right
        readonly int[][] escape = new int[2][], startle = new int[2][], steer = new int[2][];
        readonly float[] drive = new float[2], noise = new float[2];
        readonly Random random;
        double at = -1, noiseUntil;
        int tick;
        public readonly Rhythm Gait;
        public double Startle, EscapeLeft, EscapeRight, SteerLeft, SteerRight;    // Hz, smoothed over 0.1 s

        public double Escape { get { return Math.Max(EscapeLeft, EscapeRight); } }
        public double Steer { get { return Math.Max(-1, Math.Min(1, (SteerRight - SteerLeft) / 60)); } }     // + = right

        public static Brain Load(int seed)
        {
            return new Brain(File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fly.txt")), seed);
        }

        Brain(string[] lines, int seed)
        {
            random = new Random(seed);
            Gait = new Rhythm(new Random(seed + 1));
            string[] head = lines[0].Split(' ');
            n = int.Parse(head[0]);
            int m = int.Parse(head[1]);
            if (lines.Length < 1 + n + m) throw new FormatException("fly.txt: cut short");
            List<int>[] lo = New(), es = New(), st = New(), tu = New();
            for (int i = 0; i < n; i++)
            {
                string[] p = lines[1 + i].Split(' ');
                int side = p[1] == "l" ? 0 : 1;
                if (p[0] == "LC4" || p[0] == "LPLC2") lo[side].Add(i);
                else if (p[0] == "DNp01") st[side].Add(i);
                else if (p[0] == "DNp02" || p[0] == "DNp11") es[side].Add(i);
                else if (p[0] == "DNa01" || p[0] == "DNa02") tu[side].Add(i);
            }
            for (int s = 0; s < 2; s++)
            {
                if (lo[s].Count == 0 || st[s].Count == 0 || es[s].Count == 0 || tu[s].Count == 0) throw new FormatException("fly.txt: a neuron type is missing");
                loom[s] = lo[s].ToArray(); startle[s] = st[s].ToArray(); escape[s] = es[s].ToArray(); steer[s] = tu[s].ToArray();
            }
            first = new int[n + 1]; post = new int[m]; weight = new float[m];
            int[] from = new int[m], to = new int[m], syn = new int[m], next = new int[n];
            for (int k = 0; k < m; k++)
            {
                string[] p = lines[1 + n + k].Split(' ');
                from[k] = int.Parse(p[0]); to[k] = int.Parse(p[1]); syn[k] = int.Parse(p[2], CultureInfo.InvariantCulture);
                first[from[k] + 1]++;
            }
            for (int i = 0; i < n; i++) { first[i + 1] += first[i]; next[i] = first[i]; }
            for (int k = 0; k < m; k++) { int j = next[from[k]]++; post[j] = to[k]; weight[j] = 0.275f * syn[k]; }
            v = new float[n]; g = new float[n]; rest = new int[n];
            for (int d = 0; d < Delay; d++) queue[d] = new float[n];
        }

        static List<int>[] New() { return new[] { new List<int>(), new List<int>() }; }

        // left, right: how strongly something looms on that side, 0..1
        public void Sense(double now, double left, double right)
        {
            drive[0] = (float)(80 * Math.Min(1, left) / 1000);          // chance of a forced spike per ms
            drive[1] = (float)(80 * Math.Min(1, right) / 1000);
            if (now >= noiseUntil)
            {
                // nothing to see: a little uneven current into the steering neurons makes it wander
                for (int s = 0; s < 2; s++) noise[s] = (float)(random.NextDouble() * 0.05);
                noiseUntil = now + 2 + 4 * random.NextDouble();
            }
            if (at < 0 || now - at > StepLimit / 1000.0) at = now - StepLimit / 1000.0;
            for (; at + 0.001 <= now; at += 0.001) Step();
        }

        void Step()
        {
            float[] arriving = queue[tick % Delay];
            for (int i = 0; i < n; i++)
            {
                g[i] += arriving[i];
                arriving[i] = 0;
                if (rest[i] > 0) { rest[i]--; v[i] = 0; }
                else v[i] += (g[i] - v[i]) / 20;
                g[i] -= g[i] / 5;
                if (g[i] < 1e-4f && g[i] > -1e-4f) g[i] = 0;          // tiny leftovers are very slow to compute with
                if (v[i] < 1e-4f && v[i] > -1e-4f) v[i] = 0;
            }
            for (int s = 0; s < 2; s++)
            {
                if (drive[s] > 0) foreach (int i in loom[s]) if (random.NextDouble() < drive[s]) v[i] = 8;
                foreach (int i in steer[s]) if (random.NextDouble() < noise[s]) v[i] = 8;
            }
            // what is sent now arrives Delay steps later (the slot just emptied comes round again then)
            for (int i = 0; i < n; i++)
            {
                if (v[i] <= 7) continue;
                v[i] = 0; rest[i] = 2;
                for (int k = first[i]; k < first[i + 1]; k++) arriving[post[k]] += weight[k];
            }
            Startle += (Rate(startle[0], startle[1]) - Startle) / 100;
            EscapeLeft += (Rate(escape[0]) - EscapeLeft) / 100;
            EscapeRight += (Rate(escape[1]) - EscapeRight) / 100;
            SteerLeft += (Rate(steer[0]) - SteerLeft) / 100;
            SteerRight += (Rate(steer[1]) - SteerRight) / 100;
            tick++;
        }

        // Hz of this step: a neuron that spiked in it has just been set to rest for 2 ms
        double Rate(int[] cells)
        {
            int c = 0;
            foreach (int i in cells) if (rest[i] == 2 && v[i] == 0) c++;
            return 1000.0 * c / cells.Length;
        }

        double Rate(int[] a, int[] b) { return (Rate(a) + Rate(b)) / 2; }
    }
}
