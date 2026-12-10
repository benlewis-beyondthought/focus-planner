using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace FocusPlanner
{
    /// <summary>One page of the open island. The island takes the page's width and the height of its content.</summary>
    public abstract class IslandPage
    {
        public FrameworkElement Root;
        /// <summary>What stays in sight under the page while the page scrolls.</summary>
        public FrameworkElement Foot;
        /// <summary>What stays in sight above it.</summary>
        public FrameworkElement Head;
        /// <summary>The most of the page that is in sight at once, and how far down it begins.</summary>
        public double View = double.PositiveInfinity, Top;
        public double Width = 400;
        public virtual void Refresh() { }
        public virtual void Shown() { }
        /// <summary>The page holds something the user typed: it comes back when the island opens again.</summary>
        public virtual bool Draft { get { return false; } }
        /// <summary>Escape: true when the page had something of its own to let go of.</summary>
        public virtual bool Cancel() { return false; }
    }

    /// <summary>The 16px progress ring in the compact island.</summary>
    public class RingIcon : FrameworkElement
    {
        public double Elapsed;
        public string Tone = IslandModel.Blue, Track = C.Fill;
        public RingIcon() { Width = Height = 16; UseLayoutRounding = false; }

        protected override void OnRender(DrawingContext dc)
        {
            var c = new Point(8, 8);
            dc.DrawEllipse(null, new Pen(U.B(Track), 2.5), c, 6, 6);
            if (Elapsed <= 0.001) return;
            var pen = new Pen(U.B(Tone), 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (Elapsed >= 0.999) { dc.DrawEllipse(null, pen, c, 6, 6); return; }
            double a = 2 * Math.PI * Elapsed - Math.PI / 2;
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(new Point(8, 2), false, false);
                s.ArcTo(new Point(8 + 6 * Math.Cos(a), 8 + 6 * Math.Sin(a)), new Size(6, 6), 0, Elapsed > 0.5, SweepDirection.Clockwise, true, false);
            }
            dc.DrawGeometry(null, pen, g);
        }
    }

    /// <summary>The island: a compact pill that opens into the whole app.</summary>
    public class IslandView : Grid
    {
        public const double RootW = 740;
        const double NavTop = 14, NavH = 28, Pad = 20, End = 20, Bar = 36, Tall = 56;
        static readonly string[] Tabs = { "now", "today", "week", "stats" };

        readonly Engine e;
        readonly Path shape;
        readonly DropShadowEffect shadow = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 3, Direction = 270, Opacity = 0.28 };
        readonly Canvas clip = new Canvas();
        readonly Tap compact, plus, stats;
        readonly FrameworkElement group;
        readonly TranslateTransform ride = new TranslateTransform();
        readonly StackPanel panel = new StackPanel();
        readonly ContentControl slot = new ContentControl { Focusable = false }, footSlot = new ContentControl { Focusable = false, Margin = new Thickness(Pad, 0, Pad, 0) }, headSlot = new ContentControl { Focusable = false, Margin = new Thickness(Pad, 0, Pad, 0) };
        readonly ScrollViewer scroll;
        readonly Segmented nav;
        readonly ContentControl lead = new ContentControl { Focusable = false, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        readonly StackPanel words;
        readonly TextBlock label, below, trailing, undoText;
        readonly FrameworkElement undo;
        readonly RingIcon ringIcon = new RingIcon();
        readonly TranslateTransform slide = new TranslateTransform();
        readonly Spring morph, night, slideIn, wheel, turn;
        readonly Dictionary<FrameworkElement, bool> shown = new Dictionary<FrameworkElement, bool>();
        BarPill low;
        readonly DispatcherTimer press = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) }, calm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        Color tone = U.B(C.Page).Color;
        string leadKey = "", back = "now";
        bool hover, held, alert;
        readonly SolidColorBrush fill = new SolidColorBrush(U.B(C.Page).Color);
        double rise, floor;
        readonly FrameworkElement bar;
        readonly Border space = new Border { Height = End };
        IslandModel m;

        /// <summary>In the taskbar: the island sits at the lower left and opens upwards.</summary>
        public bool Low { get; private set; }
        const double Side = 12;

        public IslandPage Current { get; private set; }
        public string PageName { get; private set; }
        /// <summary>The tab that the page belongs to.</summary>
        public string Tab { get { return back; } }
        /// <summary>The block that the Today page starts with.</summary>
        public string Picked;
        /// <summary>The day that the Today page shows: 0 is today, 1 is tomorrow.</summary>
        public int Ahead;
        /// <summary>The block that was just added, so that the Today page can bring it in.</summary>
        public string Fresh;
        public bool IsOpen { get; private set; }
        public DateTime ClosedAt { get; private set; }
        public Func<ContextMenu> Menu;
        /// <summary>The pill is dragged sideways: the distance so far, and whether the drag is over.</summary>
        public Action<double, bool> Dragged;

        /// <summary>The tallest the open island can be. Longer pages scroll.</summary>
        public double MaxPanel { set { most = value; Fit(); } }
        double most;

        void Fit()
        {
            double under = headSlot.ActualHeight + footSlot.ActualHeight + (undo.IsVisible ? undo.ActualHeight + 14 : 0);
            scroll.MaxHeight = Math.Max(120, Math.Min(Current == null ? most : Current.View, most - NavTop - NavH - 16 - End - under));
        }

        /// <summary>How much of a page is in sight, and how to bring another part of it there.</summary>
        public double InSight { get { return scroll.ViewportHeight; } }
        public void ScrollTo(double y) { wheel.Jump(Math.Max(0, Math.Min(scroll.ScrollableHeight, y))); }

        public IslandView(Engine e)
        {
            this.e = e;
            Width = RootW; VerticalAlignment = VerticalAlignment.Top; HorizontalAlignment = HorizontalAlignment.Center;
            U.Named(this, "Focus");

            // Both are as wide as this view and drawn around its centre, so that nothing inside shifts while the island grows.
            shape = new Path
            {
                Fill = fill, Stroke = U.B(C.Edge), StrokeThickness = 1, UseLayoutRounding = false, Effect = shadow,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
            };
            clip.Width = RootW; clip.VerticalAlignment = VerticalAlignment.Top;
            morph = new Spring(0.05, Draw, 200, Bar, Bar / 2, 0, 0);

            night = new Spring(0.01, v => Draw(morph.Now), 1);

            // The compact pill.
            label = U.Ellipsis(U.Text("", 13, 20, C.Text, 500));
            below = U.Ellipsis(U.Text("", 12, 16, C.Muted));
            words = U.Mid(U.Col(0, label, below));
            trailing = U.Mid(U.Text("", 13, 20, C.Text, 600));
            compact = U.Button(U.Cols("a*a", lead, words, trailing), C.Clear, null, 0, new Thickness(10, 0, 14, 0), Expand);
            compact.Still = true;
            compact.Height = Bar;
            compact.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            Handle(compact);

            // The open island: the switch stays at the top centre, so it never moves from one page to the next.
            nav = new Segmented(new[] { "Now", "Day", "Week" }, false, i => { Ahead = 0; Go(Tabs[i]); });
            plus = U.IconButton(U.IconPlus, "Add task", C.Card, C.Fill, 28, delegate { if (PageName == "add" || PageName == "ask") Back(); else Add(null, null, null, null); });
            var spin = new RotateTransform(0, 7, 7);
            ((FrameworkElement)plus.Content).RenderTransform = spin;
            turn = new Spring(0.1, v => spin.Angle = v[0], 0);
            group = U.Row(6, nav, plus);
            // The switch is for planning: now, the day, the week. The numbers are something else, so they are at the other side.
            stats = U.IconButton(U.IconStats, "Stats", C.Card, C.Fill, 28, delegate { Ahead = 0; Go("stats"); });
            var both = new Grid();
            both.Children.Add(group);
            both.Children.Add(new Border { Child = stats, Margin = new Thickness(0, 0, Pad, 0), HorizontalAlignment = HorizontalAlignment.Right, RenderTransform = ride });
            bar = both;
            scroll = new ScrollViewer { Content = slot, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            scroll.SetResourceReference(StyleProperty, "Overlay");
            wheel = new Spring(0.2, v => scroll.ScrollToVerticalOffset(v[0]), 0);
            scroll.PreviewMouseWheel += OnWheel;
            // A page that goes on beyond the edge fades out there.
            var page = new Grid();
            page.Children.Add(scroll);
            scroll.ScrollChanged += delegate { FadeEdges(); };
            scroll.SizeChanged += delegate { FadeEdges(); };
            panel.Children.Add(headSlot);
            panel.Children.Add(page);
            panel.Children.Add(footSlot);
            headSlot.RenderTransform = slide;
            headSlot.SizeChanged += delegate { Fit(); };
            footSlot.SizeChanged += delegate { Fit(); };
            slot.Margin = new Thickness(Pad, 0, Pad, 0);
            slot.RenderTransform = slide;
            slideIn = new Spring(0.05, v => slide.X = v[0], 0);

            undoText = U.Mid(U.Ellipsis(U.Text("", 13, 20, C.Tertiary)));
            undo = new Border
            {
                Background = U.B(C.Card), CornerRadius = new CornerRadius(20), Padding = new Thickness(14, 6, 6, 6), Margin = new Thickness(Pad, 14, Pad, 0), Visibility = Visibility.Collapsed,
                Child = U.Cols("*a", undoText, U.At(U.Pill("Undo", false, 28, e.TakeBack), 12, 0, 0, 0))
            };
            panel.Children.Add(undo);
            undo.SizeChanged += delegate { Fit(); };
            undo.IsVisibleChanged += delegate { Fit(); };
            Arrange();
            panel.SizeChanged += delegate { if (IsOpen) Morph(true); };

            clip.Children.Add(compact);
            clip.Children.Add(panel);
            Children.Add(shape); Children.Add(clip);
            panel.Visibility = Visibility.Hidden;
            panel.Opacity = 0;
            shown[compact] = true; shown[panel] = false;
            MouseRightButtonUp += delegate { if (Menu != null) { var menu = Menu(); menu.PlacementTarget = this; menu.IsOpen = true; } };
            calm.Tick += delegate { calm.Stop(); alert = false; Refresh(true); Appear(true); };
            MaxPanel = 760;
            Go("now");
            Refresh(false);
        }

        /// <summary>The switch stays where the pill is: at the top of the page, or at the bottom when the island is in the taskbar.</summary>
        void Arrange()
        {
            panel.Children.Remove(bar); panel.Children.Remove(space);
            panel.Children.Insert(0, Low ? space : bar);
            panel.Children.Add(Low ? bar : space);
            group.HorizontalAlignment = Low ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            group.Margin = new Thickness(Low ? Pad : 0, 0, 0, 0);
            bar.Margin = Low ? new Thickness(0, 16, 0, NavTop) : new Thickness(0, NavTop, 0, 16);
        }

        /// <summary>At the top of the screen, opening downwards.</summary>
        public void Hang()
        {
            Low = false;
            Height = double.NaN;
            VerticalAlignment = VerticalAlignment.Top; HorizontalAlignment = HorizontalAlignment.Center;
            panel.ClearValue(Canvas.BottomProperty);
            Arrange(); Sit(); Appear(false); Morph(false);
        }

        /// <summary>In the taskbar, opening upwards.</summary>
        /// <param name="height">From the top of the view to the lower edge of the screen.</param>
        /// <param name="taskbar">The height of the taskbar.</param>
        public void Stand(double height, double taskbar)
        {
            Low = true;
            floor = height;
            rise = taskbar;
            Height = clip.Height = height;
            VerticalAlignment = VerticalAlignment.Top; HorizontalAlignment = HorizontalAlignment.Left;
            panel.ClearValue(Canvas.TopProperty);
            if (low == null)
            {
                low = new BarPill(delegate { if (IsOpen) SetOpen(false, true); else Expand(); }, Act);
                low.Visibility = Visibility.Hidden; low.Opacity = 0;
                shown[low] = false;
                Handle(low);
                Children.Add(low);
            }
            low.Height = Math.Min(40, taskbar - 8);
            low.Margin = new Thickness(Side, 0, 0, (taskbar - low.Height) / 2);
            Tell();
            Arrange(); Sit(); Appear(false); Morph(false);
        }

        /// <summary>Where the open page is, from side to side.</summary>
        void Sit() { Canvas.SetLeft(panel, Low ? Side : (RootW - panel.Width) / 2); }

        /// <summary>The page itself becomes clear towards an edge that it goes on beyond. Nothing is painted over it, so there is no seam.</summary>
        void FadeEdges()
        {
            double h = scroll.ActualHeight, above = Math.Min(1, scroll.VerticalOffset / 24), under = Math.Min(1, (scroll.ScrollableHeight - scroll.VerticalOffset) / 24);
            if (h < 80 || (above <= 0 && under <= 0)) { scroll.OpacityMask = null; return; }
            var mask = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, h) };
            mask.GradientStops.Add(new GradientStop(Color.FromScRgb((float)(1 - Math.Max(0, above)), 0, 0, 0), 0));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 28 / h));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 1 - 28 / h));
            mask.GradientStops.Add(new GradientStop(Color.FromScRgb((float)(1 - Math.Max(0, under)), 0, 0, 0), 1));
            mask.Freeze();
            scroll.OpacityMask = mask;
        }

        void OnWheel(object sender, MouseWheelEventArgs a)
        {
            if (scroll.ScrollableHeight <= 0) return;
            a.Handled = true;
            if (Math.Abs(wheel.At(0) - scroll.VerticalOffset) > 2) wheel.Jump(scroll.VerticalOffset);
            wheel.Go(0.28, 1, Math.Max(0, Math.Min(scroll.ScrollableHeight, wheel.Target(0) - a.Delta * 0.6)));
        }

        /// <summary>The pill's own gestures: it swells under the pointer, opens on a click or a long press, and slides along the top of the screen.</summary>
        void Handle(FrameworkElement pill)
        {
            double from = 0;
            bool moved = false;
            press.Tick += delegate { if (!moved) Expand(); };
            pill.MouseEnter += delegate { hover = true; Morph(true); };
            pill.MouseLeave += delegate { hover = false; press.Stop(); Morph(true); };
            pill.LostMouseCapture += delegate { press.Stop(); held = false; Morph(true); };
            pill.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a)
            {
                moved = false; held = true;
                from = Screen(a).X;
                if (pill == compact) press.Start();
                Morph(true);
            };
            pill.PreviewMouseMove += delegate(object s, MouseEventArgs a)
            {
                if (!held || IsOpen || a.LeftButton != MouseButtonState.Pressed) return;
                double dx = Screen(a).X - from;
                if (!moved && Math.Abs(dx) < 6) return;
                moved = true;
                press.Stop();
                if (Dragged != null) Dragged(dx, false);
            };
            pill.PreviewMouseLeftButtonUp += delegate(object s, MouseButtonEventArgs a)
            {
                press.Stop();
                if (!moved) return;
                // A drag is not a click.
                moved = false;
                a.Handled = true;
                if (Dragged != null) Dragged(Screen(a).X - from, true);
                Mouse.Capture(null);
            };
        }

        Point Screen(MouseEventArgs a)
        {
            var p = PointToScreen(a.GetPosition(this));
            var src = PresentationSource.FromVisual(this);
            return src == null ? p : src.CompositionTarget.TransformFromDevice.Transform(p);
        }

        // ---- Pages ----

        public void Go(string name)
        {
            if (name == "today") Show(name, new TodayPage(e, this));
            else if (name == "week") Show(name, new WeekPage(e, this));
            else if (name == "stats") Show(name, new StatsPage(e));
            else Show("now", new NowPage(e, this));
        }

        public void Back() { Go(back); }

        /// <param name="at">A start time in minutes, or -1 for the next free slot.</param>
        public void Add(Block edit, string title, string type, Block inbox, int at = -1)
        {
            if ((PageName != "today" && PageName != "week") || inbox != null) Ahead = 0;
            Show("add", new AddPage(e, this, edit, title, type, inbox, at));
        }

        public void Ask(string title, string text, string yes, Action action) { Show("ask", new AskPage(title, text, yes, action, Back)); }

        void Show(string name, IslandPage page)
        {
            int was = Array.IndexOf(Tabs, PageName), now = Array.IndexOf(Tabs, name);
            if (now >= 0) back = name;
            PageName = name;
            Current = page;
            bool numbers = name == "stats";
            nav.Select(numbers ? -1 : now);
            stats.Background = U.B(numbers ? C.AccentSubtle : C.Card);
            stats.Content = U.Icon(U.IconStats, 14, numbers ? C.AccentText : C.Text);
            System.Windows.Automation.AutomationProperties.SetItemStatus(stats, numbers ? "selected" : "");
            // On a page that is not a tab, the plus becomes the way back.
            turn.Go(0.34, 0.7, now < 0 ? 45 : 0);
            plus.ToolTip = now < 0 ? "Cancel" : "Add task";
            U.Named(plus, now < 0 ? "Back" : "Add task");
            slot.Content = page.Root;
            footSlot.Content = page.Foot;
            headSlot.Content = page.Head;
            Fit();
            panel.Width = page.Width;
            Sit();
            wheel.Jump(page.Top);
            if (!IsOpen) return;
            if (Motion.On)
            {
                slot.BeginAnimation(OpacityProperty, null);
                slot.Opacity = 0;
                Motion.Fade(slot, 1, 180, 40);
                headSlot.BeginAnimation(OpacityProperty, null);
                headSlot.Opacity = 0;
                Motion.Fade(headSlot, 1, 180, 40);
                // Pages arrive from the side that they are on.
                slideIn.Jump(now < 0 || was < 0 || now == was ? 0 : now > was ? 18 : -18);
                slideIn.Go(0.34, 0.9, 0);
            }
            Morph(true);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(page.Shown));
        }

        /// <summary>Opens the island on a page, from the tray or a shortcut.</summary>
        public void Open(string name, bool animate) { Ahead = 0; if (!Current.Draft) Go(name); SetOpen(true, animate); }

        void Expand()
        {
            press.Stop();
            if (IsOpen) return;
            if (!Current.Draft) { Ahead = 0; Go("now"); }
            SetOpen(true, true);
        }

        public void SetOpen(bool open, bool animate)
        {
            press.Stop(); held = false;
            if (open == IsOpen) return;
            IsOpen = open;
            alert = false; calm.Stop();
            if (open) Current.Refresh(); else ClosedAt = DateTime.UtcNow;
            slot.BeginAnimation(OpacityProperty, null);
            slot.Opacity = 1;
            headSlot.BeginAnimation(OpacityProperty, null);
            headSlot.Opacity = 1;
            slideIn.Jump(0);
            Tell();
            Appear(animate);
            Morph(animate);
            if (open) Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(Current.Shown));
        }

        /// <summary>A session or a break begins: for a few seconds the pill grows and says what is next.</summary>
        public void Alert()
        {
            if (IsOpen) return;
            alert = true;
            calm.Stop(); calm.Start();
            Refresh(true);
            Appear(true);
        }

        // ---- Size and motion ----

        double PanelHeight()
        {
            panel.Measure(new Size(panel.Width, double.PositiveInfinity));
            return Math.Ceiling(panel.DesiredSize.Height);
        }

        void Draw(double[] v)
        {
            double w = Math.Max(Bar, v[0]), h = Math.Max(Bar - 4, v[1]), x = Low ? v[3] : (RootW - w) / 2, y = Low ? floor - v[4] - h : 0;
            shape.Data = U.Smooth(x + 0.5, y + 0.5, w - 1, h - 1, v[2] - 0.5);
            clip.Clip = U.Smooth(x, y, w, h, v[2]);
            clip.Height = Low ? floor : h;
            // The button at the far side moves with the edge of the island.
            ride.X = IsOpen && panel.Width > 0 ? (Math.Max(340, w) - Math.Max(340, panel.Width)) / (Low ? 1 : 2) : 0;
            double size = Math.Min(1, Math.Max(0, (h - Bar) / 200));
            shadow.BlurRadius = 10 + 14 * size; shadow.ShadowDepth = 3 + 5 * size;
            if (Low)
            {
                // Flat in the taskbar: a shadow there would also catch clicks meant for the taskbar.
                shadow.Opacity = 0.28 * size;
                // The island appears as it rises out of the taskbar.
                double black = Math.Max(night.At(0), Math.Max(0, Math.Min(1, (v[4] - RestY - 3) / (rise * 0.45))));
                shape.Opacity = black;
                shape.Visibility = black < 0.01 ? Visibility.Hidden : Visibility.Visible;
                Canvas.SetTop(compact, floor - v[4] - (Math.Min(h, Tall) + compact.Height) / 2);
                Canvas.SetBottom(panel, v[4]);
                return;
            }
            shadow.Opacity = 0.28;
            shape.Opacity = 1; shape.Visibility = Visibility.Visible;
            Canvas.SetTop(compact, (Math.Min(h, Tall) - compact.Height) / 2);
            Canvas.SetTop(panel, 0);
        }

        void Morph(bool animate)
        {
            if (m == null) return;
            double w, h, r, x = Low ? Side : 0, y = Low ? (IsOpen ? rise + Side : (rise - Bar) / 2) : 0;
            if (IsOpen) { w = panel.Width; h = PanelHeight(); r = 30; }
            else if (Low && !alert) { w = low.Want; h = low.Height; r = BarPill.Round; y = RestY; }
            else
            {
                w = PillWidth(); h = alert ? Tall : Bar;
                compact.Width = w; compact.Height = h;
                Canvas.SetLeft(compact, Low ? Side : (RootW - w) / 2);
                // It swells under the pointer, and gives when pressed.
                double swell = held ? -6 : hover ? 10 : 0, up = held ? -2 : hover ? 2 : 0;
                w += swell; h += up;
                if (Low) { x -= swell / 2; y -= up / 2; }
                r = h / 2;
            }
            if (!animate) { morph.Jump(w, h, r, x, y); return; }
            if (w == morph.Target(0) && h == morph.Target(1) && r == morph.Target(2) && x == morph.Target(3) && y == morph.Target(4)) return;
            bool growing = h > morph.At(1) + 40, shrinking = h < morph.At(1) - 40;
            morph.Go(growing ? 0.42 : shrinking ? 0.38 : 0.34, growing ? 0.78 : shrinking ? 0.88 : 0.75, w, h, r, x, y);
        }

        /// <summary>The pill is as wide as what it says.</summary>
        double PillWidth()
        {
            var all = new Size(double.PositiveInfinity, double.PositiveInfinity);
            label.Measure(all); below.Measure(all); trailing.Measure(all);
            double text = Math.Max(label.DesiredSize.Width, alert ? below.DesiredSize.Width : 0);
            // A running clock keeps its room, so the pill does not twitch as the digits change.
            double end = m.showTime ? Math.Max(38, trailing.DesiredSize.Width) : trailing.DesiredSize.Width;
            double need = 10 + (m.lead == "none" ? 0 : 16) + words.Margin.Left + text + words.Margin.Right + end + 14;
            need += 4;   // Whole pixels: rounded sizes must not cut the last letters off.
            return Math.Max(96, Math.Min(alert ? 380 : 320, Math.Ceiling(need / 2) * 2));
        }

        /// <summary>From the lower edge of the screen to the closed island in the taskbar.</summary>
        double RestY { get { return low == null ? 0 : (rise - low.Height) / 2; } }

        /// <summary>What can be seen. In the taskbar the pill stays, also while the island is open; only an announcement takes its place.</summary>
        void Appear(bool animate)
        {
            bool loud = !Low || alert;
            if (!animate) night.Jump(loud ? 1 : 0); else night.Go(0.3, 1, loud ? 1 : 0);
            Reveal(compact, !IsOpen && loud, animate);
            Reveal(panel, IsOpen, animate);
            if (low != null) Reveal(low, !loud, animate);
        }

        /// <summary>The round button: in the taskbar, and on the Now page.</summary>
        public void Act(string what)
        {
            if (what == "start") e.Start(m.next);
            else if (what == "add" && IsOpen) Add(null, null, null, null);
            else if (what == "add") { if (!Current.Draft) Add(null, null, null, null); SetOpen(true, true); }
            else if (what == "finish") e.Finish(m.reactive);
            else if (what == "tomorrow") { Ahead = 1; Go("today"); SetOpen(true, true); }
            else e.Toggle();
        }

        void Reveal(FrameworkElement el, bool show, bool animate)
        {
            if (shown[el] == show && animate) return;
            shown[el] = show;
            if (show) el.Visibility = Visibility.Visible;
            if (!animate || !Motion.On)
            {
                el.BeginAnimation(OpacityProperty, null);
                el.Opacity = show ? 1 : 0; el.Effect = null;
                if (!show) el.Visibility = Visibility.Hidden;
                return;
            }
            Motion.Fade(el, show ? 1 : 0, show ? 200 : 110, show ? 70 : 0);
            Motion.Blur(el, show, show ? 260 : 110, show ? 50 : 0);
            if (show) return;
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            t.Tick += delegate { t.Stop(); if (shown.ContainsKey(el) && !shown[el]) el.Visibility = Visibility.Hidden; };
            t.Start();
        }

        // ---- Content ----

        /// <summary>What the pill says.</summary>
        void Tell()
        {
            if (low != null) low.Show(m, e, IsOpen);
            // An announcement is in the colour of what it announces.
            string full = m.phase == "break" ? C.LoudGreen : m.phase == "over" ? C.LoudAmber : C.LoudBlue;
            var to = U.B(alert && !IsOpen ? full : C.Page).Color;
            if (to != tone)
            {
                tone = to;
                if (Motion.On) fill.BeginAnimation(SolidColorBrush.ColorProperty, new System.Windows.Media.Animation.ColorAnimation(to, TimeSpan.FromMilliseconds(220))); else fill.Color = to;
            }
            string ink = alert ? C.White : m.paused ? C.Muted : C.Text;
            below.Foreground = U.B(alert ? "#e0ffffff" : C.Muted);
            label.Text = m.compact; label.Foreground = U.B(ink);
            below.Text = m.meta;
            U.Show(below, alert);
            trailing.Text = m.trailing; trailing.Foreground = U.B(ink);
            words.Margin = new Thickness(m.lead == "none" ? 4 : 8, 0, m.trailing == "" ? 0 : 14, 0);
            words.HorizontalAlignment = m.lead == "none" && m.trailing == "" ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            U.Named(compact, m.compact + (m.trailing == "" ? "" : ", " + m.trailing + (m.showTime ? " left" : "")) + ". Show details");
            if (m.lead + alert != leadKey)
            {
                leadKey = m.lead + alert;
                lead.Content = m.lead == "ring" ? ringIcon
                    : m.lead == "pause" ? U.Icon("M6 4.5v7M10 4.5v7", 16, alert ? C.White : C.Soft)
                    : m.lead == "dot" ? U.Box(8, 8, alert ? C.White : C.Amber, 4)
                    : m.lead == "check" ? U.Icon("M3.5 8.5l3 3 6-7", 16, alert ? C.White : C.Done, 1.75, false) : (FrameworkElement)null;
                U.Show(lead, m.lead != "none");
            }
            ringIcon.Track = alert ? "#4dffffff" : C.Fill; ringIcon.Tone = alert ? C.White : m.tone; ringIcon.Elapsed = m.elapsed; ringIcon.InvalidateVisual();
        }

        public void Refresh(bool animate)
        {
            m = IslandModel.From(e);
            Tell();
            U.Show(undo, e.CanUndo);
            if (e.CanUndo) undoText.Text = e.Undo.says;
            if (IsOpen) Current.Refresh();
            Morph(animate);
        }
    }

    /// <summary>The window that keeps the island above other apps, in the taskbar or at the top of the main screen. It is the only window.</summary>
    public class IslandWindow : Window
    {
        public IslandView View { get; private set; }
        readonly Engine e;

        public IslandWindow(Engine e)
        {
            this.e = e;
            Title = "Focus";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; UseLayoutRounding = true; FontFamily = U.Sans;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Make();
            Place();
            Deactivated += delegate { if (!App.Aside) View.SetOpen(false, true); };
            PreviewKeyDown += OnKey;
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs c) { if (!App.Quitting) c.Cancel = true; };
            SourceInitialized += delegate
            {
                var h = new WindowInteropHelper(this).Handle;
                SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80);   // Tool window: not in Alt+Tab.
                // A click on the taskbar brings it to the front, over the island: the island goes back above it.
                hook = delegate { Above(); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Above)); };
                SetWinEventHook(3, 3, IntPtr.Zero, hook, 0, 0, 0);
            };
        }

        /// <summary>The island itself. It is made again when the taskbar turns light or dark.</summary>
        void Make()
        {
            var old = View;
            View = new IslandView(e) { Dragged = Slide, Menu = old == null ? null : old.Menu };
            Content = View;
        }

        void OnKey(object sender, KeyEventArgs k)
        {
            if (!View.IsOpen) return;
            if (k.Key == Key.Escape)
            {
                if (View.Current.Cancel()) { }
                else if (View.PageName == "add" || View.PageName == "ask") View.Back();
                else View.SetOpen(false, true);
            }
            else if (Keyboard.Modifiers != ModifierKeys.Control) return;
            else if (k.Key == Key.N) View.Add(null, null, null, null);
            else if (k.Key == Key.D1) View.Go("now");
            else if (k.Key == Key.D2) { View.Ahead = 0; View.Go("today"); }
            else if (k.Key == Key.D3) { View.Ahead = 0; View.Go("week"); }
            else if (k.Key == Key.D4) View.Go("stats");
            else if (k.Key == Key.Z && !(Keyboard.FocusedElement is TextBox) && e.CanUndo) e.TakeBack();
            else return;
            k.Handled = true;
        }

        /// <summary>How far from the centre the island can go and still open on the screen.</summary>
        static double Reach { get { return Math.Max(0, (SystemParameters.WorkArea.Width - IslandView.RootW) / 2); } }

        bool low;
        Taskbar bar;
        WinEvent hook;

        /// <summary>There is room for the island in the taskbar, whether or not the user wants it there.</summary>
        public static bool Room { get { return Taskbar.Find().Free > 0; } }

        public void Place()
        {
            bar = Taskbar.Find();
            if (bar.Dark != C.Dark) { U.Dress(bar.Dark); Make(); }
            low = !e.D.top && bar.Free > 0;
            if (low)
            {
                Width = IslandView.RootW + 40;
                Height = Math.Min(bar.Top, 860) + bar.Height;
                View.Margin = new Thickness(0);
                View.MaxPanel = Height - bar.Height - 12 - 24;
                View.Stand(Height, bar.Height);
                Left = bar.Left + Math.Max(0, Math.Min(bar.Free, e.D.barX));
                Top = bar.Top + bar.Height - Height;
                if (App.Aside) Left = -6000; else Above();
                return;
            }
            View.Margin = new Thickness(0, 8, 0, 0);
            View.Hang();
            var area = SystemParameters.WorkArea;
            Width = IslandView.RootW + 40;
            Height = Math.Min(area.Height, 860);
            View.MaxPanel = Height - 8 - 40;
            Left = area.Left + (area.Width - Width) / 2 + Math.Max(-Reach, Math.Min(Reach, e.D.islandX));
            Top = area.Top;
            if (App.Aside) Left = -6000;
        }

        /// <summary>Back above the taskbar, without taking the focus.</summary>
        void Above()
        {
            if (!low || !IsVisible) return;
            var me = new WindowInteropHelper(this).Handle;
            var tray = Taskbar.Handle;
            for (var h = me; tray != IntPtr.Zero && (h = GetWindow(h, 3)) != IntPtr.Zero; )
                if (h == tray) { SetWindowPos(me, (IntPtr)(-1), 0, 0, 0, 0, 0x13); return; }
        }

        /// <summary>Slides along the taskbar or the top of the screen. The corner and the centre pull a little.</summary>
        void Slide(double dx, bool done)
        {
            if (low)
            {
                double at = Math.Max(0, Math.Min(bar.Free, e.D.barX + dx));
                if (at < 18) at = 0;
                Left = bar.Left + at;
                if (done) { e.D.barX = at; e.Save(); }
                return;
            }
            var area = SystemParameters.WorkArea;
            double x = Math.Max(-Reach, Math.Min(Reach, e.D.islandX + dx));
            if (Math.Abs(x) < 18) x = 0;
            Left = area.Left + (area.Width - Width) / 2 + x;
            if (done) { e.D.islandX = x; e.Save(); }
        }

        public void Open(string page)
        {
            Show();
            if (!App.Aside) Activate();
            View.Open(page, true);
        }

        /// <summary>Out of the way of full-screen video, games and presentations.</summary>
        public void MakeRoom()
        {
            if (!e.D.island || View.IsOpen) return;
            // The taskbar can change: another size, icons on the left, hidden, or started again.
            if (!bar.Same(Taskbar.Find())) Place();
            if (App.Aside) return;
            Above();
            int state;
            // 3 is a game, 4 a presentation. 2 may also be an overlay that covers nothing, so the window in front must fill the screen.
            bool busy = SHQueryUserNotificationState(out state) == 0 && (state == 3 || state == 4 || (state == 2 && Filled()));
            if (busy && IsVisible) Hide(); else if (!busy && !IsVisible) Show();
        }

        delegate void WinEvent(IntPtr k, uint ev, IntPtr h, int o, int c, uint t, uint ms);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, WinEvent f, uint p, uint t, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint which);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        static bool Filled()
        {
            Edges r;
            var screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            return GetWindowRect(GetForegroundWindow(), out r) && r.left <= screen.Left && r.top <= screen.Top && r.right >= screen.Right && r.bottom >= screen.Bottom;
        }

        struct Edges { public int left, top, right, bottom; }
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Edges r);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    }
}
