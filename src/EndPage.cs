using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FocusPlanner
{
    /// <summary>The end of the day: what is not finished yet. It is all carried over, unless the user says otherwise: one click is enough.</summary>
    public class EndPage : IslandPage
    {
        readonly Engine e;
        readonly IslandView island;
        readonly ContentControl body = new ContentControl { Focusable = false };
        readonly Dictionary<string, string> said = new Dictionary<string, string>();
        string key;

        public EndPage(Engine e, IslandView island)
        {
            this.e = e; this.island = island;
            Root = body;
            Foot = U.At(U.Row(8, U.Pill("End the day", true, End), U.Pill("Cancel", false, island.Back)), 0, 16, 0, 4);
            Refresh();
        }

        public override void Refresh()
        {
            var open = Planner.Unfinished(e.D, Clock.Today);
            string k = string.Join("|", open.Select(b => b.id + b.title + (said.ContainsKey(b.id) ? said[b.id] : "")));
            if (k == key) return;
            key = k;
            var had = Keyboard.FocusedElement as FrameworkElement;
            object held = had != null && body.IsAncestorOf(had) ? had.Tag : null;
            string text = open.Count == 0 ? "Every task is finished." : open.Any(b => b.IsFocus()) ? "Unfinished tasks are carried over, for you to plan again." : "Nothing is carried over.";
            var rows = U.Col(2, open.Select(b => (UIElement)Row(b, held)).ToArray());
            body.Content = U.Col(0, U.Text("End the day", 14, 20, C.Text, 600), U.Wrap(U.Text(text, 13, 20, C.Muted)), U.At(rows, 0, open.Count > 0 ? 12 : 0, 0, 0));
        }

        /// <summary>One task: a circle that says it is finished after all, and a cross that drops it.</summary>
        UIElement Row(Block b, object held)
        {
            string to;
            said.TryGetValue(b.id, out to);
            bool done = to == Status.Finished, gone = to == Status.Abandoned;

            var circle = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(done ? 0 : 1.5), BorderBrush = U.B(C.Grip), Background = U.B(done ? C.Done : C.Clear) };
            if (done) { var check = U.Icon(U.IconCheck12, 12, C.White, 1.75, false); check.HorizontalAlignment = HorizontalAlignment.Center; circle.Child = check; }
            var tick = U.Button(circle, C.Clear, C.Fill, 14, new Thickness(0), delegate { Say(b, Status.Finished); });
            tick.Width = tick.Height = 28; tick.Margin = new Thickness(-5, 0, 0, 0);
            tick.ToolTip = done ? "Not finished" : "Finished";
            U.Named(tick, tick.ToolTip + ": " + b.title);
            Keep(tick, b.id + "tick", held);

            var title = U.Mid(U.At(U.Ellipsis(U.Text(b.title, 13, 20, to == null ? C.Text : C.Soft, 500)), 6, 0, 0, 0));
            if (gone) title.TextDecorations = TextDecorations.Strikethrough;
            var says = U.Mid(U.At(U.Text(done ? "Finished" : gone ? "Abandoned" : b.IsFocus() ? "Carried over" : "Not carried over", 12, 16, C.Muted), 12, 0, 4, 0));
            FrameworkElement cross = new Border { Width = 24 };
            if (b.IsFocus())
            {
                var x = U.IconButton(gone ? U.IconPlus : U.IconCross, gone ? "Carry over" : "Abandon", C.Clear, C.Fill, 24, delegate { Say(b, Status.Abandoned); });
                U.Named(x, (gone ? "Carry over: " : "Abandon: ") + b.title);
                Keep(x, b.id + "cross", held);
                cross = x;
            }
            var row = U.Cols("a*aa", tick, title, says, U.Mid(cross));
            row.Height = 32;
            return row;
        }

        /// <summary>A click changes the row, and keeps the keyboard where it was.</summary>
        static void Keep(Tap b, string tag, object held)
        {
            b.Tag = tag;
            if (tag.Equals(held)) b.Loaded += delegate { b.Focus(); };
        }

        void Say(Block b, string outcome)
        {
            if (said.ContainsKey(b.id) && said[b.id] == outcome) said.Remove(b.id); else said[b.id] = outcome;
            Refresh();
        }

        void End()
        {
            e.EndDay(said);
            island.Go("now");
        }
    }
}
