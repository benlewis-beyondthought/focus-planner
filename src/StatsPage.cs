using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace FocusPlanner
{
    /// <summary>The numbers of a week: how close the estimates were by type of work, so that the next ones get better. Any earlier week can be looked at.
    /// Blue is focus time, grey is what is left of the plan, and amber is what went over an estimate.</summary>
    public class StatsPage : IslandPage
    {
        const double Inner = 360;
        readonly Engine e;
        readonly IslandView island;
        readonly ContentControl body = new ContentControl { Focusable = false };
        string key = "";
        int weeks;   // 0 is this week, -1 the one before.
        int chart;   // 0 is the time balance, 1 is focus time.

        public StatsPage(Engine e, IslandView island)
        {
            this.e = e; this.island = island;
            Width = Inner + 40;
            Root = body;
            Refresh();
        }

        public override void Refresh()
        {
            string k = e.Version + Clock.Today + weeks + "|" + Planner.Wasted(e.D, Clock.Today);
            if (k == key) return;
            key = k;
            // An earlier week is read as it ended.
            DateTime now = weeks == 0 ? Clock.Now : Planner.Monday(Clock.Now).AddDays(7 * weeks + 6).AddHours(23), monday = Planner.Monday(now);
            var rows = Planner.WeekRows(e.D, now);
            var days = Planner.WeekDays(e.D, now);
            var patterns = weeks == 0 ? Planner.Patterns(e.D, now) : new List<Pattern>();

            var parts = new List<UIElement> { Heading(monday) };
            if (rows.Count == 0 && patterns.Count == 0 && days.All(d => d.planned == 0 && d.actual == 0) && !Planner.InWeek(e.D, monday).Any() && Planner.WastedInWeek(e.D, monday).Count == 0) parts.Add(Empty());
            else
            {
                if (rows.Count > 0) parts.Add(Summary(rows));
                parts.Add(Days(days, monday));
                if (rows.Count + patterns.Count > 0) if (e.D.sites.Count > 0 || Planner.WastedInWeek(e.D, monday).Count > 0) parts.Add(Wasted(monday));
                parts.Add(Types(rows, patterns));
                var notes = new List<UIElement>();
                string reasons = Reasons(monday), left = Unfinished(monday), paused = Pauses(days, monday);
                if (reasons != null) notes.Add(U.Wrap(U.Text(reasons, 12, 16, C.Muted)));
                if (left != null) notes.Add(U.Text(left, 12, 16, C.Muted));
                if (paused != null) notes.Add(U.Text(paused, 12, 16, C.Muted));
                if (rows.Count > 0 && !Planner.SameIntervals(e.D, now)) notes.Add(U.Wrap(U.Text("Session lengths changed during the week, so the numbers don't compare like for like.", 12, 16, C.Muted)));
                if (notes.Count > 0) parts.Add(U.Col(4, notes.ToArray()));
            }
            body.Content = U.Col(20, parts.ToArray());
        }

        /// <summary>As tall as the heading of the Today page, so the heading stays put from one to the other.</summary>
        UIElement Heading(DateTime monday)
        {
            string first = Clock.Day(monday);
            var back = U.IconButton(U.IconBack14, "Earlier week", C.Clear, C.Fill, 24, delegate { weeks--; Refresh(); });
            var forward = U.IconButton(U.IconForward14, "Later week", C.Clear, C.Fill, 24, delegate { weeks++; Refresh(); });
            back.IsEnabled = e.D.blocks.Any(b => b.status != Status.Inbox && string.CompareOrdinal(b.date, first) < 0);
            forward.IsEnabled = weeks < 0;
            var g = U.Cols("a*aa", U.Mid(U.Text("Stats", 14, 20, C.Text, 600)), new Border(), U.Mid(U.Text(Fmt.WeekRange(monday, monday.AddDays(6)), 12, 16, C.Muted)), U.At(U.Row(0, back, forward), 6, 0, -5, 0));
            g.Height = 24;
            return g;
        }

        static UIElement Empty()
        {
            var title = U.Text("Nothing to review yet", 14, 20, C.Text, 600);
            var say = U.Wrap(U.Text("Finish a few tasks, and this shows how close your estimates are.", 13, 20, C.Muted));
            title.TextAlignment = say.TextAlignment = TextAlignment.Center;
            say.MaxWidth = 250;
            return U.At(U.Col(0, title, say), 0, 24, 0, 44);
        }

        // ---- The week in one line ----

        /// <summary>Laid out like the top of the Now page: a ring, what it means, and the detail.</summary>
        static UIElement Summary(List<WeekRow> rows)
        {
            double est = rows.Sum(r => r.est), act = rows.Sum(r => r.actual), accuracy = act / est;
            int off = (int)Math.Round(Math.Abs(accuracy - 1) * 100);
            string tasks = Fmt.Count(rows.Sum(r => r.tasks), "task", "tasks"), saved = Fmt.Saved(est - act);

            var ring = new SessionRing(56);
            // Close enough is full and green. Far over is amber.
            ring.Show(Math.Min(1, accuracy), accuracy >= 1.15 ? C.Amber : C.Done);
            var number = U.Text(Fmt.Ratio(accuracy), 14, 20, C.Text, 600);
            number.FontFamily = U.Display;
            number.HorizontalAlignment = HorizontalAlignment.Center;
            var dial = new Grid { Width = 56, Height = 56, Margin = new Thickness(-2, 0, 14, 0), ToolTip = "Accuracy: actual time divided by estimated time. 1.00 is exactly as estimated." };
            dial.Children.Add(ring); dial.Children.Add(U.Mid(number));

            var title = U.Text(off == 0 ? "Exactly as estimated" : off + "% " + (accuracy > 1 ? "longer" : "less time") + " than estimated", 15, 20, C.Text, 600);
            var meta = U.Text((Math.Round(est - act) == 0 ? "" : saved.EndsWith("over") ? saved + " across " : saved + " saved across ") + tasks, 12, 16, C.Muted);
            return U.Cols("a*", dial, U.Mid(U.Col(2, title, meta)));
        }

        // ---- Per day ----

        const double ChartH = 18 + 88 + 8 + 20;

        /// <summary>The week, day by day: its time balance, or its focus time.</summary>
        UIElement Days(List<DayFocus> days, DateTime monday)
        {
            ContentControl plot = new ContentControl { Focusable = false }, legend = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            Segmented pick = null;
            Action<int> show = i =>
            {
                chart = i;
                pick.Select(i);
                legend.Content = i == 0 ? U.Row(12, Key(C.Accent, "Saved"), Key(C.Amber, "Spent")) : days.Any(d => d.paused >= 1) ? U.Row(12, Key(C.Accent, "Done"), Key(C.Amber, "Paused"), Key(C.Grip, "Planned")) : U.Row(12, Key(C.Accent, "Done"), Key(C.Grip, "Planned"));
                plot.Content = i == 0 ? BalanceChart(days, monday) : FocusChart(days);
            };
            pick = new Segmented(new[] { "Time balance", "Focus time" }, false, i => show(i));
            show(chart);
            return U.Col(8, U.Cols("a*", pick, legend), plot);
        }

        /// <summary>Above the line: won back. Below it: spent. The closer to the line, the better the estimates.</summary>
        UIElement BalanceChart(List<DayFocus> days, DateTime monday)
        {
            const double plot = 74, bar = 28, head = 16;
            var all = days.Select(d => Planner.Balance(e.D, Clock.Day(d.date))).ToList();
            double up = Math.Max(10, all.Max()), down = Math.Max(10, -all.Min()), scale = plot / Math.Max(60, up + down), slot = Inner / days.Count, zero = Math.Round(head + plot * up / (up + down));
            var c = new Canvas { Width = Inner, Height = ChartH };
            U.Put(c, U.Box(Inner, 1, C.Fill, 0), 0, zero);
            for (int i = 0; i < days.Count; i++)
            {
                double mid = slot * i + slot / 2, v = all[i];
                bool some = Math.Round(v) != 0, any = some || Planner.Day(e.D, Clock.Day(days[i].date)).Any(b => b.Measured());
                if (some)
                {
                    double h = Math.Max(4, Math.Round(Math.Abs(v) * scale) - 2);
                    U.Put(c, U.Box(bar, h, v > 0 ? C.Accent : C.Amber, Math.Min(8, h / 2)), mid - bar / 2, v > 0 ? zero - 2 - h : zero + 3);
                    Centre(c, U.Text(Fmt.SignedShort(v), 11, 16, C.Muted), mid, slot, v > 0 ? zero - 2 - h - 16 : zero + 3 + h);
                }
                else if (any) U.Put(c, U.Box(bar, 5, C.Done, 2.5), mid - bar / 2, zero - 2);
                string say = any ? Fmt.Signed(v) : "nothing finished";
                Day(c, days[i].date, mid, slot, i, "balance " + say);
            }
            double miss = Planner.AverageMiss(e.D, monday), was = Planner.AverageMiss(e.D, monday.AddDays(-7));
            if (miss < 0) return c;
            return U.Col(8, c, U.Wrap(U.Text("Average miss: " + Fmt.Saved(miss) + " per task" + (was < 0 ? "" : ", " + Fmt.Saved(was) + " the week before"), 12, 16, C.Muted)));
        }

        /// <summary>The name of a day, and the numbers that show when it is pointed at.</summary>
        static void Day(Canvas c, DateTime date, double mid, double slot, int i, string say)
        {
            bool today = date == Clock.Now.Date;
            string name = date.ToString("ddd", CultureInfo.InvariantCulture);
            var label = new Border { Height = 20, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 0, 8, 0), Background = U.B(today ? C.Solid : C.Clear), Child = U.Mid(U.Text(name, 11, 16, today ? C.OnSolid : C.Soft, today ? 600 : 500)) };
            Centre(c, label, mid, slot, ChartH - 20);
            var hit = U.Button(null, C.Clear, null, 4, new Thickness(0), null);
            hit.Width = slot; hit.Height = c.Height; hit.Cursor = null; hit.Still = true; hit.Focusable = false; hit.ToolTip = char.ToUpperInvariant(say[0]) + say.Substring(1);
            U.Named(hit, name + ": " + say);
            U.Put(c, hit, slot * i, 0);
        }

        static UIElement FocusChart(List<DayFocus> days)
        {
            const double plot = 88, bar = 28;
            double top = Math.Max(120, days.Max(d => Math.Max(d.actual, d.planned) + d.paused)), scale = plot / top, slot = Inner / days.Count;
            var c = new Canvas { Width = Inner, Height = ChartH };
            for (int i = 0; i < days.Count; i++)
            {
                var d = days[i];
                double mid = slot * i + slot / 2, y = 18 + plot;
                // From the bottom up: done, what went to pauses, then what is left of the plan.
                var pieces = new List<KeyValuePair<double, string>>();
                if (d.actual >= 1) pieces.Add(new KeyValuePair<double, string>(d.actual, C.Accent));
                if (d.paused >= 1) pieces.Add(new KeyValuePair<double, string>(d.paused, C.Amber));
                if (d.planned - d.actual >= 1) pieces.Add(new KeyValuePair<double, string>(d.planned - d.actual, C.Fill));
                if (pieces.Count == 0) U.Put(c, U.Box(bar, 6, C.Fill, 3), mid - bar / 2, y - 6);
                foreach (var p in pieces)
                {
                    double h = Math.Max(6, Math.Round(p.Key * scale) - 2);
                    y -= h;
                    U.Put(c, U.Box(bar, h, p.Value, Math.Min(8, h / 2)), mid - bar / 2, y);
                    y -= 2;
                }
                double shown = d.actual >= 1 ? d.actual : d.planned;
                if (shown >= 1) Centre(c, U.Text(Fmt.Dur(shown), 11, 16, d.actual >= 1 ? C.Muted : C.Soft), mid, slot, y - 16);

                Day(c, d.date, mid, slot, i, Fmt.DurFull(d.actual) + (d.planned > 0 ? " of " + Fmt.DurFull(d.planned) + " planned" : " of focus") + (d.paused >= 1 ? ", paused " + Fmt.Dur(d.paused) : ""));
            }
            return c;
        }

        static void Centre(Canvas c, FrameworkElement el, double mid, double width, double top)
        {
            el.HorizontalAlignment = HorizontalAlignment.Center;
            U.Put(c, new Grid { Width = width, Children = { el }, IsHitTestVisible = false }, mid - width / 2, top);
        }

        static UIElement Key(string color, string name) { return U.Row(5, U.Mid(U.Box(7, 7, color, 3.5)), U.Text(name, 11, 16, C.Soft)); }

        // ---- By type of work ----

        UIElement Types(List<WeekRow> rows, List<Pattern> patterns)
        {
            var all = new List<UIElement> { U.Cols("*aa", U.Text("Type of work", 12, 16, C.Soft, 500), U.Text("Estimated → actual", 12, 16, C.Soft), Last(U.Text("Accuracy", 12, 16, C.Soft))) };
            double most = rows.Count == 0 ? 1 : rows.Max(r => Math.Max(r.est, r.actual));
            foreach (var r in rows) all.Add(Type(r.type, r, patterns.FirstOrDefault(p => p.type == r.type), most));
            // A pattern in work that has not come up yet this week.
            foreach (var p in patterns.Where(p => rows.All(r => r.type != p.type))) all.Add(Type(p.type, null, p, most));
            return U.Col(14, all.ToArray());
        }

        // ---- Time wasted ----

        /// <summary>The time on each time-wasting site, the worst first.</summary>
        UIElement Wasted(DateTime monday)
        {
            var sites = Planner.WastedInWeek(e.D, monday);
            double all = sites.Sum(s => s.Value), before = Planner.WastedInWeek(e.D, monday.AddDays(-7)).Sum(s => s.Value);
            string said = Fmt.Dur(all) + (before >= 1 ? " · " + Fmt.Dur(before) + " the week before" : "");
            var edit = U.Named(U.Pill("Sites", false, 24, island.Sites), "Choose the sites");
            var col = new List<UIElement> { U.Cols("a*a", U.Mid(U.Text("Time wasted", 12, 16, C.Soft, 500)), U.Mid(U.At(U.Ellipsis(U.Text(said, 12, 16, C.Muted)), 8, 0, 0, 0)), edit) };
            foreach (var s in sites)
                col.Add(U.Col(6, U.Cols("*a", U.Ellipsis(U.Text(s.Key, 13, 18, C.Text, 500)), U.Text(Fmt.Dur(s.Value), 13, 18, C.Text, 600)), U.Left(U.Box(Math.Max(6, Math.Round(Inner * s.Value / sites[0].Value)), 6, C.Amber, 3))));
            return U.Col(14, col.ToArray());
        }

        static FrameworkElement Last(TextBlock t) { t.Width = 62; t.TextAlignment = TextAlignment.Right; return t; }

        UIElement Type(string type, WeekRow r, Pattern p, double most)
        {
            var col = new List<UIElement>();
            var name = U.Text(type, 13, 18, C.Text, 500);
            if (r == null) col.Add(name);
            else
            {
                col.Add(U.Cols("*aa", name, U.Text(Fmt.Dur(r.est) + " → " + Fmt.Dur(r.actual), 12, 18, C.Muted), Last(U.Text(Fmt.Ratio(r.Accuracy), 13, 18, C.Text, 600))));
                var c = new Canvas { Width = Inner, Height = 6, ToolTip = Fmt.Count(r.tasks, "task", "tasks") + " · " + Fmt.Saved(r.Saved) + (r.Saved > 0.5 ? " saved" : "") };
                double scale = Inner / most, x = 0, within = Math.Min(r.est, r.actual), rest = Math.Abs(r.est - r.actual);
                double w = Math.Max(6, Math.Round(within * scale) - (rest >= 1 ? 2 : 0));
                U.Put(c, U.Box(w, 6, C.Accent, 3), x, 0);
                x += w + 2;
                if (rest >= 1) U.Put(c, U.Box(Math.Max(4, Math.Min(Inner - x, Math.Round(rest * scale))), 6, r.actual > r.est ? C.Amber : C.Fill, 3), x, 0);
                col.Add(c);
            }
            if (p != null)
            {
                bool on = e.D.corrections.ContainsKey(type);
                string claim = p.ratio > 1 ? Fmt.Short(p.ratio) + "× the estimate, " : (int)Math.Round((1 - p.ratio) * 100) + "% under the estimate, ";
                var text = U.Mid(U.Ellipsis(U.Text(on ? "New estimates start corrected" : claim + Fmt.Word(p.weeks).ToLowerInvariant() + " weeks running", 12, 16, C.Muted)));
                var b = U.Pill(on ? "Undo" : "Adjust", false, 26, delegate { e.Correct(type, on ? 0 : p.ratio); });
                U.Named(b, (on ? "Undo the correction for " : "Adjust estimates for ") + type);
                col.Add(U.Cols("a*a", U.At(U.Mid(U.Box(6, 6, C.Amber, 3)), 0, 0, 8, 0), text, U.At(b, 12, 0, 0, 0)));
            }
            return U.Col(6, col.ToArray());
        }

        /// <summary>"Why tasks missed: interrupted (3), it grew (2)". Null when nobody said.</summary>
        string Reasons(DateTime monday)
        {
            var said = Planner.InWeek(e.D, monday).Where(b => Planner.BigMiss(b) && !string.IsNullOrEmpty(b.reason)).GroupBy(b => b.reason).OrderByDescending(g => g.Count()).Select(g => Why.Label(g.Key).ToLowerInvariant() + " (" + g.Count() + ")").ToList();
            return said.Count == 0 ? null : "Why tasks missed: " + string.Join(", ", said);
        }

        /// <summary>"Paused 5 times, 1h 20m · 2h the week before". Null when there was no pause.</summary>
        string Pauses(List<DayFocus> days, DateTime monday)
        {
            double all = Math.Floor(days.Sum(d => d.paused)), before = Math.Floor(Planner.WeekDays(e.D, monday.AddDays(-7)).Sum(d => d.paused));
            if (all < 1) return null;
            int times = days.Sum(d => Planner.Pauses(e.D, Clock.Day(d.date)).Count);
            return "Paused " + (times == 1 ? "once" : times + " times") + ", " + Fmt.Dur(all) + (before >= 1 ? " · " + Fmt.Dur(before) + " the week before" : "");
        }

        /// <summary>Null when there is nothing to say.</summary>
        string Unfinished(DateTime monday)
        {
            var week = Planner.InWeek(e.D, monday).ToList();
            int carried = week.Count(b => b.status == Status.Carried), dropped = week.Count(b => b.status == Status.Abandoned);
            if (carried + dropped == 0) return null;
            int before = Planner.InWeek(e.D, monday.AddDays(-7)).Count(b => b.Hidden());
            var said = new List<string>();
            if (carried > 0) said.Add(carried + " carried over");
            if (dropped > 0) said.Add(dropped + " abandoned");
            return string.Join(", ", said) + (before > 0 ? " · " + before + " the week before" : "");
        }
    }
}
