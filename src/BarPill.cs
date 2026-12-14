using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace FocusPlanner
{
    /// <summary>The whole day as one thin line: a capsule for every block, and a faint one for every free hour.</summary>
    public class DayStrip : FrameworkElement
    {
        public class Part { public double from, to; public string kind; }

        List<Pause> pauses = new List<Pause>();
        List<Part> parts = new List<Part>();
        double start = 0, end = 1440, now;
        readonly double thick;
        public DayStrip(double height, double thick) { this.thick = thick; Height = height; UseLayoutRounding = false; IsHitTestVisible = false; }

        /// <summary>Where a time is, from 0 at the left to 1 at the right.</summary>
        public double At(double minutes) { return (minutes - start) / (end - start); }
        public double Start { get { return start; } }
        public double End { get { return end; } }

        public void Show(Data d, DateTime t)
        {
            now = t.TimeOfDay.TotalMinutes;
            parts = Parts(d, Clock.Day(t), now);
            start = parts[0].from; end = parts[parts.Count - 1].to;
            pauses = Planner.Pauses(d, Clock.Day(t));
            InvalidateVisual();
        }

        /// <summary>The day from its start to its end, without holes: "free", "planned", "now" (the part of the running task that has passed), "next" (the rest of it), "done" or "missed".</summary>
        public static List<Part> Parts(Data d, string date, double now)
        {
            var all = new List<Part>();
            var blocks = Planner.Day(d, date).Where(b => !b.Hidden() && b.len > 0 && b.kind != Kind.Rest && b.kind != Kind.Buffer).ToList();
            int begin = Planner.StartOf(d), finish = Planner.Finish(d, date);
            double at = blocks.Count == 0 ? begin : Math.Min(begin, blocks.Min(b => b.start));
            // Without a finish time, the day goes on past its last block, so that the line still shows how it is going.
            double last = Math.Max(at + 60, Math.Max(finish >= 0 ? finish : blocks.Count == 0 ? Planner.SeeTo : Math.Min(1440, Math.Max(at + 480, Math.Ceiling(now / 60 + 1) * 60)), blocks.Count == 0 ? 0 : blocks.Max(b => b.End())));
            Action<double> free = to =>
            {
                // Free time is in hours, and parts where the present is.
                while (at < to)
                {
                    double next = Math.Min(to, (Math.Floor(at / 60) + 1) * 60);
                    if (now > at && now < next) next = now;
                    all.Add(new Part { from = at, to = next, kind = "free" });
                    at = next;
                }
            };
            foreach (var b in blocks)
            {
                free(b.start);
                double to = b.End();
                if (to <= at) continue;
                if (b.status == Status.Active)
                {
                    double mid = Math.Max(at, Math.Min(to, now));
                    if (mid > at) all.Add(new Part { from = at, to = mid, kind = "now" });
                    if (to > mid) all.Add(new Part { from = mid, to = to, kind = "next" });
                }
                else
                {
                    string kind = b.status == Status.Finished ? "done" : b.IsTask() && to < now ? "missed" : "planned";
                    double mid = Math.Max(at, Math.Min(to, now));
                    if (mid > at) all.Add(new Part { from = at, to = mid, kind = kind });
                    if (to > mid) all.Add(new Part { from = mid, to = to, kind = kind });
                }
                at = to;
            }
            free(last);
            return all;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 10 || end <= start) return;
            double H = thick;
            double k = ActualWidth / (end - start), y = (Height - H) / 2;
            bool today = now > start && now < end;
            // A pause is a cut in the line, in its own colour.
            var cuts = new List<double[]>();
            foreach (var p in pauses)
            {
                bool going = today && p.to >= now - 0.1;
                double to = going ? (now - start) * k - 3 : (p.to - start) * k - 1, x = Math.Min((p.from - start) * k + 1, to - 4);
                if (x < 0 || to > ActualWidth) continue;
                cuts.Add(new[] { x, to });
                dc.DrawRoundedRectangle(U.B(C.Amber), null, new Rect(x, y, to - x, H), Math.Min(H, to - x) / 2, Math.Min(H, to - x) / 2);
            }
            foreach (var p in parts)
            {
                // Next to the present there is a little more room, so that its mark stands free.
                double x = (p.from - start) * k + (today && p.from == now ? 3 : 1), to = (p.to - start) * k - (today && p.to == now ? 3 : 1);
                if (to - x < 0.5) continue;
                Brush fill = p.kind == "done" ? U.B(C.Done) : p.kind == "now" ? U.B(C.Accent) : p.kind == "next" ? C.Tint(U.B(C.Accent).Color, 0.35)
                    : p.kind == "planned" ? C.Faint(0.42) : p.kind == "missed" ? C.Faint(0.2) : C.Faint(p.to <= now ? 0.07 : 0.15);
                foreach (var c in cuts.Concat(new[] { new[] { to + 2, double.PositiveInfinity } }).OrderBy(c => c[0]))
                {
                    double left = Math.Min(to, c[0] - 2);
                    double r = Math.Min(H, left - x) / 2;
                    if (left - x >= 1) dc.DrawRoundedRectangle(fill, null, new Rect(x, y, left - x, H), r, r);
                    if (c[1] + 2 > x) x = c[1] + 2;
                    if (x >= to) break;
                }
            }
            if (today) dc.DrawRoundedRectangle(U.B(C.Accent), null, new Rect((now - start) * k - 1.25, 0, 2.5, Height), 1.25, 1.25);
        }
    }

    /// <summary>The ring around the button: one part for every session of the task.</summary>
    public class SessionRing : FrameworkElement
    {
        readonly double size, stroke;
        List<Seg> segs = new List<Seg>();
        public SessionRing(double size) { this.size = size; stroke = size > 40 ? 5 : 3; Width = Height = size; UseLayoutRounding = false; IsHitTestVisible = false; }

        public void Show(IslandModel m)
        {
            // Past the estimate there are no parts left to count: the whole ring is amber.
            bool over = m.segs.Any(s => s.color == IslandModel.Amber);
            segs = over ? new List<Seg> { new Seg { fill = 1, color = IslandModel.Amber } }
                : m.segs.Count > 1 && m.segs.Count <= 6 ? m.segs : new List<Seg> { new Seg { fill = m.elapsed, color = m.paused ? IslandModel.Grey : m.tone } };
            InvalidateVisual();
        }

        /// <summary>One part, so full.</summary>
        public void Show(double fill, string color) { segs = new List<Seg> { new Seg { fill = fill, color = color } }; InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            double r = size / 2 - stroke / 2 - size / 28, span = 360.0 / Math.Max(1, segs.Count), gap = segs.Count > 1 ? (stroke + size / 11) / r * 180 / Math.PI : 0;
            for (int i = 0; i < segs.Count; i++)
            {
                double a = i * span + gap / 2, len = span - gap;
                Arc(dc, C.Faint(0.13), r, a, len);
                if (segs[i].fill > 0.005) Arc(dc, U.B(segs[i].color), r, a, len * Math.Min(1, segs[i].fill));
            }
        }

        void Arc(DrawingContext dc, Brush brush, double r, double from, double len)
        {
            double mid = size / 2;
            var pen = new Pen(brush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (len >= 359.9) { dc.DrawEllipse(null, pen, new Point(mid, mid), r, r); return; }
            Func<double, Point> at = deg => { double t = (deg - 90) * Math.PI / 180; return new Point(mid + r * Math.Cos(t), mid + r * Math.Sin(t)); };
            var g = new StreamGeometry();
            using (var s = g.Open()) { s.BeginFigure(at(from), false, false); s.ArcTo(at(from + len), new Size(r, r), 0, len > 180, SweepDirection.Clockwise, true, false); }
            dc.DrawGeometry(null, pen, g);
        }
    }

    /// <summary>The round button that does the next thing: add, start, pause, resume or finish. While a session runs, its ring shows the progress.</summary>
    public class RoundButton : Tap
    {
        readonly double size;
        readonly SessionRing ring;
        readonly Ellipse disc = new Ellipse { IsHitTestVisible = false };
        readonly ContentControl glyph = new ContentControl { Focusable = false, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        string act = "", phase, key;

        /// <param name="act">What to do when it is pressed.</param>
        public RoundButton(double size, Action<string> act)
        {
            this.size = size;
            ring = new SessionRing(size);
            var all = new Grid { Width = size, Height = size };
            all.Children.Add(disc); all.Children.Add(ring); all.Children.Add(glyph);
            U.Dress(this, all, C.Clear, null, size / 2, new Thickness(0), delegate { if (this.act != "open") act(this.act); });
            Width = Height = size;
            if (size > 40) disc.Margin = new Thickness(2);   // As large as the ring.
            double k = size > 40 ? 1.5 : 1;
            glyph.LayoutTransform = new ScaleTransform(k, k);
            MouseEnter += delegate { Paint(); };
            MouseLeave += delegate { Paint(); };
        }

        /// <param name="near">In the taskbar, the pause sign shows only when the pointer is near: 0 is hidden, 1 is shown.</param>
        public void Show(IslandModel m, bool near)
        {
            ring.Show(m);
            U.Show(ring, m.showTime);
            string does = m.act == "start" ? "Start" : m.act == "pause" ? "Pause" : m.act == "resume" ? "Resume" : m.act == "finish" ? "Finish" : m.act == "tomorrow" ? "Tomorrow" : "Add task";
            U.Named(this, (m.act == "pause" || m.act == "resume") && m.phase != "idle" ? does + " session" : size > 40 || (m.act != "start" && m.act != "finish") ? does : does + " " + m.name);
            ToolTip = m.act == "open" ? null : does;
            // It is a button only when there is something to do with it.
            IsHitTestVisible = Focusable = m.act != "open";
            string k = m.act + m.phase;
            if (k == key) return;
            key = k; act = m.act; phase = m.phase;
            Paint();
            glyph.BeginAnimation(OpacityProperty, null);
            glyph.Opacity = act == "pause" && !near ? 0 : 1;
        }

        public void Near(bool on) { if (act == "pause") Motion.Fade(glyph, on ? 1 : 0, 120, 0); }

        void Paint()
        {
            bool add = act == "add" || act == "tomorrow", start = act == "start", finish = act == "finish", full = start || (add && IsMouseOver), check = finish && IsMouseOver;
            U.Show(disc, add || start || phase == "day" || phase == "idle");
            disc.Fill = check ? U.B(C.Done) : full ? U.B(start && IsMouseOver ? C.SolidHover : C.Solid) : add ? U.B(C.AccentSoft) : phase == "day" ? C.Tint(U.B(C.Done).Color, 0.15) : C.Faint(0.08);
            string on = full || check ? C.White : add ? C.Accent : C.Text;
            glyph.Content = act == "tomorrow" ? U.Icon(U.IconForward14, 14, on, 1.75, false)
                : add ? U.Icon(U.IconPlus, 14, on, 1.75, false)
                : finish ? U.Icon(U.IconCheck14, 14, on, 1.75, false)
                : start || act == "resume" ? U.Icon(U.IconPlay14, 14, on, 0, true)
                : act == "pause" ? U.Icon(U.IconPause14, 14, on, 1.75, false)
                : phase == "day" || phase == "finished" ? U.Icon(U.IconCheck14, 14, C.Done, 1.75, false)
                : phase == "idle" ? U.Box(6, 6, C.Muted, 3) : (FrameworkElement)null;
        }
    }

    /// <summary>The closed island in the taskbar. It has no box of its own: it looks like a part of the taskbar, with one button, what is on now, and the day.</summary>
    public class BarPill : Grid
    {
        public const double Round = 10;
        /// <summary>Almost clear. Windows lets a click on a wholly clear pixel through to the taskbar.</summary>
        const string Quiet = "#02808080";

        readonly Tap face;
        readonly RoundButton go;
        readonly TextBlock label, end, detail, wasted;
        /// <summary>The time wasted today, in a place of its own.</summary>
        readonly FrameworkElement lost;
        readonly Grid all;
        readonly DayStrip strip = new DayStrip(10, 4);
        readonly StackPanel words;
        /// <summary>While the island is open: an arrow, and how far the session is. Everything else is in the island.</summary>
        readonly Grid fold = new Grid { Width = 28, Height = 28, Margin = new Thickness(6, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        readonly SessionRing ring = new SessionRing(28);
        readonly Spring width;
        string says;
        /// <summary>The colour of an announcement, behind everything.</summary>
        readonly Border wash = new Border { CornerRadius = new CornerRadius(Round), Opacity = 0, IsHitTestVisible = false };
        bool placed, open, told, detailed;

        /// <summary>As wide as what it says.</summary>
        public double Want { get; private set; }

        public BarPill(Action toggle, Action<string> act)
        {
            HorizontalAlignment = HorizontalAlignment.Left; VerticalAlignment = VerticalAlignment.Bottom;
            width = new Spring(0.1, v => Width = Math.Max(40, v[0]), 200);

            label = U.Ellipsis(U.Text("", 13, 18, C.Text, 600));
            end = U.At(U.Text("", 12, 18, C.Muted, 500), 12, 0, 0, 0);
            // The second line is the day. While something is announced, it is what to know about it, in the same place.
            detail = U.Mid(U.Ellipsis(U.Text("", 11, 14, C.Tertiary, 500)));
            detail.Opacity = 0;
            strip.VerticalAlignment = VerticalAlignment.Center;
            var second = new Grid { Height = 14 };
            second.Children.Add(strip); second.Children.Add(detail);
            wasted = U.Text("", 13, 18, C.Text, 600);
            var line = new Border { Width = 1, Height = 24, Background = C.Faint(0.16), Margin = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            lost = U.Cols("aa", line, U.Col(0, wasted, U.Text("Time wasted", 11, 14, C.Muted, 500)));
            words = U.Col(0, U.Cols("*a", label, end), second);
            all = U.Cols("*a", words, lost);
            face = U.Button(all, Quiet, C.Hover, Round, new Thickness(43, 0, 12, 0), toggle);
            face.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            go = new RoundButton(28, act) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 0, 0, 0) };

            fold.Children.Add(ring); fold.Children.Add(U.Icon("M3.5 5.5L7 9l3.5-3.5", 14, C.Muted, 1.75, false));
            Children.Add(wash); Children.Add(face); Children.Add(go); Children.Add(fold);
            MouseEnter += delegate { go.Near(true); };
            MouseLeave += delegate { go.Near(false); };
        }

        /// <summary>The colour behind an announcement: a break, a session, or a task that is over its estimate.</summary>
        public static Brush Wash(string phase) { return C.Tint(U.B(phase == "over" ? C.Amber : phase == "break" || phase == "day" ? C.Done : C.Accent).Color, WashAlpha); }
        public static double WashAlpha { get { return C.Dark ? 0.26 : 0.16; } }

        static void Turn(UIElement el, double to, int ms, bool animate)
        {
            if (animate && Motion.On) { Motion.Fade(el, to, ms, 0); return; }
            el.BeginAnimation(OpacityProperty, null); el.Opacity = to;
        }

        /// <param name="tell">A session or a break has just begun: say so for a moment, without changing size or place.</param>
        public void Show(IslandModel m, Engine e, bool isOpen, bool tell)
        {
            // On a time-wasting site the pill stays in colour, and the time counts up.
            bool lit = tell || (m.wasting && !isOpen);
            if (lit) wash.Background = Wash(tell ? m.phase : "over");
            if (told != lit) { told = lit; Turn(wash, lit ? 1 : 0, lit ? 260 : 700, placed); }
            wasted.Text = m.wasted;
            U.Show(lost, m.wasted != "");
            // Nothing is said twice.
            bool more = tell && m.meta != "" && m.meta != m.trailing;
            if (more) detail.Text = m.meta;
            if (detailed != more)
            {
                detailed = more;
                Turn(strip, more ? 0 : 1, more ? 160 : 420, placed);
                Turn(detail, more ? 1 : 0, more ? 260 : 200, placed);
            }
            label.Foreground = U.B(m.paused ? C.Muted : C.Text);
            end.Foreground = U.B(m.showTime || m.paused ? C.Text : C.Muted);
            bool turned = says != null && says != m.name;
            says = m.name;
            label.Text = m.name; end.Text = m.trailing;
            bool ends = m.trailing != "" && !(more && m.phase == "idle");
            U.Show(end, ends);
            if (turned && Motion.On && !isOpen) { words.BeginAnimation(OpacityProperty, null); words.Opacity = 0; Motion.Fade(words, 1, 260, 0); }
            strip.Show(e.D, Clock.Now);
            go.Show(m, IsMouseOver);
            ring.Show(m); U.Show(ring, m.showTime);
            if (open != isOpen)
            {
                open = isOpen;
                face.Background = U.B(open ? C.Hover : Quiet);
                U.Show(go, !open); U.Show(fold, open);
                all.BeginAnimation(OpacityProperty, null);
                if (Motion.On && placed) Motion.Fade(all, open ? 0 : 1, open ? 90 : 240, open ? 0 : 80); else all.Opacity = open ? 0 : 1;
            }
            U.Named(face, m.name + (m.trailing == "" ? "" : ", " + m.trailing + (m.showTime && !m.paused ? " left" : "")) + (m.wasted == "" || m.wasting ? "" : ", " + m.wasted + " wasted") + (open ? ". Hide details" : ". Show details"));

            var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
            label.Measure(any); end.Measure(any);
            // A running clock keeps its room, so nothing twitches as the digits change.
            if (more) detail.Measure(any);
            lost.Measure(any);
            double text = Math.Max(more ? detail.DesiredSize.Width : 0, label.DesiredSize.Width + (!ends ? 0 : Math.Max(m.showTime || m.paused ? 48 : 0, end.DesiredSize.Width)));
            // A break or a pause belongs to its task: the pill stays as wide as it was, so the day's line does not move.
            double least = m.phase == "break" || m.phase == "finished" || m.paused || tell ? Want : 0;
            Want = Math.Max(least, Math.Min(300, Math.Ceiling((43 + Math.Max(140, text + 4) + 12) / 2) * 2) + Math.Ceiling(lost.DesiredSize.Width / 2) * 2);
            double to = open ? 40 : Want;
            if (!placed) { placed = true; width.Jump(to); } else if (to != width.Target(0)) width.Go(0.36, 0.82, to);
        }
    }
}
