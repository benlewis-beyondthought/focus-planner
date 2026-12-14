using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace FocusPlanner
{
    /// <summary>The list of tasks that wait for a place in the plan: new ones, and unfinished ones from earlier days.</summary>
    public class InboxPage : IslandPage
    {
        readonly Engine e;
        readonly IslandView island;
        readonly ContentControl body = new ContentControl { Focusable = false };
        string key;

        public InboxPage(Engine e, IslandView island)
        {
            this.e = e; this.island = island;
            Width = 480;
            Root = body;
            Refresh();
        }

        public override void Refresh()
        {
            string k = e.Version + Clock.Today + island.Ahead;
            if (k == key) return;
            key = k;
            var all = List(e, island.Ahead);
            var rows = all.Select(w => (UIElement)Row(e, island, w, island.Ahead, true)).ToArray();
            body.Content = U.Col(12, U.Text("Inbox", 14, 20, C.Text, 600), rows.Length == 0 ? (UIElement)U.Text("No tasks are waiting.", 13, 20, C.Muted) : U.Col(12, rows));
        }

        /// <summary>What can be planned on a day.</summary>
        public static List<Block> List(Engine e, int ahead) { return Planner.Inbox(e.D, Clock.Day(Clock.Now.AddDays(ahead))); }

        /// <summary>Under a day or a week: the task that waits, or the way to the list of them.</summary>
        public static UIElement Below(Engine e, IslandView island, List<Block> all, int ahead)
        {
            if (all.Count == 1) return Row(e, island, all[0], ahead, false);
            return U.Cols("*a", U.Mid(U.Text(Line(all), 12, 16, C.Muted)), U.Pill("Open inbox", true, 28, delegate { island.Inbox(ahead); }));
        }

        public static string Line(List<Block> all) { return all.Count == 1 ? (all[0].status == Status.Inbox ? "Inbox: " : "Carried over: ") + all[0].title : all.Count + " tasks in the inbox"; }

        /// <param name="roomy">In the list: with a second line that says where the task comes from.</param>
        static UIElement Row(Engine e, IslandView island, Block w, int ahead, bool roomy)
        {
            bool fresh = w.status == Status.Inbox;
            var text = roomy ? U.Col(0, U.Ellipsis(U.Text(w.title, 13, 20, C.Text, 500)), U.Ellipsis(U.Text(From(w), 12, 16, C.Muted))) : (FrameworkElement)U.Ellipsis(U.Text(Line(new List<Block> { w }), 12, 16, C.Muted));
            var plan = U.Pill("Add to " + Fmt.DayName(ahead), !roomy, 28, delegate
            {
                island.Ahead = ahead;
                if (fresh) island.Add(null, w.title, w.type, w); else e.Replan(w, Clock.Day(Clock.Now.AddDays(ahead)), -1);
            });
            string away = fresh ? "Remove" : "Abandon";
            Action drop = delegate { if (fresh) e.Remove(w); else e.Resolve(w, Status.Abandoned); };
            if (roomy) { U.Named(plan, "Add to " + Fmt.DayName(ahead) + ": " + w.title); return U.Cols("*a", U.Mid(text), U.At(U.Row(6, plan, U.Named(U.IconButton(U.IconCross, away, C.Clear, C.Fill, 28, drop), away + ": " + w.title)), 12, 0, -6, 0)); }
            return U.Cols("*a", U.Mid(text), U.At(U.Row(6, plan, U.Pill(away, false, 28, drop)), 12, 0, 0, 0));
        }

        /// <summary>"From Wednesday · 2 sessions left", or "New".</summary>
        static string From(Block w)
        {
            if (w.status == Status.Inbox) return "New";
            var day = Clock.Parse(w.date);
            int ago = (int)(Clock.Now.Date - day).TotalDays;
            string when = ago == 0 ? "today" : ago == 1 ? "yesterday" : ago < 7 ? day.ToString("dddd", CultureInfo.InvariantCulture) : day.ToString("d MMMM", CultureInfo.InvariantCulture);
            int left = w.sessions - w.doneBefore - w.doneSessions;
            return "Carried over from " + when + (left > 0 ? " · " + Fmt.Count(left, "session", "sessions") + " left" : "");
        }
    }
}
