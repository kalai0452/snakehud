// The movement rhythm of the snake: two model neurons that hold each other down and tire (Matsuoka oscillator), the
// usual model of the rhythm generator in a spine. Designed for this snake, not mapped from any animal. It is stepped
// by distance, so the curves stay where they were laid and the body follows through them. An uneven drive makes no two
// curves alike.
using System;

namespace SnakeHud
{
    class Rhythm
    {
        readonly Random random;
        double u1 = 0.1, u2, a1, a2, drive = 1, want = 1, pace = 1, paceWant = 1, left;

        public Rhythm(Random r) { random = r; }

        public double Out { get; private set; }         // about -1..1, one side and then the other

        // px of new path; wave = usual length of one curve pair
        public void Travel(double px, double wave)
        {
            if ((left -= px) <= 0)
            {
                left = wave * (0.4 + random.NextDouble());
                want = 0.55 + 0.9 * random.NextDouble();
                paceWant = 0.75 + 0.5 * random.NextDouble();
            }
            drive += (want - drive) * px / 40;
            pace += (paceWant - pace) * px / 40;
            double h = px * 6.9 / (wave * pace);                    // 6.9 = the oscillator's own period with these constants
            double y1 = Math.Max(0, u1), y2 = Math.Max(0, u2);
            u1 += h * (-u1 - 2.5 * a1 - 2.5 * y2 + drive) / 0.5;
            u2 += h * (-u2 - 2.5 * a2 - 2.5 * y1 + drive) / 0.5;
            a1 += h * (y1 - a1);
            a2 += h * (y2 - a2);
            Out = Math.Max(-1.5, Math.Min(1.5, 2.6 * (y1 - y2)));
        }
    }
}
