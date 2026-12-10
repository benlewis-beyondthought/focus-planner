using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace FocusPlanner
{
    /// <summary>Add or edit a task: estimate in sessions, and see the time block that estimate needs.</summary>
    public class AddPage : IslandPage
    {
        const string Reactive = "Reactive", Rest = "Rest", Buffer = "Buffer";

        readonly Engine e;
        readonly IslandView island;
        readonly Block edit, inbox;
        readonly TextBox title;
        readonly Dictionary<string, Button> chips = new Dictionary<string, Button>();
        readonly Segmented intervals;
        readonly TextBlock count = Value(), length = Value(), focusText = U.Text("", 12, 16, C.Muted), hint = U.Text("", 12, 16, C.Muted),
            suggestText = U.Wrap(U.Text("", 13, 20, C.Tertiary)), lateText = U.Wrap(U.Text("", 13, 20, C.Tertiary)), blockText = U.Text("", 20, 28, C.Text, 600), when = U.Text("", 13, 20, C.Tertiary);
        readonly FrameworkElement typeField, focusFields, lengthField, summary, tooBig, tooLate;
        readonly Border suggestion;
        readonly Button use, primary, secondary;
        string picked;
        int interval, sessions = 2, minutes = 30;
        readonly int wanted;
        bool applied, big, late;
        readonly Tap fewer, more, shorter, longer;

        public override bool Draft { get { return edit == null && title.Text.Trim() != ""; } }

        public AddPage(Engine e, IslandView island, Block edit, string name, string type, Block inbox, int wanted)
        {
            this.wanted = wanted;
            this.e = e; this.island = island; this.edit = edit; this.inbox = inbox;
            picked = type ?? Planner.Types[0];
            if (edit != null)
            {
                picked = edit.kind == Kind.Focus ? edit.type : edit.kind == Kind.Reactive ? Reactive : edit.kind == Kind.Rest ? Rest : Buffer;
                if (edit.IsFocus()) { sessions = edit.sessions; interval = Math.Max(0, Array.FindIndex(Planner.Intervals, i => i[0] == edit.work)); applied = edit.correction > 0; }
                else minutes = edit.len;
            }

            title = U.Named(new TextBox { Text = edit != null ? edit.title : name ?? "", Tag = "What will you work on?", MaxLength = 120, FontFamily = U.Sans }, "Task");
            foreach (var t in Planner.Types.Concat(new[] { Reactive, Rest }))
            {
                string pick = t;
                var chip = U.Button(U.Text(t, 12, 16, C.Muted, 500), C.Sunken, C.Fill, 14, new Thickness(11, 0, 11, 0), delegate { picked = pick; applied = false; if (edit == null) Correct(); Update(); });
                chip.Height = 28;
                chips[t] = chip;
            }
            typeField = U.Wrapped(6, chips.Values);
            intervals = new Segmented(Planner.Intervals.Select(i => i[0] + "/" + i[1]).ToArray(), true, i => { interval = i; Update(); });
            var estimate = U.Col(6, U.Label("Estimate in sessions"), Stepper(count, "One session fewer", "One session more", d => sessions = Math.Max(1, Math.Min(Planner.MaxSessions, sessions + d)), out fewer, out more));
            var pace = U.Col(6, U.Label("Session length"), intervals);
            hint.HorizontalAlignment = HorizontalAlignment.Right;
            focusFields = U.Col(8, U.Cols("a*", estimate, U.At(pace, 20, 0, 0, 0)), U.Cols("a*", focusText, hint));
            lengthField = U.Col(6, U.Label("Length"), Stepper(length, "15 minutes shorter", "15 minutes longer", d => minutes = Math.Max(30, Math.Min(480, minutes + 15 * d)), out shorter, out longer));

            use = U.Pill("", false, 28, delegate { sessions = Suggested(Pattern()); applied = true; Update(); });
            suggestion = U.Well(U.Cols("*a", U.Mid(suggestText), U.At(U.Mid(use), 12, 0, 0, 0)));
            when.HorizontalAlignment = HorizontalAlignment.Right;
            summary = U.Well(U.Cols("a*", blockText, U.Mid(when)));
            tooBig = U.WarnCard("Split this task first", U.Wrap(U.Text("More than 6 sessions usually means the task isn't understood well enough yet. Split it, or keep this as a low-confidence estimate.", 13, 20, C.Tertiary)));
            tooLate = U.WarnCard("Past your finish time", lateText);

            primary = U.Pill("", true, Primary);
            secondary = U.Pill("", false, Secondary);
            Root = U.Col(16, title, typeField, focusFields, lengthField, suggestion, summary, tooBig, tooLate, U.At(U.Row(8, primary, secondary), 0, 0, 0, 4));

            title.TextChanged += delegate { Update(); };
            title.KeyDown += delegate(object s, KeyEventArgs k) { if (k.Key == Key.Enter && primary.IsEnabled) { k.Handled = true; Primary(); } };
            if (edit == null) Correct();
            Update();
        }

        public override void Shown() { if (App.Aside) return; title.Focus(); title.CaretIndex = title.Text.Length; }

        static TextBlock Value() { var t = U.Mid(U.Text("", 13, 20, C.Text, 600)); t.MinWidth = 28; t.TextAlignment = TextAlignment.Center; return t; }

        FrameworkElement Stepper(TextBlock value, string less, string more, Action<int> step, out Tap down, out Tap up)
        {
            AutomationProperties.SetLiveSetting(value, AutomationLiveSetting.Polite);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            down = U.IconButton(U.IconMinus, less, C.Clear, C.Fill, 28, delegate { step(-1); Update(); });
            up = U.IconButton(U.IconPlus, more, C.Clear, C.Fill, 28, delegate { step(1); Update(); });
            down.Repeats = up.Repeats = true;
            down.ToolTip = up.ToolTip = null;
            row.Children.Add(down);
            row.Children.Add(value);
            row.Children.Add(up);
            return U.Left(new Border { Background = U.B(C.Card), CornerRadius = new CornerRadius(14), Child = row });
        }

        string PickedKind { get { return picked == Reactive ? Kind.Reactive : picked == Rest ? Kind.Rest : picked == Buffer ? Kind.Buffer : Kind.Focus; } }
        Pattern Pattern() { return PickedKind == Kind.Focus ? Planner.PatternFor(e.D, picked, Clock.Now) : null; }
        int Suggested(Pattern p) { return Math.Max(1, Math.Min(Planner.MaxSessions, (int)Math.Round(sessions * p.ratio, MidpointRounding.AwayFromZero))); }
        double Ratio() { var p = Pattern(); double r; return e.D.corrections.TryGetValue(picked, out r) ? r : p != null ? p.ratio : 0; }

        /// <summary>A type of work with an accepted correction starts from the corrected estimate.</summary>
        void Correct()
        {
            double r;
            sessions = 2;
            if (!e.D.corrections.TryGetValue(picked, out r)) return;
            sessions = Math.Max(1, (int)Math.Round(2 * r, MidpointRounding.AwayFromZero));
            applied = true;
        }

        void Update()
        {
            bool focus = PickedKind == Kind.Focus, locked = edit != null && !Engine.Editable(edit);
            int work = Planner.Intervals[interval][0], rest = Planner.Intervals[interval][1];
            int len = focus ? Planner.BlockLength(sessions, work, rest) : minutes;
            string day = edit != null ? edit.date : Day(0);

            foreach (var c in chips)
            {
                bool on = c.Key == picked;
                c.Value.Background = U.B(on ? C.AccentSubtle : C.Sunken);
                ((TextBlock)c.Value.Content).Foreground = U.B(on ? C.AccentText : C.Muted);
                AutomationProperties.SetItemStatus(c.Value, on ? "selected" : "");
            }
            intervals.Select(interval);
            hint.Text = Planner.Deep.Contains(picked) ? "Deep work suits 50/10 or 90/15" : "Short focus work suits 25/5";
            count.Text = sessions.ToString();
            length.Text = Fmt.Dur(minutes);
            length.MinWidth = 56;
            fewer.IsEnabled = sessions > 1; more.IsEnabled = sessions < Planner.MaxSessions;
            shorter.IsEnabled = minutes > 30; longer.IsEnabled = minutes < 480;
            title.Tag = picked == Reactive ? "Email, calls, messages" : picked == Rest ? "Lunch" : "What will you work on?";
            focusText.Text = "= " + Fmt.Dur(sessions * work) + " of focus"
                + (applied && Ratio() > 0 ? " · corrected " + Fmt.Short(Ratio()) + "×" : focus && Planner.ColdStart(e.D, picked) ? " · default" : "");

            var p = Pattern();
            bool suggest = p != null && !applied && Suggested(p) != sessions;
            if (suggest)
            {
                suggestText.Text = Planner.PatternClaim(p) + (p.ratio > 1 ? ", " + Fmt.Word(p.weeks).ToLowerInvariant() + " weeks running." : ".");
                ((TextBlock)use.Content).Text = "Use " + Suggested(p);
            }

            int at = edit != null && Planner.IsFree(e.D, day, edit.start, len, edit.id) ? edit.start
                : edit == null && wanted >= 0 && Planner.IsFree(e.D, day, wanted, len, null) ? wanted : Planner.NextSlot(e.D, day, len, Clock.Now, edit == null ? null : edit.id);
            string range = Fmt.Time(at) + "–" + Fmt.Time(at + len);
            // The length of other blocks is already shown above.
            blockText.Text = focus ? Fmt.Dur(len) : range;
            when.Text = focus ? range : "";
            big = focus && sessions > Planner.SplitAbove;
            // A time that the user picked is never too late.
            int finish = Planner.Finish(e.D, day);
            bool full = !Planner.IsFree(e.D, day, at, len, null);
            late = edit == null && !big && (wanted < 0 || at != wanted) && (full || (finish >= 0 && at + len > finish));
            lateText.Text = "This doesn't fit before " + (finish >= 0 ? Fmt.Time(finish) : "midnight") + ". Put it on " + Fmt.DayName(island.Ahead + 1) + ", or carry something else over first.";

            U.Show(typeField, !locked); U.Show(focusFields, focus && !locked); U.Show(lengthField, !focus && !locked); U.Show(summary, !locked);
            U.Show(suggestion, suggest && !locked); U.Show(tooBig, big && !locked); U.Show(tooLate, late);
            bool named = Name() != "";
            ((TextBlock)primary.Content).Text = edit != null ? "Save" : big ? "Split into subtasks" : "Add to " + Fmt.DayName(island.Ahead);
            ((TextBlock)secondary.Content).Text = edit != null ? "Cancel" : big ? "Keep, low confidence" : late ? "Add to " + Fmt.DayName(island.Ahead + 1) : "Cancel";
            U.Show(secondary, edit == null && (big || late));
            primary.IsEnabled = named;
            secondary.IsEnabled = named || edit != null || (!big && !late);
        }

        string Day(int later) { return Clock.Day(Clock.Now.AddDays(island.Ahead + later)); }

        string Name()
        {
            string t = title.Text.Trim();
            return t != "" ? t : PickedKind == Kind.Rest ? "Lunch" : "";
        }

        void Primary()
        {
            if (edit != null)
            {
                string kind = PickedKind;
                bool f = kind == Kind.Focus;
                int[] iv = Planner.Intervals[interval];
                e.Edit(edit, kind, Name(), f ? picked : null, f ? sessions : 0, f ? iv[0] : 0, f ? iv[1] : 0, minutes, f && sessions > Planner.SplitAbove);
            }
            else if (big) Split();
            else AddOne(Name(), sessions, Day(0), false, wanted);
            Leave(true);
        }

        void Secondary()
        {
            bool add = edit == null && (big || late);
            if (add && !big) island.Ahead++;          // The Today page then shows the day it went to.
            if (add) AddOne(Name(), sessions, Day(0), big, big ? wanted : -1);
            Leave(add);
        }

        void Leave(bool saved)
        {
            if (saved && inbox != null) e.Remove(inbox);
            if (saved) island.Go(island.Tab == "week" ? "week" : "today"); else island.Back();
        }

        void AddOne(string name, int n, string date, bool low, int start)
        {
            bool f = PickedKind == Kind.Focus;
            int[] iv = Planner.Intervals[interval];
            int len = f ? Planner.BlockLength(n, iv[0], iv[1]) : minutes;
            var b = e.Add(new Block
            {
                kind = PickedKind, title = name, type = f ? picked : null, sessions = f ? n : 0, work = f ? iv[0] : 0, rest = f ? iv[1] : 0, len = minutes, date = date,
                lowConfidence = low, correction = f && applied ? Ratio() : 0, note = inbox == null ? null : inbox.note, link = inbox == null ? null : inbox.link
            }, start >= 0 && Planner.IsFree(e.D, date, start, len, null) ? start : -1);
            island.Fresh = b.id;
        }

        /// <summary>Parts of four sessions at most, as even as possible.</summary>
        void Split()
        {
            int parts = (sessions + 3) / 4, left = sessions;
            for (int i = 0; i < parts; i++)
            {
                int n = (int)Math.Ceiling(left / (double)(parts - i));
                AddOne(Name() + " (" + (i + 1) + " of " + parts + ")", n, Day(0), false, -1);
                left -= n;
            }
        }
    }
}
