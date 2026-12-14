using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;

namespace FocusPlanner
{
    /// <summary>When the user wants to stop on a day: a slider over the hours that are left. At its far end there is no finish time.</summary>
    public class FinishPicker : StackPanel
    {
        const int Step = 15, Midnight = 1440;
        const double Knob = 22;

        readonly Engine e;
        readonly string date;
        readonly int first;
        readonly TextBlock value = U.Mid(U.Text("", 15, 20, C.Text, 600)), note = U.Wrap(U.Text("", 12, 16, C.Muted));
        readonly Slider slider;
        double grip;     // How far from its middle the knob was taken.
        bool held, setting;

        /// <param name="end">Ends the day now. Offered today, while there are tasks left.</param>
        public FinishPicker(Engine e, string date, double width, Action end)
        {
            this.e = e; this.date = date;
            Width = width; HorizontalAlignment = HorizontalAlignment.Left;
            bool today = date == Clock.Today;
            first = today ? Math.Min(Midnight - Step, ((int)Clock.Now.TimeOfDay.TotalMinutes / Step + 1) * Step) : Planner.SeeFrom;

            AutomationProperties.SetLiveSetting(value, AutomationLiveSetting.Polite);
            slider = U.Named(new Slider
            {
                Minimum = first, Maximum = Midnight, TickFrequency = Step, IsSnapToTickEnabled = true, SmallChange = Step, LargeChange = 60,
                Width = width, Height = 28, Template = Look(), FocusVisualStyle = U.FocusStyle(14), Cursor = Cursors.Hand, Margin = new Thickness(0, 8, 0, 0)
            }, "Finish time");
            slider.ValueChanged += delegate { if (setting) return; Say(Chosen); if (!held) Commit(); };
            // A press anywhere on the line takes hold of the knob. The choice is kept when the mouse lets go, not on the way.
            slider.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs a)
            {
                a.Handled = true;
                slider.Focus();
                held = slider.CaptureMouse();
                double at = a.GetPosition(slider).X - Knob / 2 - (slider.Value - first) * Pixels;
                grip = Math.Abs(at) <= Knob / 2 ? at : 0;
                Pull(a.GetPosition(slider).X);
            };
            slider.PreviewMouseMove += delegate(object sender, MouseEventArgs a) { if (held) Pull(a.GetPosition(slider).X); };
            slider.PreviewMouseLeftButtonUp += delegate { slider.ReleaseMouseCapture(); };
            slider.LostMouseCapture += delegate { LetGo(); };

            Children.Add(U.Cols("*a", U.Mid(U.Text("When do you want to finish?", 13, 20, C.Tertiary)), value));
            Children.Add(slider);
            Children.Add(Hours(width, today));
            var stop = U.Pill("End the day", false, 28, end);
            U.Show(stop, today && Planner.Unfinished(e.D, date).Count > 0);
            Children.Add(U.At(U.Cols("*a", U.Mid(note), U.At(stop, 12, 0, 0, 0)), 0, 10, 0, 0));
            if (Motion.On) { Opacity = 0; Motion.Fade(this, 1, 200, 60); }
            Update();
        }

        double Pixels { get { return (slider.Width - Knob) / (Midnight - first); } }

        /// <summary>The knob follows the mouse.</summary>
        void Pull(double x)
        {
            double at = first + (x - grip - Knob / 2) / Pixels;
            slider.Value = Math.Max(first, Math.Min(Midnight, Math.Round(at / Step) * Step));
        }

        /// <summary>To the quarter of an hour.</summary>
        int Chosen { get { return (int)Math.Round(slider.Value / Step) * Step; } }

