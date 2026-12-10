using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace FocusPlanner
{
    /// <summary>Today: the day's time blocks on an hour grid. Pick a block, and its actions appear under the grid.</summary>
    public class TodayPage : IslandPage
    {
        const double Hour = 56, Px = Hour / 60, GridW = 440, CardLeft = 48, CardW = GridW - CardLeft, Tall = 46, Above = 12;
        const string Dot = " · ";

        readonly Engine e;
        readonly IslandView island;
        readonly TextBlock day = U.Text("", 14, 20, C.Text, 600), sub = U.Text("", 12, 16, C.Muted);
        readonly Canvas canvas = new Canvas { Width = GridW, Margin = new Thickness(0, Above, 0, 8), Background = Brushes.Transparent };
        readonly ContentControl foot = new ContentControl { Focusable = false, Margin = new Thickness(0, 12, 0, 0), MinHeight = 28 };
        readonly Button back, forward;
        readonly Dictionary<string, Tap> cards = new Dictionary<string, Tap>();
        string key = "", footKey = "", picked;
        const int from = 0, to = 24;
        int shown = -1;

        // The finish time of the day.
        readonly ContentControl until = new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center }, choice = new ContentControl { Focusable = false };
        FinishPicker finish;
        string finishKey;

        // Dragging a block.
        Block lifted;
        Tap liftedCard;
        FrameworkElement landing;
        TextBlock landingTime;
        readonly List<TextBlock> hours = new List<TextBlock>();
        Spring landingMove;
        bool letGo;

        // Pointing at empty time.
        FrameworkElement ghost;
        TextBlock ghostText;
        int ghostAt = -1;

        public TodayPage(Engine e, IslandView island)
        {
            this.e = e; this.island = island;
            picked = island.Picked; island.Picked = null;
            Width = 480;
            back = U.IconButton(U.IconBack14, "Earlier day", C.Clear, C.Fill, 24, delegate { Turn(-1); });
            forward = U.IconButton(U.IconForward14, "Later day", C.Clear, C.Fill, 24, delegate { Turn(1); });
            Head = U.Col(0, U.Cols("aa*a", U.Mid(day), U.At(U.Row(0, back, forward), 6, 0, 0, 0), new Border(), until), sub, choice);
            Root = U.Col(0, canvas);
            View = Above + 24 + Sight * Px;
            Foot = foot;
            canvas.MouseMove += delegate(object s, MouseEventArgs a) { Hover(Mouse.DirectlyOver == canvas ? a.GetPosition(canvas) : new Point(-1, -1)); };
            canvas.MouseLeave += delegate { Hover(new Point(-1, -1)); };
            canvas.MouseLeftButtonDown += delegate
            {
                if (picked != null) Pick(null);
                else if (ghostAt >= 0) island.Add(null, null, null, null, ghostAt);
            };
            Refresh();
            Top = First();
        }

        /// <summary>The minutes of the day that are in sight at once.</summary>
        const int Sight = 12 * 60;

        /// <summary>Where the grid starts: three hours before now, or just before the first task of another day. From 7:00 to 22:00, unless something is earlier.</summary>
        double First()
        {
            double begin = Planner.StartOf(e.D), now = Clock.Now.TimeOfDay.TotalMinutes;
            var blocks = Planner.Day(e.D, Clock.Day(Clock.Now.AddDays(island.Ahead))).Where(b => !b.Hidden()).ToList();
            double early = blocks.Count == 0 ? begin : Math.Min(begin, blocks.Min(b => b.start));
            double at = Math.Max(Planner.SeeFrom, Math.Min(Planner.SeeTo - Sight, island.Ahead == 0 ? now - 180 : early - 60));
            if (island.Ahead == 0) at = Math.Min(at, now - 30); else at = Math.Min(at, early - 30);
            return Math.Max(0, Y(at) + Above - 36);
        }

        bool Dragging { get { return lifted != null; } }

        /// <summary>Escape: puts a dragged block back, or lets go of the picked one.</summary>
        public override bool Cancel()
        {
            if (Dragging)
            {
                var card = liftedCard;
                letGo = true;
                Settle();
                card.ReleaseMouseCapture();
                Refresh();
                return true;
            }
            if (picked != null) { Pick(null); return true; }
            if (finish == null) return false;
            Choose();
            return true;
        }

        public override void Shown()
        {
            // On a small screen or late in the day, the present comes into sight.
            double present = Y(Clock.Now.TimeOfDay.TotalMinutes) + Above;
            if (island.Ahead == 0 && present > Top + island.InSight - 60) island.ScrollTo(present - island.InSight + 100);
            Tap now;
            if (e.Current != null && cards.TryGetValue(e.Current.id, out now)) now.BringIntoView();
        }

        public override void Refresh()
        {
            if (Dragging) return;
            string today = Clock.Day(Clock.Now.AddDays(island.Ahead));
            Act(today);
            string k = e.Version + "|" + island.Ahead + "|" + Clock.Now.ToString("yyyyMMddHHmm") + "|" + e.R.phase + e.R.running + picked;
            if (k == key) return;
            key = k;
            day.Text = Fmt.LongDay(Clock.Now.AddDays(island.Ahead));
            back.IsEnabled = island.Ahead > 0; forward.IsEnabled = island.Ahead < 13;
            Until(today);
            int tasks = Planner.Tasks(e.D, today).Count, left = island.Ahead == 0 ? Planner.Left(e.D, Clock.Now) : 0;
            if (tasks == 0) sub.Text = left > 0 ? Fmt.Dur(left) + " left" : "";
            else if (island.Ahead > 0) sub.Text = Fmt.Count(tasks, "task", "tasks") + Dot + "focus " + Fmt.Dur(Planner.PlannedFocus(e.D, today));
            else sub.Text = Saved(today);
            U.Show(sub, sub.Text != "");

            var focused = Keyboard.FocusedElement as FrameworkElement;
            var keep = focused == null ? null : focused.Tag as Block;
            var blocks = Planner.Day(e.D, today).Where(b => !b.Hidden()).ToList();

            // Where the cards are now, so that they can travel to where they will be.
            var was = cards.ToDictionary(c => c.Key, c => Canvas.GetTop(c.Value));
            bool travel = Motion.On && island.IsOpen && shown == island.Ahead;
            shown = island.Ahead;
            cards.Clear();
            canvas.Children.Clear();
            hours.Clear();
            ghost = null; ghostAt = -1;
            double mins = Clock.Now.TimeOfDay.TotalMinutes, nowY = island.Ahead == 0 && mins >= from * 60 && mins <= to * 60 ? Math.Round(Y(mins)) : -100;
            canvas.Height = (to - from) * Hour;
            for (int h = from; h <= to; h++)
            {
                double y = (h - from) * Hour;
                U.Put(canvas, U.Box(GridW - 44, 1, C.Fill, 0), 44, y);
                // The present covers an hour that is too close to it.
                if (Math.Abs(y - nowY) >= 14) hours.Add(U.Put(canvas, U.Text(Fmt.Time(h * 60), 11, 16, C.Soft, 500), 0, y - 8));
            }
            int stop = Planner.Finish(e.D, today);
            if (stop >= 0)
            {
                U.Put(canvas, U.Box(GridW - 44, 1, C.Grip, 0), 44, Math.Round(Y(stop)));
                var label = U.Text("Finish", 11, 14, C.Soft, 500);
                label.Width = 60; label.TextAlignment = TextAlignment.Right; label.IsHitTestVisible = false;
                U.Put(canvas, label, GridW - 60, Math.Round(Y(stop)) + 1);
            }
            var lanes = Lanes(blocks);
            foreach (var b in blocks)
            {
                int lane = lanes[b.id][0], of = lanes[b.id][1];
                double w = (CardW - 4 * (of - 1)) / of, top = Y(b.start) + 1, old;
                var card = Card(b, w);
                U.Put(canvas, card, CardLeft + lane * (w + 4), top);
                cards[b.id] = card;
                if (keep != null && keep.id == b.id) card.Loaded += delegate { card.Focus(); };
                if (b.id == island.Fresh) { island.Fresh = null; card.Enter(); card.Loaded += delegate { card.BringIntoView(); }; }
                else if (!travel) { }
                else if (!was.TryGetValue(b.id, out old)) card.Enter();
                else if (Math.Abs(old - top) > 0.5)
                {
                    var move = new Spring(0.1, v => Canvas.SetTop(card, v[0]), old);
                    Canvas.SetTop(card, old);
                    move.Go(0.36, 0.8, top);
                }
            }

            if (nowY >= 0)
            {
                // The line goes behind the blocks, as in the week, so that it never crosses their text.
                Panel.SetZIndex(U.Put(canvas, U.Box(GridW - 44, 1, C.Accent, 0), 44, nowY), -1);
                U.Put(canvas, U.Box(7, 7, C.Accent, 3.5), 40, nowY - 3);
                U.Put(canvas, U.Text(Fmt.Time(Clock.Now), 11, 16, C.AccentText, 600), 0, nowY - 8);
            }
        }

        /// <summary>Blocks that overlap, such as two meetings at once, share the width. Gives each its lane and the number of lanes.</summary>
        public static Dictionary<string, int[]> Lanes(List<Block> blocks)
        {
            var all = new Dictionary<string, int[]>();
            var group = new List<Block>();
            var ends = new List<int>();
            int end = -1;
            Action close = delegate { foreach (var b in group) all[b.id][1] = ends.Count; group.Clear(); ends.Clear(); };
            foreach (var b in blocks.OrderBy(b => b.start).ThenByDescending(b => b.len))
            {
                int until = b.start + Math.Max(15, b.len);   // A shorter block is drawn as 15 minutes.
                if (b.start >= end) { close(); end = -1; }
                int lane = ends.FindIndex(x => x <= b.start);
                if (lane < 0) { lane = ends.Count; ends.Add(0); }
                ends[lane] = until;
                end = Math.Max(end, until);
                group.Add(b);
                all[b.id] = new[] { lane, 1 };
            }
            close();
            return all;
        }

        /// <summary>When the day ends, at the top right, and the choice of it.</summary>
        void Until(string date)
        {
            string k = date + Planner.Finish(e.D, date) + (finish != null);
            if (finish != null) finish.Update();
            if (k == finishKey) return;
            finishKey = k;
            bool had = until.IsKeyboardFocusWithin;
            var b = FinishPicker.Opener(e.D, date, null, 12, finish != null, Choose);
            b.Margin = new Thickness(0, 0, -4, 0);
            until.Content = b;
            if (had) b.Loaded += delegate { b.Focus(); };
        }

        void Choose()
        {
            finish = finish == null ? new FinishPicker(e, Clock.Day(Clock.Now.AddDays(island.Ahead)), GridW) : null;
            choice.Content = finish == null ? null : U.At(finish, 0, 12, 0, 4);
            key = "";
            Refresh();
        }

        void Turn(int days)
        {
            if (finish != null) Choose();
            island.Ahead = Math.Max(0, Math.Min(13, island.Ahead + days));
            picked = null;
            Refresh();
            canvas.BeginAnimation(UIElement.OpacityProperty, null); canvas.Opacity = 0; Motion.Fade(canvas, 1, 180, 0);
        }

        double Y(double minutes) { return (minutes - from * 60) * Px; }

        void Pick(Block b)
        {
            string id = b == null || b.id == picked ? null : b.id;
            if (id == picked) return;
            picked = id;
            Refresh();
            Tap card;
            if (id != null && cards.TryGetValue(id, out card)) card.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { card.BringIntoView(); }));
        }

        /// <summary>Empty time under the pointer offers to be planned.</summary>
        void Hover(Point p)
        {
            int at = -1;
            if (p.X >= CardLeft && p.Y >= 0 && !Dragging && picked == null)
            {
                string date = Clock.Day(Clock.Now.AddDays(island.Ahead));
                at = (int)(from * 60 + p.Y / Px) / 15 * 15;
                if (island.Ahead == 0) at = Math.Max(at, Planner.Ceil5(Clock.Now.TimeOfDay.TotalMinutes));
                bool here = p.Y >= Y(at) - 14 && p.Y < Y(at) + 28;
                if (!here || !Planner.IsFree(e.D, date, at, 30, null)) at = -1;
            }
            if (at == ghostAt) return;
            ghostAt = at;
            canvas.Cursor = at >= 0 ? Cursors.Hand : null;
            if (ghost == null)
            {
                ghostText = U.Text("", 12, 16, C.Muted, 500);
                ghost = new Border { Width = CardW, Height = 26, CornerRadius = new CornerRadius(8), Background = U.B(C.Sunken), Padding = new Thickness(5, 0, 0, 0), IsHitTestVisible = false, Opacity = 0,
                    Child = U.Mid(U.Row(3, U.Icon(U.IconPlus, 14, C.Muted), ghostText)) };
                U.Put(canvas, ghost, CardLeft, 0);
            }
            if (at >= 0) { Canvas.SetTop(ghost, Y(at) + 1); ghostText.Text = Fmt.Time(at); }
            Motion.Fade(ghost, at >= 0 ? 1 : 0, 110, 0);
        }

        // ---- One block ----

        /// <summary>"Time balance +15 min · accuracy 0.80".</summary>
        string Saved(string date)
        {
            double min = Planner.Balance(e.D, date), accuracy = Planner.DayAccuracy(e.D, date);
            return "Time balance " + Fmt.Signed(min) + (accuracy > 0 ? Dot + "accuracy " + Fmt.Ratio(accuracy) : "");
        }

        /// <summary>What a block is, for a screen reader or a tooltip.</summary>
        public static string Say(Block b) { string s = Describe(b, true); return (s == "" ? "" : s) + (b.status == Status.Finished ? (s == "" ? "" : Dot) + "finished" : ""); }

        /// <summary>The colour of a block: green when it is done, blue while it runs, white when it is planned.</summary>
        public static string Back(Block b) { return b.status == Status.Active ? C.AccentSubtle : b.kind == Kind.Rest || b.kind == Kind.Buffer || b.kind == Kind.Event ? C.Page : b.status == Status.Finished ? C.DoneSubtle : b.status == Status.Lapsed ? C.Card : C.Sunken; }
        public static string Outline(Block b) { return b.status == Status.Active ? C.AccentBorder : b.kind == Kind.Buffer || b.status == Status.Finished || b.status == Status.Lapsed ? null : C.Fill; }

        static string Describe(Block b, bool roomy)
        {
            if (b.kind == Kind.Rest || b.kind == Kind.Buffer) return "";
            if (b.kind == Kind.Event) return "Calendar";
            if (b.kind == Kind.Reactive) return "Reactive";
            string s = b.type + Dot + Fmt.Count(b.SessionsHere(), "session", "sessions");
            if (b.Measured() && !roomy) s = b.type;
            if (b.Measured()) return s + Dot + Fmt.SavedSays(b.SavedMin()) + Dot + "accuracy " + Fmt.Ratio(b.Accuracy());
            return s + (roomy && b.work != 25 ? Dot + b.work + "/" + b.rest : "") + (b.lowConfidence ? Dot + "low confidence" : "");
        }

        Tap Card(Block b, double width)
        {
            double height = Math.Max(13, b.len * Px - 2);
            bool done = b.status == Status.Finished || b.status == Status.Lapsed, active = b.status == Status.Active, tall = height >= Tall, tiny = height < 18;
            bool plain = b.kind == Kind.Rest || b.kind == Kind.Buffer || b.kind == Kind.Event;
            string bg = Back(b);
            string edge = b.id == picked ? C.Accent : Outline(b);

            var body = new Grid { Height = height, Width = width, Background = U.B(bg) };
            double round = tiny ? 5 : 8;
            if (edge != null) body.Children.Add(new Border { BorderThickness = new Thickness(1), BorderBrush = U.B(edge), CornerRadius = new CornerRadius(round) });
            else if (b.kind == Kind.Buffer) body.Children.Add(U.Dashed(width, height, round));
            body.Children.Add(Rail(b, height));

            double size = tiny ? 11 : height < 28 ? 12 : 13, line = tiny ? 13 : height < 28 ? 16 : 20;
            var title = U.Ellipsis(U.Text(b.title, size, line, done || plain ? C.Tertiary : C.Text, 500));
            var about = U.Ellipsis(U.Text(Describe(b, tall), tiny ? 11 : 12, tiny ? 13 : 16, active ? C.AccentText : C.Soft));
            var row = new DockPanel();
            if (b.status == Status.Finished) { var check = U.At(U.Icon(U.IconCheck12, 12, C.Done), 8, 0, 4, 0); DockPanel.SetDock(check, Dock.Right); row.Children.Add(check); }
            if (active && height >= 24 && width > 200 && (e.Paused || e.R.phase == "break")) { var pill = U.At(RunningPill(), 8, 0, 0, 0); DockPanel.SetDock(pill, Dock.Right); row.Children.Add(pill); }
            row.Children.Add(U.Mid(title));
            if (tall)
            {
                row.Height = 22;
                body.Children.Add(U.At(U.Col(0, row, about), 22, 4, 8, 0));
            }
            else
            {
                row.Children.Add(U.Mid(U.At(about, 8, 0, 0, 0)));
                body.Children.Add(U.Mid(U.At(row, 22, 0, 8, 0)));
            }
            U.RoundClip(body, round);

            bool usable = b.Open() || (b.status == Status.Finished && b.IsTask());
            var card = U.Button(body, C.Clear, null, round, new Thickness(0), usable ? (Action)(() => { if (!Dragging) Pick(b); }) : null);
            card.Width = width; card.Height = height; card.Tag = b;
            if (!usable) { card.Cursor = Cursors.Arrow; card.Focusable = false; card.Still = true; }
            U.Named(card, b.title + ", " + Fmt.Time(b.start) + " to " + Fmt.Time(b.End()) + "" + (Say(b) == "" ? "" : ", " + Say(b)) + (active ? ", running" : ""));
            if (b.status == Status.Planned && b.kind != Kind.Event) Movable(b, card);
            return card;
        }

        FrameworkElement RunningPill()
        {
            string label = e.R.phase == "break" ? "Break" : e.Paused ? "Paused" : "Running";
            var row = U.Mid(U.Row(6, U.Box(6, 6, e.Paused ? C.Soft : C.Accent, 3), U.Text(label, 12, 16, C.AccentText, 500)));
            return new Border { Height = 22, Padding = new Thickness(7, 0, 8, 0), CornerRadius = new CornerRadius(11), Background = U.B(C.Sunken), BorderBrush = U.B(C.AccentBorder), BorderThickness = new Thickness(1), Child = row, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>The bar at the left of a block. For focus work: one part per session. (Older plans have some room at the end.)</summary>
        Canvas Rail(Block b, double height)
        {
            var c = new Canvas { IsHitTestVisible = false };
            double inset = height < 26 ? 3 : 7, room = height - 2 * inset, scale = room / Math.Max(1, b.len);
            Action<double, double, string> part = (at, len, color) => U.Put(c, U.Box(4, Math.Max(2, len), color, 2), 9, inset + at);
            if (!b.IsFocus())
            {
                part(0, room, b.status == Status.Finished ? C.Done : b.kind == Kind.Event ? C.Soft : b.kind == Kind.Reactive ? C.Grip : C.Fill);
                return c;
            }
            bool active = b.status == Status.Active && e.R.blockId == b.id;
            if (b.status == Status.Finished) { part(0, room, C.Done); return c; }
            double t = 0;
            for (int i = 0; i < b.SessionsHere(); i++)
            {
                bool done = i < b.doneSessions, now = !done && active && i == b.doneSessions && e.R.phase == "focus" && !e.R.pulled;
                double h = Math.Max(3, b.work * scale - 1);
                part(t * scale, h, done ? C.Done : now ? C.AccentBorder : C.Grip);
                if (now) part(t * scale, Math.Max(4, h * (1 - e.R.remaining / e.R.total)), C.Accent);
                t += b.work + b.rest + (b.work == 25 && (i + 1) % 4 == 0 ? Planner.LongBreakExtra : 0);
            }
            double rest = (b.len - t) * scale;
            if (rest >= 4) part(t * scale, rest, C.Fill);
            return c;
        }

        // ---- Moving a block ----

        /// <summary>Drag a planned block to another time, or press Up and Down. It lands in the nearest free slot, which is shown on the way.</summary>
        void Movable(Block b, Tap card)
        {
            Point down = new Point();
            double top = 0;
            bool armed = false;
            card.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { armed = true; letGo = false; down = a.GetPosition(canvas); top = Canvas.GetTop(card); };
            card.PreviewMouseMove += delegate(object s, MouseEventArgs a)
            {
                if (!armed || letGo || a.LeftButton != MouseButtonState.Pressed) return;
                double dy = a.GetPosition(canvas).Y - down.Y;
                if (!Dragging && Math.Abs(dy) < 5) return;
                if (!Dragging) { Lift(b, card); card.CaptureMouse(); }
                Drag(top + dy);
            };
            card.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs a)
            {
                armed = false;
                if (!Dragging && !letGo) return;
                a.Handled = true;             // A drag is not a click.
                letGo = false;
                card.ReleaseMouseCapture();
                Drop();
            };
            card.LostMouseCapture += delegate { armed = false; if (lifted == b) Drop(); };
            card.PreviewKeyDown += delegate(object s, KeyEventArgs a)
            {
                if (a.Key != Key.Up && a.Key != Key.Down) return;
                a.Handled = true;
                int at = b.start + (a.Key == Key.Up ? -5 : 5);
                if (e.Landing(b, at) == at) e.Move(b, at);
            };
        }

        public void Lift(Block b, Tap card)
        {
            Hover(new Point(-1, -1));
            lifted = b; liftedCard = card;
            Panel.SetZIndex(card, 10);
            card.Lift(1.02);
            card.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 8, Direction = 270, Opacity = 0.25 };
            landing = new Border { Width = CardW, Height = card.Height, CornerRadius = new CornerRadius(8), Background = U.B(C.AccentSoft), BorderBrush = U.B(C.AccentBorder), BorderThickness = new Thickness(1), IsHitTestVisible = false };
            U.Put(canvas, landing, CardLeft, Y(b.start) + 1);
            landingTime = U.Text("", 11, 16, C.AccentText, 600);
            landingTime.Background = U.B(C.Page);
            landingTime.Width = 38;
            U.Put(canvas, landingTime, 0, Y(b.start) - 8);
            Panel.SetZIndex(landingTime, 5);
            landingMove = new Spring(0.1, v => { if (landing != null) { Canvas.SetTop(landing, v[0] + 1); Canvas.SetTop(landingTime, v[0] - 8); foreach (var t in hours) t.Opacity = Math.Abs(Canvas.GetTop(t) - v[0] + 8) < 14 ? 0 : 1; } }, Y(b.start));
            Drag(Canvas.GetTop(card));
        }

        /// <summary>Moves the lifted card to a height on the grid, and shows where it would land.</summary>
        public void Drag(double top)
        {
            top = Math.Max(1, Math.Min(Math.Max(1, canvas.Height - liftedCard.Height), top));
            Canvas.SetTop(liftedCard, top);
            int at = e.Landing(lifted, Minutes(top));
            if (at < 0) return;
            landingTime.Text = Fmt.Time(at);
            if (Y(at) != landingMove.Target(0)) landingMove.Go(0.22, 0.85, Y(at));
        }

        public void Drop()
        {
            if (!Dragging) return;
            var b = lifted;
            int at = Minutes(Canvas.GetTop(liftedCard));
            Settle();
            e.Move(b, at);
            Refresh();
        }

        /// <summary>The card of a block, if it is on this day.</summary>
        public Tap CardOf(Block b) { Tap t; return cards.TryGetValue(b.id, out t) ? t : null; }

        public double TopOf(int minutes) { return Y(minutes) + 1; }
        int Minutes(double top) { return (int)Math.Round((top - 1) / Px) + from * 60; }

        void Settle()
        {
            lifted = null; liftedCard = null; landing = null;
            key = "";
        }

        // ---- Under the grid: the picked block's actions, or one line of status ----

        void Act(string today)
        {
            var b = e.Find(picked);
            bool finished = b != null && b.status == Status.Finished;
            if (b == null || !(b.Open() || finished) || b.date != today) { picked = null; StatusLine(today); return; }
            bool active = b.status == Status.Active, current = active && e.R.blockId == b.id;
            string k = "pick" + b.id + b.reason + b.status + e.R.phase + e.R.running + b.title + b.start;
            if (k == footKey) return;
            footKey = k;
            U.Show(foot, true);

            var acts = new List<FrameworkElement>();
            Action<string, bool, Action> add = (label, main, click) => acts.Add(U.Pill(label, main, 28, delegate { picked = null; click(); Refresh(); }));
            bool missed = finished && Planner.BigMiss(b);
            if (finished) add("Reopen", false, delegate { e.Reopen(b); });
            if (b.Open() && b.IsFocus() && island.Ahead == 0)
            {
                if (current && e.R.phase == "focus") add(e.Paused ? "Resume" : "Pause", true, e.Toggle);
                else if (!current) add(e.R.phase == "break" ? "Start after the break" : "Start", true, delegate { e.Start(b); });
            }
            if (b.Open())
            {
                if (b.IsTask() && island.Ahead == 0) add("Finish", !b.IsFocus(), delegate { e.Finish(b); });
                if (b.kind != Kind.Event) add(Engine.Editable(b) ? "Edit" : "Rename", false, delegate { island.Add(b, null, null, null); });
                if (b.IsFocus() && island.Ahead == 0) add("Carry over", false, delegate { e.Resolve(b, Status.Carried); });
                if (b.startedAt == null) add("Remove", false, delegate { e.Remove(b); });
                else if (b.IsFocus()) add("Abandon", false, delegate { e.Resolve(b, Status.Abandoned); });
            }
            if (Links.Ok(b.link)) add("Open link", false, delegate { Links.Open(b.link); });

            var parts = new List<UIElement>();
            if (!string.IsNullOrEmpty(b.note)) parts.Add(U.Wrap(U.Text(b.note, 12, 16, C.Muted)));
            if (missed && string.IsNullOrEmpty(b.reason)) parts.Add(NowPage.Ask(e, b));
            else if (missed) parts.Add(U.Text("Why it missed: " + Why.Label(b.reason).ToLowerInvariant(), 12, 16, C.Muted));
            parts.Add(U.Wrapped(6, acts));
            foot.Content = U.Col(8, parts.ToArray());
            foot.BeginAnimation(UIElement.OpacityProperty, null);
            foot.Opacity = 0;
            Motion.Fade(foot, 1, 160, 0);
        }

        /// <summary>A task that waits to be planned.</summary>
        public static UIElement Waiting(Engine e, IslandView island, Block w)
        {
            var text = U.Mid(U.Ellipsis(U.Text((w.status == Status.Inbox ? "Inbox: " : "Carried over: ") + w.title, 12, 16, C.Muted)));
            var plan = w.status == Status.Inbox ? U.Pill("Add to today", true, 28, delegate { island.Add(null, w.title, w.type, w); }) : U.Pill("Add to today", true, 28, delegate { e.Replan(w, null, -1); });
            return U.Cols("*a", text, U.At(U.Row(6, plan, U.Pill(w.status == Status.Inbox ? "Remove" : "Abandon", false, 28, delegate { if (w.status == Status.Inbox) e.Remove(w); else e.Resolve(w, Status.Abandoned); })), 12, 0, 0, 0));
        }

        void StatusLine(string today)
        {
            var r = e.R; var b = e.Current;
            var next = Planner.Next(e.D, today, r.blockId, false);
            var waiting = Planner.Inbox(e.D, today).FirstOrDefault();
            string s;
            if (island.Ahead > 0)
            {
                waiting = null;
                s = " ";
            }
            else if (r.phase == "break") { waiting = null; s = "Break until " + Fmt.Time(e.PhaseEnd) + (b != null ? Dot + "then session " + (b.doneBefore + b.doneSessions + 1) : ""); }
            else if (r.phase == "focus" && b != null)
            {
                waiting = null;   // New and unfinished tasks wait until the session ends.
                string where = r.mode != "task" ? "Session" : r.pulled ? "In the rest of this session" : "Session " + r.session + (r.session <= b.sessions ? " of " + b.sessions : "");
                s = e.Paused ? "Paused" + Dot + where : where + Dot + "break at " + Fmt.Time(e.PhaseEnd);
            }
            else if (waiting != null) s = (waiting.status == Status.Inbox ? "Inbox: " : "Carried over: ") + waiting.title;
            else if (Planner.AllResolved(e.D, today)) s = "Day done";
            else s = next != null ? "Next: " + next.title + " at " + Fmt.Time(next.start) : " ";

            if (s == " " && Planner.Day(e.D, today).All(x => x.Hidden())) s = "Click a time to add a task, or ask Claude to plan the day";
            if (s == footKey) return;
            footKey = s;
            U.Show(foot, s != " ");
            var text = U.Mid(U.Ellipsis(U.Text(s, 12, 16, C.Muted)));
            if (waiting != null)
            {
                foot.Content = Waiting(e, island, waiting);
            }
            else foot.Content = U.Mid(text);
        }
    }

    /// <summary>Web links on tasks, such as the email or ticket a task came from. Only web addresses, and only when clicked.</summary>
    public static class Links
    {
        public static bool Ok(string s)
        {
            Uri u;
            return !string.IsNullOrEmpty(s) && Uri.TryCreate(s, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http");
        }

        public static void Open(string s) { if (Ok(s)) Process.Start(new ProcessStartInfo(new Uri(s).AbsoluteUri) { UseShellExecute = true }); }
    }
}
