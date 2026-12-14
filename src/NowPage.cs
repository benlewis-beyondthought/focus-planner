using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace FocusPlanner
{
    /// <summary>The current session: time left, progress, the next step, and the day's numbers.</summary>
    public class NowPage : IslandPage
    {
        readonly Engine e;
        readonly IslandView island;
        const int Names = 4;   // How many carried-over tasks are named.
        readonly StackPanel col = new StackPanel();
        TextBlock time;
        RoundButton round;
        DayStrip strip;
        string key = "", phase;
        bool ledger;     // The list behind the time balance is open.
        FinishPicker finish;   // The choice of a finish time, while it is open.
        string finishDay;
        IslandModel m;

        public NowPage(Engine e, IslandView island)
        {
            this.e = e; this.island = island;
            Root = col;
            Refresh();
        }

        public override void Refresh()
        {
            m = IslandModel.From(e);
            if (finish != null && finishDay != Clock.Today) finish = null;
            if (finish != null) finish.Update();
            string k = string.Join("|", new[] { m.phase, (finish != null).ToString(), Clock.Today + Planner.Finish(e.D, Clock.Today), m.open ? Planner.Left(e.D, Clock.Now).ToString() : "", m.title, m.meta, m.note, m.act, m.paused.ToString(), m.late.ToString(), m.next == null ? "" : m.next.id,
                string.Join(",", m.stats.Select(s => s.label + s.value + s.note)), m.why == null ? "" : m.why.id, ledger ? string.Join(",", Planner.Ledger(e.D, Clock.Today).Select(x => x.Key.id + Math.Round(x.Value))) : "" });
            if (k != key)
            {
                key = k;
                string focused = Focused();
                bool held = finish != null && finish.Holds;
                bool turned = phase != null && phase != m.phase;
                phase = m.phase;
                Build(turned);
                if (focused != null) Refocus(focused);
                if (held) finish.Hold();
                if (turned && island.IsOpen && Motion.On) { col.BeginAnimation(UIElement.OpacityProperty, null); col.Opacity = 0; Motion.Fade(col, 1, 220, 0); }
            }
            if (time != null) time.Text = m.time;
            if (round != null) round.Show(m, true);
            if (strip != null) strip.Show(e.D, Clock.Now);
        }

        /// <summary>Escape: closes the choice of a finish time.</summary>
        public override bool Cancel()
        {
            if (finish == null) return false;
            Choose();
            return true;
        }

        void Choose()
        {
            finishDay = Clock.Today;
            finish = finish == null ? new FinishPicker(e, finishDay, 360, island.EndDay) : null;
            Refresh();
        }

        FrameworkElement Until(string says, double size) { return FinishPicker.Opener(e.D, Clock.Today, says, size, finish != null, Choose); }

        /// <summary>The name of the button that has the keyboard focus. Rebuilding the page must not lose it.</summary>
        string Focused()
        {
            var f = Keyboard.FocusedElement as Tap;
            return f != null && col.IsAncestorOf(f) ? AutomationProperties.GetName(f) : null;
        }

        void Refocus(string name)
        {
            var all = new List<Tap>();
            Find(col, all);
            var to = all.FirstOrDefault(b => AutomationProperties.GetName(b) == name) ?? all.FirstOrDefault();
            if (to != null) to.Loaded += delegate { to.Focus(); };
        }

        static void Find(DependencyObject o, List<Tap> all)
        {
            foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) { if (c is Tap) all.Add((Tap)c); else Find(c, all); }
        }

        void Build(bool turned)
        {
            col.Children.Clear();
            time = null; strip = null;

            var head = new DockPanel();
            // The same button as in the taskbar, only larger.
            // Adding a task is what the plus beside the tabs and the hours are for.
            round = null;
            if (m.act != "add")
            {
                round = new RoundButton(56, island.Act) { Margin = new Thickness(-2, 0, 14, 0) };
                round.Show(m, true);
                head.Children.Add(round);
            }
            if (m.showTime)
            {
                time = U.Mid(U.At(U.Text(m.time, 28, 40, m.paused ? C.Muted : C.Text, 600), 16, 0, 0, 0));
                U.Named(time, "Time left in this " + (m.phase == "break" ? "break" : "session"));
                DockPanel.SetDock(time, Dock.Right);
                head.Children.Add(time);
            }
            UIElement meta = U.Ellipsis(U.Text(m.meta, 12, 18, C.Muted));
            if (m.act == "add")
            {
                int left = Planner.Left(e.D, Clock.Now);
                meta = U.Left(U.At(Until(left > 0 ? Fmt.Dur(left) + " left until " + Fmt.Time(Planner.Finish(e.D, Clock.Today)) : null, 12), -8, 0, 0, 0));
            }
            head.Children.Add(U.Mid(U.Col(1, U.Ellipsis(U.Text(m.title, 15, 20, C.Text, 600)), meta)));
            col.Children.Add(head);

            if (!m.open) col.Children.Add(Day());
            else if (m.act == "add" && finish == null) col.Children.Add(OpenDay());   // The slider takes its place.
            if (finish != null) col.Children.Add(U.At(finish, 0, 16, 0, 0));
            if (m.controls && e.R.mode != "review") col.Children.Add(Controls());
            else if (m.phase == "over")
            {
                col.Children.Add(U.At(U.Row(8, U.Box(6, 6, C.Amber, 3), U.Text("Over estimate. Continue, split the task, or carry it over?", 13, 20, C.Tertiary)), 0, 16, 0, 0));
                col.Children.Add(U.At(U.Row(8, U.Pill("Continue", true, e.AnswerOver), U.Pill("Split", false, Split), U.Pill("Carry over", false, delegate { e.Resolve(e.Current, Status.Carried); })), 0, 8, 0, 0));
            }
            else if (m.phase == "finished")
            {
                col.Children.Add(U.At(U.Text(m.note, 13, 20, C.Tertiary), 0, 14, 0, 0));
                var review = U.Pill("Review the work", false, e.Review);
                var next = m.next;
                if (next == null) col.Children.Add(U.At(U.Row(8, review), 0, 8, 0, 0));
                else
                {
                    var start = U.Pill("Start " + next.title, true, delegate { e.Start(next); });
                    start.MaxWidth = 222;
                    col.Children.Add(U.At(U.Row(8, start, review), 0, 8, 0, 0));
                }
            }
            else if (m.phase == "day")
            {
                col.Children.Add(U.At(U.Ellipsis(U.Text(m.note, 13, 20, C.Tertiary)), 0, 14, 0, 0));
                // One is named in that sentence already.
                if (m.carried.Count > 1) col.Children.Add(U.At(U.Col(2, m.carried.Take(Names).Select(t => (UIElement)U.Ellipsis(U.Text(t, 12, 18, C.Muted))).Concat(m.carried.Count > Names ? new UIElement[] { U.Text("and " + (m.carried.Count - Names) + " more", 12, 18, C.Muted) } : new UIElement[0]).ToArray()), 0, 4, 0, 0));
                col.Children.Add(U.At(U.Left(U.Pill("Plan tomorrow", false, delegate { island.Act("tomorrow"); })), 0, 14, 0, 0));
            }
            else if (m.open)
            {
                bool today = m.act == "add";
                if (m.waiting > 0) col.Children.Add(U.At(U.Left(U.Pill("Open inbox (" + m.waiting + ")", false, delegate { island.Inbox(0); })), 0, 16, 0, 0));
                // The finish time has passed, but the day has not.
                if (!today && Planner.Left(e.D, Clock.Now) == 0 && Clock.Now.Hour < 23) col.Children.Add(U.At(U.Left(U.Pill("Work later today", false, Choose)), 0, 16, 0, 0));
                if (m.waiting == 0 && finish == null && (today || Planner.Tasks(e.D, Clock.Day(Clock.Now.AddDays(1))).Count == 0)) col.Children.Add(U.At(U.Text(today ? "Click an hour to add a task, or ask Claude to plan the day" : "Add tasks for tomorrow, or ask Claude to plan it", 12, 16, C.Muted), 0, 14, 0, 0));
            }

            if (m.late) col.Children.Add(U.At(U.Left(U.Pill("End the day", false, island.EndDay)), 0, 16, 0, 0));
            if (m.why != null) col.Children.Add(U.At((FrameworkElement)Ask(e, m.why), 0, 16, 0, 0));
            if (m.stats.Count == 0) { col.Children.Add(new Border { Height = 4 }); return; }
            var stats = new Grid { Margin = new Thickness(0, 18, 0, 0) };
            // Up to four fit in a row.
            int across = m.stats.Count <= 4 ? m.stats.Count : 3;
            // The name of a task needs more room than a number.
            bool named = across == 4 && m.stats[0].value.Length > 9;
            for (int i = 0; i < across; i++) stats.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(!named ? 1 : i == 0 ? 1.24 : i == 1 ? 1.05 : i == 2 ? 0.81 : 0.9, GridUnitType.Star) });
            for (int i = 0; i < m.stats.Count; i++)
            {
                int at = i % across;
                if (at == 0) stats.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                double under = i < across ? 0 : 14;
                var list = m.stats[i].label == IslandModel.Balance ? Planner.Ledger(e.D, Clock.Today) : null;
                bool opens = list != null && list.Count > 0;
                UIElement label = U.Ellipsis(U.Text(m.stats[i].label, 11, 16, C.Soft, 500));
                if (opens) label = U.Row(2, label, U.Icon(ledger ? "M4 8.5L7 5.5l3 3" : "M4 5.5L7 8.5l3-3", 14, C.Soft));
                var st = U.Col(0, label, U.Ellipsis(U.Text(m.stats[i].value, 13, 20, C.Text, 500)));
                if (m.stats[i].note != null) st.Children.Add(U.Ellipsis(U.Text(m.stats[i].note, 11, 16, C.Soft)));
                st.Margin = new Thickness(4.0 * at, under, 8 - 4.0 * at, 0);
                FrameworkElement cell = st;
                if (opens)
                {
                    st.Margin = new Thickness(0);
                    var b = U.Button(st, C.Clear, C.Fill, 8, new Thickness(8, 4, 4, 4), delegate { ledger = !ledger; Refresh(); });
                    b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    b.Margin = new Thickness(4.0 * at - 8, under - 4, 4 - 4.0 * at, -4);
                    b.VerticalAlignment = VerticalAlignment.Top;
                    cell = U.Named(b, IslandModel.Balance + " " + m.stats[i].value + ". " + (ledger ? "Hide" : "Show") + " the tasks");
                }
                Grid.SetColumn(cell, at); Grid.SetRow(cell, i / across);
                stats.Children.Add(cell);
            }
            col.Children.Add(stats);
            if (ledger) col.Children.Add(Tasks());
        }

        /// <summary>Where the time balance comes from: what each task gave or took.</summary>
        UIElement Tasks()
        {
            var rows = Planner.Ledger(e.D, Clock.Today).Select(x => (UIElement)U.Cols("*a", U.Ellipsis(U.Text(x.Key.title, 12, 18, C.Muted)), U.At(U.Text(Fmt.Signed(x.Value), 12, 18, C.Text, 500), 12, 0, 0, 0))).ToArray();
            return U.At(U.Col(4, rows), 0, 14, 0, 0);
        }

        /// <summary>One question about a finished task that missed its estimate by a lot. One click answers it.</summary>
        public static UIElement Ask(Engine e, Block b)
        {
            bool over = b.SavedMin() < 0;
            var said = U.Mid(U.Ellipsis(U.Text(Fmt.Saved(Math.Abs(b.SavedMin())) + (over ? " over" : " under") + " on " + b.title + ". Why?", 13, 20, C.Tertiary)));
            var skip = U.IconButton(U.IconCross, "Skip", C.Clear, C.Fill, 24, delegate { e.Explain(b, ""); });
            var answers = (over ? Why.Over : Why.Under).Select(r => (FrameworkElement)U.Pill(Why.Label(r), false, 28, delegate { e.Explain(b, r); }));
            return U.Col(8, U.Cols("*a", said, skip), U.Wrapped(6, answers));
        }

        /// <summary>The hours of an open day. A click on an hour plans a task there.</summary>
        UIElement OpenDay()
        {
            const double W = 360, H = 44, Gap = 3;
            const int first = Planner.SeeFrom, last = Planner.SeeTo;
            int n = (last - first) / 60, stop = Planner.Finish(e.D, Clock.Today);
            double cell = (W - Gap * (n - 1)) / n, now = Clock.Now.TimeOfDay.TotalMinutes;
            string today = Clock.Today;
            Func<double, double> x = min => { double h = (min - first) / 60; int i = Math.Min(n - 1, (int)h); return i * (cell + Gap) + (h - i) * cell; };
            var c = new Canvas { Width = W, Height = H + 22, Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            for (int i = 0; i < n; i++)
            {
                int start = first + i * 60, at = -1;
                for (int t = Math.Max(start, Planner.Ceil5(now)); t < start + 60 && at < 0; t += 5) if (Planner.IsFree(e.D, today, t, 30, null)) at = t;
                var plus = U.Icon(U.IconPlus, 14, C.Text);
                plus.Opacity = 0;
                var hour = U.Button(plus, C.Fill, at < 0 ? null : C.AccentBorder, 10, new Thickness(0), delegate { island.Add(null, null, null, null, at); });
                hour.Width = cell; hour.Height = H; hour.IsEnabled = at >= 0;
                hour.MouseEnter += delegate { Motion.Fade(plus, 1, 120, 0); };
                hour.MouseLeave += delegate { Motion.Fade(plus, 0, 160, 0); };
                // After the finish time the hours are still there to use, only fainter.
                if (at >= 0 && stop >= 0 && start >= stop) hour.Opacity = 0.5;
                U.Named(hour, "Add a task at " + Fmt.Time(Math.Max(start, at)));
                if (at >= 0) hour.ToolTip = "Add a task at " + Fmt.Time(at);
                U.Put(c, hour, i * (cell + Gap), 0);
                if (i % 5 != 0) continue;
                var label = U.Text(Fmt.Time(start), 11, 16, C.Soft, 500);
                label.Width = 40; label.TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Center;
                U.Put(c, label, i == 0 ? 0 : i * (cell + Gap) - 21.5, H + 6);
            }
            var close = U.Text(Fmt.Time(last), 11, 16, C.Soft, 500);
            close.Width = 40; close.TextAlignment = TextAlignment.Right;
            U.Put(c, close, W - 40, H + 6);
            foreach (var b in Planner.Day(e.D, today).Where(b => !b.Hidden() && b.End() > first && b.start < last))
            {
                double l = x(Math.Max(b.start, first)), r = x(Math.Min(b.End(), last));
                U.Put(c, U.Box(Math.Max(4, r - l), H, C.AccentBorder, 6), l, 0);
            }
            if (now > first && now < last)
            {
                U.Put(c, U.Box(2, H + 4, C.Accent, 1), Math.Round(x(now)) - 1, -4);
                U.Put(c, U.Box(8, 8, C.Accent, 4), Math.Round(x(now)) - 4, -8);
            }
            return c;
        }

        /// <summary>The day as one line, as in the taskbar, with its hours.</summary>
        UIElement Day()
        {
            const double W = 360;
            strip = new DayStrip(16, 8) { Width = W };
            strip.Show(e.D, Clock.Now);
            var c = new Canvas { Width = W, Height = 36, Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            U.Put(c, strip, 0, 0);
            // At the end of the line is when the day ends, and the way to change it.
            var until = Until(null, 11);
            until.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double room = W + 4 - until.DesiredSize.Width;
            U.Put(c, until, room, 14);
            for (int t = (int)strip.Start; strip.At(t) * W < room - 24; t += 180) Hour(c, t, W);
            return c;
        }

        void Hour(Canvas c, int t, double w)
        {
            var label = U.Text(Fmt.Time(t), 11, 16, C.Soft, 500);
            label.Width = 40;
            double at = strip.At(t);
            label.TextAlignment = at < 0.01 ? TextAlignment.Left : at > 0.99 ? TextAlignment.Right : TextAlignment.Center;
            U.Put(c, label, at < 0.01 ? 0 : at > 0.99 ? w - 40 : Math.Round(at * w) - 20, 18);
        }

        UIElement Controls()
        {
            var finish = U.Button(U.Row(6, U.Icon(U.IconCheck14, 14, C.Text), U.Text("Finish task", 13, 20, C.Text, 500)), C.Fill, C.FillHover, 16, new Thickness(12, 0, 14, 0), delegate { e.Finish(e.Current); });
            finish.Height = 32;
            return U.At(U.Left(U.Named(finish, "Finish task")), 0, 14, 0, 0);
        }

        /// <summary>Splitting plans the rest as a new task with its own estimate; the current task can then be finished.</summary>
        void Split()
        {
            var b = e.Current;
            e.AnswerOver();
            island.Add(null, b.title + ", part 2", b.type, null);
        }
    }
}
