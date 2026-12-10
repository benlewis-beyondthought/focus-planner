using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace FocusPlanner
{
    /// <summary>Values that move like springs. A new target takes over mid-flight and keeps the speed, so nothing ever jumps or waits.</summary>
    public class Spring
    {
        readonly double[] x, v, to;
        readonly double rest;
        readonly Action<double[]> set;
        double w = 16, z = 0.85;

        /// <param name="rest">How close to the target counts as arrived, in the unit of the value.</param>
        public Spring(double rest, Action<double[]> set, params double[] start)
        {
            this.rest = rest; this.set = set;
            x = (double[])start.Clone(); to = (double[])start.Clone(); v = new double[start.Length];
        }

        public double Target(int i) { return to[i]; }
        public double At(int i) { return x[i]; }
        public double[] Now { get { return x; } }

        /// <param name="response">Roughly how long it takes, in seconds.</param>
        /// <param name="damping">1 stops dead; lower overshoots a little.</param>
        public void Go(double response, double damping, params double[] target)
        {
            if (!Motion.On) { Jump(target); return; }
            w = 2 * Math.PI / response; z = damping;
            Array.Copy(target, to, to.Length);
            Motion.Run(this);
        }

        public void Jump(params double[] target)
        {
            Array.Copy(target, to, to.Length); Array.Copy(target, x, x.Length); Array.Clear(v, 0, v.Length);
            Motion.Stop(this);
            set(x);
        }

        /// <summary>Moves on by a moment. False when it has come to rest.</summary>
        public bool Step(double dt)
        {
            bool moving = false;
            int n = Math.Max(1, (int)Math.Ceiling(dt * 240));
            double h = dt / n;
            for (int i = 0; i < x.Length; i++)
            {
                for (int k = 0; k < n; k++) { v[i] += (w * w * (to[i] - x[i]) - 2 * z * w * v[i]) * h; x[i] += v[i] * h; }
                if (Math.Abs(to[i] - x[i]) > rest || Math.Abs(v[i]) > rest * 10) moving = true;
            }
            if (!moving) { Array.Copy(to, x, x.Length); Array.Clear(v, 0, v.Length); }
            set(x);
            return moving;
        }
    }

    public static class Motion
    {
        /// <summary>Set by the tests, which have no screen to draw frames on.</summary>
        public static bool Off;
        static readonly List<Spring> live = new List<Spring>();
        static TimeSpan last;
        static bool hooked;

        /// <summary>False when the user has turned animations off in Windows.</summary>
        public static bool On { get { return !Off && SystemParameters.ClientAreaAnimation; } }

        internal static void Run(Spring s)
        {
            if (!live.Contains(s)) live.Add(s);
            if (hooked) return;
            hooked = true; last = TimeSpan.Zero;
            CompositionTarget.Rendering += Frame;
        }

        internal static void Stop(Spring s) { live.Remove(s); }

        static void Frame(object sender, EventArgs a)
        {
            var t = ((RenderingEventArgs)a).RenderingTime;
            if (t == last) return;
            double dt = last == TimeSpan.Zero ? 1 / 60.0 : Math.Min(1 / 30.0, (t - last).TotalSeconds);
            last = t;
            foreach (var s in live.ToArray()) if (!s.Step(dt)) live.Remove(s);
            if (live.Count > 0) return;
            CompositionTarget.Rendering -= Frame;
            hooked = false;
        }

        public static void Fade(UIElement el, double to, int ms, int wait)
        {
            if (!On) { el.BeginAnimation(UIElement.OpacityProperty, null); el.Opacity = to; return; }
            el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(wait), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        /// <summary>Comes into, or goes out of, focus. The effect is removed at the end, so that resting text is perfectly sharp.</summary>
        public static void Blur(UIElement el, bool sharp, int ms, int wait)
        {
            if (!On || RenderCapability.Tier >> 16 < 2) { el.Effect = null; return; }
            var blur = new BlurEffect { Radius = sharp ? 12 : 0, RenderingBias = RenderingBias.Performance };
            el.Effect = blur;
            var a = new DoubleAnimation(sharp ? 0 : 12, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(wait), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            a.Completed += delegate { if (el.Effect == blur) el.Effect = null; };
            blur.BeginAnimation(BlurEffect.RadiusProperty, a);
        }
    }
}