        void LetGo()
        {
            if (!held) return;
            held = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(Commit));
        }

        void Commit()
        {
            int at = Chosen >= Midnight ? -1 : Chosen, was = Planner.Finish(e.D, date);
            if (at == was) return;
            e.SetFinish(date, Math.Max(0, at));
            Update();
        }

        /// <summary>The arrow keys go to the slider.</summary>
        public bool Holds { get { return slider.IsKeyboardFocused; } }

        public void Hold() { Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { slider.Focus(); })); }

        public void Update()
        {
            if (held) return;
            int at = Planner.Finish(e.D, date);
            setting = true;
            slider.Value = at < 0 ? Midnight : Math.Max(first, at);
            setting = false;
            Say(at < 0 ? Midnight : at);
            string day = Clock.Parse(date).ToString("dddd", CultureInfo.InvariantCulture);
            note.Text = at < 0 ? "Drag to set your finish time." : "Also used on future " + day + "s.";
        }

        void Say(int at)
        {
            value.Text = at >= Midnight ? "No finish time" : Fmt.Time(at);
            value.Foreground = U.B(at >= Midnight ? C.Muted : C.Text);
            slider.Foreground = U.B(at >= Midnight ? C.Grip : C.Accent);
            AutomationProperties.SetItemStatus(slider, value.Text);
        }

        /// <summary>The hours under the slider, as many as there is room for.</summary>
        UIElement Hours(double width, bool today)
        {
            var c = new Canvas { Width = width, Height = 16, Margin = new Thickness(0, 2, 0, 0) };
            double px = (width - Knob) / (Midnight - first);
            U.Put(c, U.Text(today ? "Now" : Fmt.Time(first), 11, 16, C.Soft, 500), 0, 0);
            var none = U.Text("No finish time", 11, 16, C.Soft, 500);
            none.Width = 84; none.TextAlignment = TextAlignment.Right;
            U.Put(c, none, width - 84, 0);
            int step = new[] { 60, 120, 180, 240, 360 }.First(s => s == 360 || s * px >= 56);
            for (int t = (first / step + 1) * step; t < Midnight; t += step)
            {
                double x = Knob / 2 + (t - first) * px;
                if (x < 56 || x > width - 104) continue;
                var label = U.Text(Fmt.Time(t), 11, 16, C.Soft, 500);
                label.Width = 40; label.TextAlignment = TextAlignment.Center;
                U.Put(c, label, x - 20, 0);
            }
            return c;
        }

        static ControlTemplate Look()
        {
            const string repeat = "<RepeatButton Command='Slider.{0}' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'>{1}</Grid></ControlTemplate></RepeatButton.Template></RepeatButton>";
            string fill = "<Border Height='6' CornerRadius='3' Margin='0,0,-11,0' Background='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Slider}}'/>";
            return (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'><Grid Background='Transparent'>"
                + "<Border Height='6' CornerRadius='3' Background='" + C.Fill + "'/><Track x:Name='PART_Track'>"
                + "<Track.DecreaseRepeatButton>" + string.Format(repeat, "DecreaseLarge", fill.Replace("{", "{{").Replace("}", "}}")).Replace("{{", "{").Replace("}}", "}") + "</Track.DecreaseRepeatButton>"
                + "<Track.IncreaseRepeatButton>" + string.Format(repeat, "IncreaseLarge", "") + "</Track.IncreaseRepeatButton>"
                + "<Track.Thumb><Thumb Width='22' Height='22' Focusable='False'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Fill='White'><Ellipse.Effect><DropShadowEffect BlurRadius='6' ShadowDepth='1' Direction='270' Opacity='0.28'/></Ellipse.Effect></Ellipse></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>"
                + "</Track></Grid></ControlTemplate>");
        }

        /// <summary>The button that opens it: "Finish time 17:00".</summary>
        public static Tap Opener(Data d, string date, string says, double size, bool open, Action click)
        {
            int at = Planner.Finish(d, date);
            string name = at < 0 ? "Set finish time" : "Finish time " + Fmt.Time(at);
            var b = U.Button(U.Row(2, U.Text(says ?? name, size, 16, C.Muted, 500), U.Icon(open ? "M4 8.5L7 5.5l3 3" : "M4 5.5L7 8.5l3-3", 14, C.Soft)), C.Clear, C.Fill, 8, new Thickness(8, 0, 4, 0), click);
            b.Height = 24;
            return (Tap)U.Named(b, name + (open ? ". Close" : ". Change"));
        }
    }
}
