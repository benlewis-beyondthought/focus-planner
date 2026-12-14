using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace FocusPlanner
{
    /// <summary>Week: the days side by side, for planning. A click on empty time adds a task there, and a task can be dragged to another day. The numbers are on the Stats page.</summary>
    public class WeekPage : IslandPage
    {
        const double Hour = 40, Px = Hour / 60, W = 660, Gutter = 44, Above = 12;
        const int days = 7;

        readonly Engine e;
        readonly IslandView island;
        readonly TextBlock range = U.Text("", 14, 20, C.Text, 600), sub = U.Text("", 12, 16, C.Muted);
        readonly Canvas heads = new Canvas { Width = W, Height = 38, Margin = new Thickness(0, 16, 0, 0) };
        readonly Canvas canvas = new Canvas { Width = W, Margin = new Thickness(0, Above, 0, 8), Background = Brushes.Transparent };
        readonly ContentControl foot = new ContentControl { Focusable = false, Margin = new Thickness(0, 12, 0, 0), MinHeight = 28 };
        readonly Button back, forward;
        readonly Dictionary<string, Tap> cards = new Dictionary<string, Tap>();
        DateTime monday;
        const int from = 0, to = 24;
        string key = "", footKey = "";

        // Dragging a block.
        Block lifted;
        Tap liftedCard;
        Border landing;
        TextBlock landingTime;
        string landDate;
        int landAt = -1;
        bool letGo;

        // Pointing at empty time.
        Border ghost;
        TextBlock ghostText;
        int ghostDay = -1, ghostAt = -1;

        public WeekPage(Engine e, IslandView island)
        {
            this.e = e; this.island = island;
            Width = W + 40;
            sub.HorizontalAlignment = HorizontalAlignment.Right;
            back = U.IconButton(U.IconBack14, "Earlier week", C.Clear, C.Fill, 24, delegate { Turn(-1); });
            forward = U.IconButton(U.IconForward14, "Later week", C.Clear, C.Fill, 24, delegate { Turn(1); });
            Head = U.Col(0, U.Cols("aa*", U.Mid(range), U.At(U.Row(0, back, forward), 6, 0, 0, 0), U.Mid(sub)), heads);
            Root = U.Col(0, canvas);
            View = Above + 24 + (Planner.SeeTo - Planner.SeeFrom) * Px + 24;
            Foot = foot;
            canvas.MouseMove += delegate(object s, MouseEventArgs a) { Hover(Mouse.DirectlyOver == canvas ? a.GetPosition(canvas) : new Point(-1, -1)); };
            canvas.MouseLeave += delegate { Hover(new Point(-1, -1)); };
            canvas.MouseLeftButtonDown += delegate { if (ghostAt >= 0) AddAt(ghostDay, ghostAt); };
            Refresh();
            var starts = Enumerable.Range(0, 7).SelectMany(i => Planner.Day(e.D, DateOf(i))).Where(b => !b.Hidden()).Select(b => b.start).ToList();
            Top = Math.Max(0, Y(Math.Min(Planner.SeeFrom, starts.Count == 0 ? 1440 : starts.Min())) + Above - 36);
        }

        public override void Shown()
        {
            double present = Y(Clock.Now.TimeOfDay.TotalMinutes) + Above;
            if (AheadOf(0) <= 0 && AheadOf(6) >= 0 && present > Top + island.InSight - 60) island.ScrollTo(present - island.InSight + 100);
        }

        bool Dragging { get { return lifted != null; } }
        double ColW { get { return (W - Gutter) / days; } }
        double X(int day) { return Gutter + day * ColW + 2; }
        double Y(double minutes) { return (minutes - from * 60) * Px; }
        int Minutes(double top) { return (int)Math.Round((top - 1) / Px) + from * 60; }
        string DateOf(int day) { return Clock.Day(monday.AddDays(day)); }
        /// <summary>How many days from today: below zero is the past.</summary>
        int AheadOf(int day) { return (monday.AddDays(day) - Clock.Now.Date).Days; }

        /// <summary>Plans a task on a day of this week, counted from Monday.</summary>
        public void AddAt(int day, int at) { island.Ahead = AheadOf(day); island.Add(null, null, null, null, at); }

        public override bool Cancel()
        {
            if (!Dragging) return false;
            var card = liftedCard;
            letGo = true;
            Settle();
            card.ReleaseMouseCapture();
            Refresh();
            return true;
        }

        public override void Refresh()
        {
            if (Dragging) return;
            DateTime now = Clock.Now, first = Planner.Monday(now.AddDays(island.Ahead));
            string k = e.Version + "|" + Clock.Day(first) + "|" + now.ToString("yyyyMMddHHmm") + "|" + e.R.phase + e.R.running;
            if (k == key) return;
            key = k;
            monday = first;
            var week = Enumerable.Range(0, 7).Select(i => Planner.Day(e.D, DateOf(i)).Where(b => !b.Hidden()).ToList()).ToList();
            range.Text = Fmt.WeekRange(monday, monday.AddDays(days - 1));
            back.IsEnabled = monday > now.Date;
            forward.IsEnabled = (monday.AddDays(7) - now.Date).Days <= 13;
            double focus = week.Sum(d => Focus(d));
            sub.Text = focus > 0 ? Fmt.Dur(focus) + " of focus" : "";

            var all = week.SelectMany(d => d).ToList();
            var focused = Keyboard.FocusedElement as FrameworkElement;
            var keep = focused == null ? null : focused.Tag as Block;
            cards.Clear(); canvas.Children.Clear(); heads.Children.Clear();
            ghost = null; ghostAt = -1;
            canvas.Height = (to - from) * Hour;
            for (int h = from; h <= to; h++)
            {
                U.Put(canvas, U.Box(W - Gutter, 1, C.Fill, 0), Gutter, (h - from) * Hour).IsHitTestVisible = false;
                U.Put(canvas, U.Text(Fmt.Time(h * 60), 11, 16, C.Soft, 500), 0, (h - from) * Hour - 8);
            }
            for (int i = 0; i < days; i++)
            {
                if (i > 0) U.Put(canvas, U.Box(1, canvas.Height, C.Fill, 0), Gutter + i * ColW - 1, 0).IsHitTestVisible = false;
                DayHead(i, Focus(week[i]));
                var lanes = TodayPage.Lanes(week[i]);
                foreach (var b in week[i])
                {
                    int lane = lanes[b.id][0], of = lanes[b.id][1];
                    double w = (ColW - 5 - 2 * (of - 1)) / of;
                    var card = Card(b, i, w);
                    U.Put(canvas, card, X(i) + lane * (w + 2), Y(b.start) + 1);
                    cards[b.id] = card;
                    if (keep != null && keep.id == b.id) card.Loaded += delegate { card.Focus(); };
                    if (b.id == island.Fresh) { island.Fresh = null; card.Enter(); }
                }
                if (AheadOf(i) != 0) continue;
                double mins = now.TimeOfDay.TotalMinutes;
                if (mins < from * 60 || mins > to * 60) continue;
                // The line goes behind the blocks, so that it never crosses their names.
                Panel.SetZIndex(U.Put(canvas, U.Box(ColW - 2, 1, C.Accent, 0), X(i) - 2, Math.Round(Y(mins))), -1);
                U.Put(canvas, U.Box(6, 6, C.Accent, 3), X(i) - 5, Math.Round(Y(mins)) - 3).IsHitTestVisible = false;
            }

            // When today is over, they go to tomorrow.
            int ahead = Planner.AllResolved(e.D, Clock.Today) ? 1 : 0;
            var waiting = InboxPage.List(e, ahead);
            string f = waiting.Count > 0 ? ahead + string.Join(",", waiting.Select(w => w.id)) : all.Count == 0 ? "empty" : "";
            if (f == footKey && f != "") return;
            footKey = f;
            U.Show(foot, f != "");
            foot.Content = waiting.Count > 0 ? InboxPage.Below(e, island, waiting, ahead) : U.Mid(U.Text("Click a time to add a task, or ask Claude to plan the week", 12, 16, C.Muted));
        }

        static double Focus(IEnumerable<Block> day) { return day.Where(b => b.IsFocus()).Sum(b => (double)b.SessionsHere() * b.work); }

        /// <summary>The name of a day and its focus time. A click opens that day.</summary>
        void DayHead(int i, double focus)
        {
            var date = monday.AddDays(i);
            int ahead = AheadOf(i);
            var name = new Border { Height = 20, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Center, Background = U.B(ahead == 0 ? C.Solid : C.Clear),
                Child = U.Mid(U.Text(date.ToString("ddd d", CultureInfo.InvariantCulture), 12, 16, ahead == 0 ? C.OnSolid : ahead < 0 ? C.Soft : C.Text, 600)) };
            var time = U.Text(focus > 0 ? Fmt.Dur(focus) : "", 11, 16, C.Soft);
            time.HorizontalAlignment = HorizontalAlignment.Center;
            var head = U.Button(U.Col(1, name, time), C.Clear, ahead >= 0 && ahead <= 13 ? C.Fill : null, 8, new Thickness(0), ahead >= 0 && ahead <= 13 ? (Action)(() => { island.Ahead = ahead; island.Go("today"); }) : null);
            head.Width = ColW - 4; head.Height = 38;
            if (ahead < 0 || ahead > 13) { head.Cursor = Cursors.Arrow; head.Focusable = false; head.Still = true; }
            U.Named(head, date.ToString("dddd d MMMM", CultureInfo.InvariantCulture) + (focus > 0 ? ", " + Fmt.Dur(focus) + " of focus" : ""));
            U.Put(heads, head, X(i), 0);
        }

        Tap Card(Block b, int day, double w)
        {
            double h = Math.Max(11, b.len * Px - 2), size = h < 16 ? 10 : 11, line = h < 16 ? 11 : 14;
            bool done = b.status == Status.Finished || b.status == Status.Lapsed;
            string edge = TodayPage.Outline(b);
            var body = new Grid { Width = w, Height = h, Background = U.B(TodayPage.Back(b)) };
            if (edge != null) body.Children.Add(new Border { BorderThickness = new Thickness(1), BorderBrush = U.B(edge), CornerRadius = new CornerRadius(5) });
            var rail = U.Box(3, Math.Max(3, h - 6), b.status == Status.Finished ? C.Done : b.status == Status.Active ? C.Accent : b.kind == Kind.Event ? C.Soft : C.Grip, 1.5);
            rail.HorizontalAlignment = HorizontalAlignment.Left; rail.VerticalAlignment = VerticalAlignment.Center; rail.Margin = new Thickness(4, 0, 0, 0);
            body.Children.Add(rail);
            var title = U.Text(b.title, size, line, done || b.kind == Kind.Rest || b.kind == Kind.Event ? C.Tertiary : C.Text, 500);
            title.TextWrapping = h >= 32 ? TextWrapping.Wrap : TextWrapping.NoWrap;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.MaxHeight = Math.Max(line, Math.Floor((h - 4) / line) * line);
            title.VerticalAlignment = h >= 32 ? VerticalAlignment.Top : VerticalAlignment.Center;
            title.Margin = new Thickness(10, h >= 32 ? 3 : 0, 2, 0);
            body.Children.Add(title);
            U.RoundClip(body, 5);

            int ahead = AheadOf(day);
            bool usable = ahead >= 0 && ahead <= 13 && (b.Open() || (b.status == Status.Finished && b.IsTask()));
            var card = U.Button(body, C.Clear, null, 5, new Thickness(0), usable ? (Action)(() => { if (!Dragging) { island.Ahead = ahead; island.Picked = b.id; island.Go("today"); } }) : null);
            card.Width = w; card.Height = h; card.Tag = b;
            if (!usable) { card.Cursor = Cursors.Arrow; card.Focusable = false; card.Still = true; }
            string when = Fmt.Time(b.start) + "–" + Fmt.Time(b.End()), say = TodayPage.Say(b);
            card.ToolTip = b.title + "\n" + when + (say == "" ? "" : " · " + say);
            U.Named(card, b.title + ", " + monday.AddDays(day).ToString("dddd", CultureInfo.InvariantCulture) + " " + Fmt.Time(b.start) + " to " + Fmt.Time(b.End()) + (say == "" ? "" : ", " + say));
            if (b.status == Status.Planned && b.kind != Kind.Event && ahead >= 0) Movable(b, card, day);
            return card;
        }

        void Turn(int weeks)
        {
            island.Ahead = Math.Max(0, (monday.AddDays(7 * weeks) - Clock.Now.Date).Days);
            Refresh();
            foreach (var c in new[] { heads, canvas }) { c.BeginAnimation(UIElement.OpacityProperty, null); c.Opacity = 0; Motion.Fade(c, 1, 180, 0); }
        }

        // ---- Pointing at empty time ----

        void Hover(Point p)
        {
            int day = p.X < Gutter ? -1 : Math.Min(days - 1, (int)((p.X - Gutter) / ColW)), at = -1;
            int ahead = day < 0 ? -1 : AheadOf(day);
            if (day >= 0 && p.Y >= 0 && !Dragging && ahead >= 0 && ahead <= 13)
            {
                at = (int)(from * 60 + p.Y / Px) / 30 * 30;
                if (ahead == 0) at = Math.Max(at, Planner.Ceil5(Clock.Now.TimeOfDay.TotalMinutes));
                bool here = p.Y >= Y(at) - 12 && p.Y < Y(at) + 20;
                if (!here || !Planner.IsFree(e.D, DateOf(day), at, 30, null)) at = -1;
            }
            if (at == ghostAt && day == ghostDay) return;
            ghostAt = at; ghostDay = day;
            canvas.Cursor = at >= 0 ? Cursors.Hand : null;
            if (ghost == null)
            {
                ghostText = U.Text("", 11, 14, C.AccentText, 600);
                ghost = new Border { Height = 18, CornerRadius = new CornerRadius(5), Background = U.B(C.AccentSubtle), Padding = new Thickness(3, 0, 0, 0), IsHitTestVisible = false, Opacity = 0,
                    Child = U.Mid(U.Row(1, U.Icon(U.IconPlus, 14, C.AccentText), ghostText)) };
                U.Put(canvas, ghost, 0, 0);
            }
            if (at >= 0) { ghost.Width = ColW - 5; Canvas.SetLeft(ghost, X(day)); Canvas.SetTop(ghost, Y(at) + 1); ghostText.Text = Fmt.Time(at); }
            Motion.Fade(ghost, at >= 0 ? 1 : 0, 110, 0);
        }

        // ---- Moving a block ----

        /// <summary>Drag a planned block to another time or day, or use the arrow keys.</summary>
        void Movable(Block b, Tap card, int day)
        {
            Point down = new Point();
            double left = 0, top = 0;
            bool armed = false;
            card.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { armed = true; letGo = false; down = a.GetPosition(canvas); left = Canvas.GetLeft(card); top = Canvas.GetTop(card); };
            card.PreviewMouseMove += delegate(object s, MouseEventArgs a)
            {
                if (!armed || letGo || a.LeftButton != MouseButtonState.Pressed) return;
                var d = a.GetPosition(canvas) - down;
                if (!Dragging && d.Length < 5) return;
                if (!Dragging) { Lift(b, card); card.CaptureMouse(); }
                Drag(left + d.X, top + d.Y);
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
                int over = a.Key == Key.Left ? -1 : a.Key == Key.Right ? 1 : 0, by = a.Key == Key.Up ? -15 : a.Key == Key.Down ? 15 : 0;
                if (over == 0 && by == 0) return;
                a.Handled = true;
                if (day + over < 0 || day + over >= days) return;
                int at = e.Landing(b, DateOf(day + over), b.start + by);
                if (at >= 0 && (over != 0 || at == b.start + by)) e.Move(b, DateOf(day + over), at);
            };
        }

        public Tap CardOf(Block b) { Tap t; return cards.TryGetValue(b.id, out t) ? t : null; }
        public Point Place(int day, int minutes) { return new Point(X(day), Y(minutes) + 1); }

        public void Lift(Block b, Tap card)
        {
            Hover(new Point(-1, -1));
            lifted = b; liftedCard = card;
            landDate = b.date; landAt = b.start;
            card.ToolTip = null;
            Panel.SetZIndex(card, 10);
            card.Lift(1.04);
            card.Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 6, Direction = 270, Opacity = 0.25 };
            landingTime = U.Text("", 11, 14, C.AccentText, 600);
            landingTime.Margin = new Thickness(5, 2, 0, 0);
            landing = new Border { Width = ColW - 5, Height = card.Height, CornerRadius = new CornerRadius(5), Background = U.B(C.AccentSoft), BorderBrush = U.B(C.AccentBorder), BorderThickness = new Thickness(1), IsHitTestVisible = false, Child = landingTime };
            U.Put(canvas, landing, Canvas.GetLeft(card), Canvas.GetTop(card));
            Drag(Canvas.GetLeft(card), Canvas.GetTop(card));
        }

        /// <summary>Moves the lifted card, and shows where it would land.</summary>
        public void Drag(double left, double top)
        {
            left = Math.Max(Gutter, Math.Min(W - liftedCard.Width, left));
            top = Math.Max(1, Math.Min(Math.Max(1, canvas.Height - liftedCard.Height), top));
            Canvas.SetLeft(liftedCard, left); Canvas.SetTop(liftedCard, top);
            int day = Math.Max(0, Math.Min(days - 1, (int)((left + liftedCard.Width / 2 - Gutter) / ColW)));
            int at = e.Landing(lifted, DateOf(day), Minutes(top));
            if (at < 0) return;
            landDate = DateOf(day); landAt = at;
            landingTime.Text = Fmt.Time(at);
            Canvas.SetLeft(landing, X(day)); Canvas.SetTop(landing, Y(at) + 1);
        }

        public void Drop()
        {
            if (!Dragging) return;
            var b = lifted;
            string date = landDate;
            int at = landAt;
            Settle();
            e.Move(b, date, at);
            Refresh();
        }

        void Settle() { lifted = null; liftedCard = null; landing = null; key = ""; }
    }
}
