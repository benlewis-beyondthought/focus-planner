using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace FocusPlanner
{
    /// <summary>The colours. There is a light and a dark set, and the taskbar decides: the island looks like a part of it. Every page uses these and nothing else.</summary>
    public static class C
    {
        static readonly Dictionary<string, string> light = new Dictionary<string, string> { { "Page", "#f7f7f9" }, { "Sunken", "#ffffff" }, { "Card", "#e9e9ee" }, { "Fill", "#e6e6eb" }, { "FillHover", "#d9d9e0" }, { "Grip", "#c3c3cc" }, { "Soft", "#656570" }, { "Muted", "#5b5b65" }, { "Tertiary", "#3c3c45" }, { "Text", "#1a1a1e" }, { "OnSolid", "#ffffff" }, { "Solid", "#3d68ea" }, { "SolidHover", "#3159d6" }, { "Accent", "#3d68ea" }, { "AccentSubtle", "#e4eafd" }, { "AccentBorder", "#b7c6f8" }, { "AccentText", "#2e55cc" }, { "AccentSoft", "#1f3d68ea" }, { "Done", "#2b9e5b" }, { "DoneSubtle", "#e2f3e9" }, { "Amber", "#d9801a" }, { "AmberBg", "#fdf2e0" }, { "AmberBorder", "#f0d19c" }, { "Edge", "#16000000" }, { "Thumb", "#ffffff" }, { "Hover", "#a6ffffff" } };
        static readonly Dictionary<string, string> dark = new Dictionary<string, string> { { "Page", "#1d1d20" }, { "Sunken", "#27272b" }, { "Card", "#2b2b30" }, { "Fill", "#37373d" }, { "FillHover", "#434349" }, { "Grip", "#55555f" }, { "Soft", "#9b9ba6" }, { "Muted", "#b4b4bd" }, { "Tertiary", "#cfcfd5" }, { "Text", "#f5f5f6" }, { "OnSolid", "#ffffff" }, { "Solid", "#3f67e6" }, { "SolidHover", "#5b81f4" }, { "Accent", "#6d93ff" }, { "AccentSubtle", "#212c4d" }, { "AccentBorder", "#3a5299" }, { "AccentText", "#aac1ff" }, { "AccentSoft", "#386d93ff" }, { "Done", "#3fbf74" }, { "DoneSubtle", "#1d3226" }, { "Amber", "#e9a23b" }, { "AmberBg", "#33270f" }, { "AmberBorder", "#6a4813" }, { "Edge", "#1effffff" }, { "Thumb", "#4a4a52" }, { "Hover", "#17ffffff" } };
        static Dictionary<string, string> now = light;

        public static bool Dark { get { return now == dark; } }
        public static void Use(bool black) { now = black ? dark : light; }

        public static string Page { get { return now["Page"]; } }
        public static string Sunken { get { return now["Sunken"]; } }
        public static string Card { get { return now["Card"]; } }
        public static string Fill { get { return now["Fill"]; } }
        public static string FillHover { get { return now["FillHover"]; } }
        public static string Grip { get { return now["Grip"]; } }
        public static string Soft { get { return now["Soft"]; } }
        public static string Muted { get { return now["Muted"]; } }
        public static string Tertiary { get { return now["Tertiary"]; } }
        public static string Text { get { return now["Text"]; } }
        public static string OnSolid { get { return now["OnSolid"]; } }
        public static string Solid { get { return now["Solid"]; } }
        public static string SolidHover { get { return now["SolidHover"]; } }
        public static string Accent { get { return now["Accent"]; } }
        public static string AccentSubtle { get { return now["AccentSubtle"]; } }
        public static string AccentBorder { get { return now["AccentBorder"]; } }
        public static string AccentText { get { return now["AccentText"]; } }
        public static string AccentSoft { get { return now["AccentSoft"]; } }
        public static string Done { get { return now["Done"]; } }
        public static string DoneSubtle { get { return now["DoneSubtle"]; } }
        public static string Amber { get { return now["Amber"]; } }
        public static string AmberBg { get { return now["AmberBg"]; } }
        public static string AmberBorder { get { return now["AmberBorder"]; } }
        public static string Edge { get { return now["Edge"]; } }
        public static string Thumb { get { return now["Thumb"]; } }
        public static string Hover { get { return now["Hover"]; } }
        public const string Clear = "#00ffffff";

        /// <summary>An announcement fills the pill with its own colour, with white text on it.</summary>
        public const string LoudBlue = "#3d68ea", LoudGreen = "#1e7f47", LoudAmber = "#ad620a", White = "#ffffff";

        /// <summary>A faint part, such as the track of a ring: black or white, let through a little.</summary>
        public static Brush Faint(double alpha) { return Tint(Dark ? Colors.White : Colors.Black, alpha); }
        public static Brush Tint(Color c, double alpha) { var b = new SolidColorBrush(Color.FromArgb((byte)(255 * alpha), c.R, c.G, c.B)); b.Freeze(); return b; }
    }

    public static class U
    {
        public static readonly FontFamily Sans = new FontFamily("Inter, Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Display = new FontFamily("Inter, Segoe UI Variable Display, Segoe UI");
        static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();

        public const string IconStats = "M3 11V8M7 11V3M11 11V6", IconPlus = "M7 3v8M3 7h8", IconMinus = "M3 7h8", IconCheck12 = "M2.5 6.5l2.5 2.5 4.5-5.5", IconCheck14 = "M3 7.5l2.5 2.5L11 4",
            IconPause14 = "M5 3.5v7M9 3.5v7", IconPlay14 = "M4.5 3.2v7.6L10.8 7z", IconBack14 = "M8.5 3.5L5 7l3.5 3.5", IconForward14 = "M5.5 3.5L9 7l-3.5 3.5", IconWarn12 = "M6 1.5l4.5 8.5h-9zM6 5v2";

        public static SolidColorBrush B(string hex)
        {
            SolidColorBrush b;
            if (!brushes.TryGetValue(hex, out b))
            {
                b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                b.Freeze();
                brushes[hex] = b;
            }
            return b;
        }

        public static ResourceDictionary Look()
        {
            using (System.IO.Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Look.xaml"))
            using (var r = new System.IO.StreamReader(s))
            {
                // The file holds the names of the colours: "@Text".
                string x = r.ReadToEnd();
                foreach (var p in typeof(C).GetProperties()) if (p.PropertyType == typeof(string)) x = x.Replace("\"@" + p.Name + "\"", "\"" + p.GetValue(null, null) + "\"");
                return (ResourceDictionary)XamlReader.Parse(x);
            }
        }

        /// <summary>Puts the app in its light or dark colours.</summary>
        public static void Dress(bool dark)
        {
            C.Use(dark);
            if (Application.Current == null) return;
            var all = Application.Current.Resources.MergedDictionaries;
            all.Clear();
            all.Add(Look());
        }

        // ---- Text ----

        public static TextBlock Text(string s, double size, double line, string color, int weight)
        {
            var t = new TextBlock
            {
                Text = s, FontFamily = size >= 20 ? Display : Sans, FontSize = size, LineHeight = line, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Foreground = B(color), FontWeight = FontWeight.FromOpenTypeWeight(weight)
            };
            System.Windows.Documents.Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
            // This font sits low in its line. Lifted, its capitals and digits are level with the icons beside them.
            t.RenderTransform = new TranslateTransform(0, size >= 20 ? -2 : -1);
            return t;
        }

        public static TextBlock Text(string s, double size, double line, string color) { return Text(s, size, line, color, 400); }
        public static TextBlock Label(string s) { return Text(s, 12, 16, C.Soft, 500); }
        public static TextBlock Ellipsis(TextBlock t) { t.TextTrimming = TextTrimming.CharacterEllipsis; t.TextWrapping = TextWrapping.NoWrap; return t; }
        public static TextBlock Wrap(TextBlock t) { t.TextWrapping = TextWrapping.Wrap; return t; }
        public static T At<T>(T el, double l, double t, double r, double b) where T : FrameworkElement { el.Margin = new Thickness(l, t, r, b); return el; }
        public static T Mid<T>(T el) where T : FrameworkElement { el.VerticalAlignment = VerticalAlignment.Center; return el; }
        public static T Left<T>(T el) where T : FrameworkElement { el.HorizontalAlignment = HorizontalAlignment.Left; return el; }
        public static T Named<T>(T el, string name) where T : DependencyObject { AutomationProperties.SetName(el, name); return el; }
        public static void Show(FrameworkElement el, bool on) { el.Visibility = on ? Visibility.Visible : Visibility.Collapsed; }

        public static FrameworkElement Icon(string data, double size, string color, double stroke, bool fill)
        {
            var p = new Path { Data = Geometry.Parse(data) };
            if (fill) p.Fill = B(color);
            else
            {
                p.Stroke = B(color); p.StrokeThickness = stroke;
                p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round; p.StrokeLineJoin = PenLineJoin.Round;
            }
            var c = new Canvas { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, UseLayoutRounding = false, IsHitTestVisible = false };
            c.Children.Add(p);
            return c;
        }

        /// <summary>The green check of something finished. It can draw itself.</summary>
        public static FrameworkElement Check(bool draw)
        {
            var c = (Canvas)Icon("M4.5 10.5l3.5 3.5 7.5-8.5", 20, C.Done, 1.75, false);
            if (!draw || !Motion.On) return c;
            var p = (Path)c.Children[0];
            p.StrokeDashArray = new DoubleCollection { 12, 12 };
            var a = new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(360)) { BeginTime = TimeSpan.FromMilliseconds(140), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            p.StrokeDashOffset = 12;
            a.Completed += delegate { p.StrokeDashArray = null; };
            p.BeginAnimation(Shape.StrokeDashOffsetProperty, a);
            return c;
        }

        public static FrameworkElement Icon(string data, double size, string color) { return Icon(data, size, color, 1.5, false); }

        // ---- Buttons ----

        /// <summary>A plain button: a fill, a lighter fill under the pointer, a small give when pressed, and an outline when it has keyboard focus.</summary>
        public static Tap Button(object content, string bg, string hover, double radius, Thickness pad, Action click) { return Dress(new Tap(), content, bg, hover, radius, pad, click); }

        public static T Dress<T>(T b, object content, string bg, string hover, double radius, Thickness pad, Action click) where T : Tap
        {
            var root = new FrameworkElementFactory(typeof(Grid));
            var fill = new FrameworkElementFactory(typeof(Border));
            fill.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            fill.SetBinding(Border.BackgroundProperty, Parent("Background"));
            root.AppendChild(fill);
            if (hover != null)
            {
                var over = new FrameworkElementFactory(typeof(Border));
                over.Name = "over";
                over.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
                over.SetValue(Border.BackgroundProperty, B(hover));
                over.SetValue(UIElement.OpacityProperty, 0.0);
                root.AppendChild(over);
            }
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.MarginProperty, pad);
            cp.SetBinding(FrameworkElement.HorizontalAlignmentProperty, Parent("HorizontalContentAlignment"));
            cp.SetBinding(FrameworkElement.VerticalAlignmentProperty, Parent("VerticalContentAlignment"));
            root.AppendChild(cp);

            var template = new ControlTemplate(typeof(Button)) { VisualTree = root };
            if (hover != null)
            {
                var t = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                t.EnterActions.Add(Glow(1, 90));
                t.ExitActions.Add(Glow(0, 220));
                template.Triggers.Add(t);
            }
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.35));
            template.Triggers.Add(off);

            b.Content = content; b.Background = B(bg); b.Template = template; b.Cursor = Cursors.Hand; b.FontFamily = Sans; b.FocusVisualStyle = FocusStyle(radius);
            b.HorizontalContentAlignment = HorizontalAlignment.Center; b.VerticalContentAlignment = VerticalAlignment.Center;
            if (content is TextBlock) b.SetBinding(AutomationProperties.NameProperty, new Binding("Text") { Source = content });
            if (click != null) b.Click += delegate { click(); };
            return b;
        }

        static BeginStoryboard Glow(double to, int ms)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms));
            Storyboard.SetTargetName(a, "over");
            Storyboard.SetTargetProperty(a, new PropertyPath(UIElement.OpacityProperty));
            var s = new Storyboard();
            s.Children.Add(a);
            return new BeginStoryboard { Storyboard = s };
        }

        static Binding Parent(string path) { return new Binding(path) { RelativeSource = RelativeSource.TemplatedParent }; }

        public static Style FocusStyle(double radius)
        {
            var r = new FrameworkElementFactory(typeof(Rectangle));
            r.SetValue(FrameworkElement.MarginProperty, new Thickness(-3));
            r.SetValue(Shape.StrokeProperty, B(C.Accent));
            r.SetValue(Shape.StrokeThicknessProperty, 2.0);
            r.SetValue(Rectangle.RadiusXProperty, radius + 3);
            r.SetValue(Rectangle.RadiusYProperty, radius + 3);
            var s = new Style();
            s.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate { VisualTree = r }));
            return s;
        }

        /// <summary>The island's button: blue for the one main action, grey for the rest.</summary>
        public static Tap Pill(string text, bool primary, Action click) { return Pill(text, primary, 32, click); }

        public static Tap Pill(string text, bool primary, double height, Action click)
        {
            double pad = height >= 32 ? 14 : 11, size = height >= 32 ? 13 : 12;
            var b = Button(Ellipsis(Text(text, size, size == 13 ? 20 : 16, primary ? C.OnSolid : C.Text, 500)), primary ? C.Solid : C.Fill, primary ? C.SolidHover : C.FillHover, height / 2, new Thickness(pad, 0, pad, 0), click);
            b.Height = height;
            return b;
        }

        public static Tap IconButton(string icon, string name, string bg, string hover, double size, Action click)
        {
            var b = Button(Icon(icon, 14, C.Text), bg, hover, size / 2, new Thickness(0), click);
            b.Width = b.Height = size;
            b.ToolTip = name;
            return Named(b, name);
        }

        // ---- Layout ----

        public static StackPanel Row(double gap, params UIElement[] items) { return Stack(Orientation.Horizontal, gap, items); }
        public static StackPanel Col(double gap, params UIElement[] items) { return Stack(Orientation.Vertical, gap, items); }

        static StackPanel Stack(Orientation o, double gap, UIElement[] items)
        {
            var s = new StackPanel { Orientation = o };
            for (int i = 0; i < items.Length; i++)
            {
                var f = (FrameworkElement)items[i];
                var m = f.Margin;
                if (i > 0) f.Margin = o == Orientation.Horizontal ? new Thickness(m.Left + gap, m.Top, m.Right, m.Bottom) : new Thickness(m.Left, m.Top + gap, m.Right, m.Bottom);
                if (o == Orientation.Horizontal) f.VerticalAlignment = VerticalAlignment.Center;
                s.Children.Add(f);
            }
            return s;
        }

        /// <summary>A grid row of "auto" (a) and "star" (*) columns, e.g. Cols("a*a", x, y, z).</summary>
        public static Grid Cols(string spec, params UIElement[] items)
        {
            var g = new Grid();
            for (int i = 0; i < items.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = spec[i] == '*' ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                Grid.SetColumn(items[i], i);
                g.Children.Add(items[i]);
            }
            return g;
        }

        /// <summary>Buttons that wrap to a second line when they do not fit.</summary>
        public static WrapPanel Wrapped(double gap, IEnumerable<FrameworkElement> items)
        {
            var w = new WrapPanel { Margin = new Thickness(0, 0, -gap, -gap) };
            foreach (var i in items) { i.Margin = new Thickness(0, 0, gap, gap); w.Children.Add(i); }
            return w;
        }

        public static Border Box(double w, double h, string color, double radius)
        {
            return new Border { Width = w, Height = h, Background = B(color), CornerRadius = new CornerRadius(radius), IsHitTestVisible = false };
        }

        public static FrameworkElement Dashed(double w, double h, double radius)
        {
            return new Rectangle
            {
                Width = w, Height = h, RadiusX = radius, RadiusY = radius, Stroke = B(C.Grip), StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 3, 2 }, IsHitTestVisible = false
            };
        }

        public static T Put<T>(Canvas c, T el, double left, double top) where T : UIElement
        {
            Canvas.SetLeft(el, left);
            Canvas.SetTop(el, top);
            c.Children.Add(el);
            return el;
        }

        /// <summary>A rounded rectangle whose corners ease into its sides, like a squircle. Where there is no room to ease, as in a pill, it has round ends.</summary>
        public static Geometry Smooth(double x, double y, double w, double h, double r)
        {
            double max = Math.Min(w, h) / 2;
            r = Math.Max(0.5, Math.Min(r, max));
            double s = Math.Max(0, Math.Min(0.6, max / r - 1)), p = (1 + s) * r;
            double arc = Math.PI / 2 * (1 - s), side = Math.Sin(arc / 2) * r * Math.Sqrt(2), beta = Math.PI / 4 * s;
            double c = r * Math.Tan((Math.PI / 2 - arc) / 4) * Math.Cos(beta), d = c * Math.Tan(beta), b = (p - side - c - d) / 3, a = 2 * b;
            var g = new StreamGeometry();
            using (var k = g.Open())
            {
                k.BeginFigure(new Point(x + p, y), true, true);
                for (int i = 0; i < 4; i++)
                {
                    // One corner, drawn as the top right one and turned a quarter each time.
                    int q = i;
                    Func<double, double, Point> at = (u, v) => q == 0 ? new Point(x + w - p + u, y + v) : q == 1 ? new Point(x + w - v, y + h - p + u) : q == 2 ? new Point(x + p - u, y + h - v) : new Point(x + v, y + p - u);
                    k.LineTo(at(0, 0), true, false);
                    if (s > 0.01) k.BezierTo(at(a, 0), at(a + b, 0), at(a + b + c, d), true, false);
                    k.ArcTo(at(a + b + c + side, d + side), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                    if (s > 0.01) k.BezierTo(at(p, p - a - b), at(p, p - a), at(p, p), true, false);
                }
            }
            g.Freeze();
            return g;
        }

        public static void RoundClip(FrameworkElement el, double radius)
        {
            el.SizeChanged += delegate { el.Clip = new RectangleGeometry(new Rect(0, 0, el.ActualWidth, el.ActualHeight), radius, radius); };
        }

        /// <summary>A quiet surface on the island.</summary>
        public static Border Well(UIElement child) { return new Border { Background = B(C.Sunken), CornerRadius = new CornerRadius(12), Padding = new Thickness(12), Child = child }; }

        public static Border WarnCard(string title, UIElement body)
        {
            var head = Row(6, Icon(IconWarn12, 12, C.Amber, 1.25, false), Text(title, 13, 20, C.Text, 600));
            return new Border { Background = B(C.AmberBg), BorderBrush = B(C.AmberBorder), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(11), Child = Col(4, head, body) };
        }

        public static MenuItem Item(string label, Action click)
        {
            var m = new MenuItem { Header = label };
            m.Click += delegate { click(); };
            return m;
        }
    }

    /// <summary>A button that gives a little when it is pressed. Held down, it can repeat.</summary>
    public class Tap : Button
    {
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly Spring spring;
        DispatcherTimer hold;
        /// <summary>No give: something else shows the press.</summary>
        public bool Still;

        public Tap()
        {
            RenderTransform = scale;
            RenderTransformOrigin = new Point(0.5, 0.5);
            spring = new Spring(0.0005, v => scale.ScaleX = scale.ScaleY = v[0], 1);
        }

        public bool Repeats { set { ClickMode = value ? ClickMode.Press : ClickMode.Release; hold = value ? new DispatcherTimer() : null; if (value) hold.Tick += delegate { if (!IsPressed || !IsEnabled) { hold.Stop(); return; } hold.Interval = TimeSpan.FromMilliseconds(90); OnClick(); }; } }

        public void Lift(double to) { spring.Go(0.28, 0.75, to); }

        /// <summary>Arrives: from a little smaller and unseen.</summary>
        public void Enter()
        {
            if (!Motion.On) return;
            Opacity = 0;
            Motion.Fade(this, 1, 220, 80);
            spring.Jump(0.94);
            spring.Go(0.42, 0.65, 1);
        }

        protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnIsPressedChanged(e);
            if (!Still) spring.Go(IsPressed ? 0.16 : 0.32, IsPressed ? 1 : 0.6, IsPressed ? Math.Max(0.92, 1 - 5 / Math.Max(1, ActualWidth)) : 1);
            if (hold == null) return;
            hold.Interval = TimeSpan.FromMilliseconds(400);
            hold.IsEnabled = IsPressed;
        }
    }

    /// <summary>A row of choices. The highlight slides to the one that is picked.</summary>
    public class Segmented : Border
    {
        readonly List<Button> items = new List<Button>();
        readonly Canvas layer = new Canvas { IsHitTestVisible = false };
        readonly Border thumb = U.Box(0, 24, C.Thumb, 12);
        readonly Grid row = new Grid();
        readonly Spring spring;
        int picked = -1;
        bool placed;

        public Segmented(string[] labels, bool stretch, Action<int> pick)
        {
            Height = 28; Padding = new Thickness(2); CornerRadius = new CornerRadius(14); Background = U.B(C.Card);
            spring = new Spring(0.1, v => { Canvas.SetLeft(thumb, v[0]); thumb.Width = Math.Max(0, v[1]); }, 0, 0);
            thumb.Opacity = 0;
            thumb.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.14 };
            layer.Children.Add(thumb);
            for (int i = 0; i < labels.Length; i++)
            {
                int n = i;
                var b = U.Button(U.Text(labels[i], 12, 16, C.Muted, 500), C.Clear, null, 12, new Thickness(stretch ? 4 : 12, 0, stretch ? 4 : 12, 0), delegate { pick(n); });
                var label = (TextBlock)b.Content;
                b.MouseEnter += delegate { label.Foreground = U.B(C.Text); };
                b.MouseLeave += delegate { label.Foreground = U.B(n == picked ? C.Text : C.Muted); };
                b.Height = 24;
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = stretch ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                Grid.SetColumn(b, i);
                row.Children.Add(b);
                items.Add(b);
            }
            row.SizeChanged += delegate { placed = false; Place(); };
            var g = new Grid();
            g.Children.Add(layer);
            g.Children.Add(row);
            Child = g;
        }

        public void Select(int index)
        {
            bool was = picked >= 0;
            if (index == picked && placed) return;
            if (!was) placed = false;
            picked = index;
            for (int i = 0; i < items.Count; i++)
            {
                ((TextBlock)items[i].Content).Foreground = U.B(i == index || items[i].IsMouseOver ? C.Text : C.Muted);
                AutomationProperties.SetItemStatus(items[i], i == index ? "selected" : "");
            }
            Motion.Fade(thumb, index >= 0 ? 1 : 0, 140, 0);
            Place();
        }

        void Place()
        {
            if (picked < 0 || items[picked].ActualWidth == 0) return;
            double x = 0;
            for (int i = 0; i < picked; i++) x += items[i].ActualWidth;
            if (placed) spring.Go(0.3, 0.8, x, items[picked].ActualWidth); else spring.Jump(x, items[picked].ActualWidth);
            placed = true;
        }
    }
}
