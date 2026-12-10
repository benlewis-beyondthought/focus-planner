using System;
using System.IO;
using System.Media;

namespace FocusPlanner
{
    /// <summary>Two soft chimes, made here so that there is no sound file: one falls into a break, one rises into a session.</summary>
    public static class Chime
    {
        const int Rate = 44100;
        static SoundPlayer toBreak, toFocus;

        public static void Play(bool isBreak)
        {
            try
            {
                if (toBreak == null) { toBreak = Make(880.0, 587.33); toFocus = Make(587.33, 880.0); }
                (isBreak ? toBreak : toFocus).Play();
            }
            catch { }   // No sound device.
        }

        static SoundPlayer Make(double first, double second) { return new SoundPlayer(new MemoryStream(Wave(first, second))); }

        public static byte[] Wave(double first, double second)
        {
            int n = (int)(Rate * 1.5);
            var s = new MemoryStream();
            var w = new BinaryWriter(s);
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n * 2); w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)Rate, end = Math.Min(1, (n - i) / (Rate * 0.05));
                w.Write((short)(end * 0.13 * short.MaxValue * (Bell(t, first) + Bell(t - 0.16, second))));
            }
            return s.ToArray();
        }

        static double Bell(double t, double f)
        {
            if (t < 0) return 0;
            double attack = Math.Min(1, t / 0.006), a = 2 * Math.PI * f * t;
            return attack * (Math.Sin(a) * Math.Exp(-t * 4.2) + 0.28 * Math.Sin(a * 2) * Math.Exp(-t * 7) + 0.07 * Math.Sin(a * 4) * Math.Exp(-t * 16));
        }
    }
}
