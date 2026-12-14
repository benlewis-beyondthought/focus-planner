using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FocusPlanner
{
    using Map = Dictionary<string, object>;

    /// <summary>Every task as it really went, for Claude to learn from. The sums are worked out here, so that nobody has to add them up.</summary>
    public static partial class Api
    {
        const int MostTasks = 200, MostChanges = 100;

        static object History(Engine e, Map a)
        {
            string to = Date(a, "to") ?? Clock.Today, from = Date(a, "from") ?? Clock.Day(Clock.Parse(to).AddDays(-27)), type = Str(a, "type", 40);
            if (string.CompareOrdinal(from, to) > 0) throw new ApiError("\"from\" is after \"to\".");
            if (type != null) type = TypeOf(type, "");
            Func<string, bool> within = day => string.CompareOrdinal(day, from) >= 0 && string.CompareOrdinal(day, to) <= 0;
            var all = e.D.blocks.Where(b => b.IsFocus() && b.status != Status.Inbox && within(b.date) && (type == null || b.type == type)).OrderBy(b => b.date, StringComparer.Ordinal).ThenBy(b => b.start).ToList();
            var done = all.Where(b => b.Measured()).ToList();

            var r = new Map();
            r["from"] = from; r["to"] = to;
            r["finished_tasks"] = done.Count;
            if (done.Count > 0)
            {
                r["all"] = Group("All", done);
                r["by_type"] = Groups(done, b => b.type, Planner.Types);
                r["by_estimate"] = Groups(done, b => Size(b), new[] { "up to 30 min", "31-60 min", "61-120 min", "over 120 min" });
                r["by_start_time"] = Groups(done.Where(b => b.startedAt != null), b => Hour(b), new[] { "before 12:00", "12:00-15:00", "after 15:00" });
                r["by_pauses"] = Groups(done, b => b.pauses.Count == 0 ? "never paused" : "paused", new[] { "never paused", "paused" });
                r["reasons"] = ReasonsOf(done);
            }
            if (done.Count < 10) r["caution"] = "Too few finished tasks to draw conclusions from. Say so.";
            // The balance of a day is that of all its tasks, so it is left out when only one type was asked for.
            if (type == null) r["days"] = all.Select(b => b.date).Distinct().Select(d => DayBalance(e, d)).ToList();
            r["tasks"] = all.Skip(Math.Max(0, all.Count - MostTasks)).Select(b => Went(b)).ToList();
            if (all.Count > MostTasks) r["older_tasks_left_out"] = all.Count - MostTasks;
            var ids = new HashSet<string>(all.Select(b => b.id));
            var changes = e.D.log.Where(c => within(c.at.Substring(0, 10)) && (type == null || ids.Contains(c.id))).ToList();
            r["changes"] = changes.Skip(Math.Max(0, changes.Count - MostChanges)).Select(c => Changed(c)).ToList();
            return r;
        }

        static Map DayBalance(Engine e, string date)
        {
            var m = new Map { { "date", date }, { "weekday", Clock.Parse(date).ToString("dddd", CultureInfo.InvariantCulture) }, { "balance_minutes", Math.Round(Planner.Balance(e.D, date)) }, { "focus_minutes", Math.Round(Planner.ActualFocus(e.D, date)) }, { "planned_minutes", Planner.PlannedFocus(e.D, date) } };
            double accuracy = Planner.DayAccuracy(e.D, date), paused = Math.Floor(Planner.Paused(e.D, date));
            if (paused > 0) m["paused_minutes"] = paused;
            if (Planner.Wasted(e.D, date) > 0) m["wasted_minutes"] = Planner.Wasted(e.D, date);
            if (accuracy > 0) m["accuracy"] = Math.Round(accuracy, 2);
            return m;
        }

        /// <summary>One task: what was planned, and what happened.</summary>
        static Map Went(Block b)
        {
            var m = new Map { { "id", b.id }, { "date", b.date }, { "title", b.title }, { "type", b.type }, { "status", b.status }, { "estimated_minutes", b.EstimateMin() }, { "actual_minutes", Math.Round(b.ActualMin()) } };
            if (b.Measured()) { m["balance_minutes"] = Math.Round(b.SavedMin()); m["accuracy"] = Math.Round(b.Accuracy(), 2); }
            if (b.plannedStart != null) m["planned_start"] = Fmt.Time(b.plannedStart.Value);
            if (b.startedAt != null) m["started"] = Fmt.Time(Clock.Parse(b.startedAt));
            if (b.endedAt != null) m["ended"] = b.endedAt.StartsWith(b.date) ? Fmt.Time(Clock.Parse(b.endedAt)) : b.endedAt.Substring(0, 16).Replace('T', ' ');
            if (b.pauses.Count > 0) { m["pauses"] = b.pauses.Count; m["paused_minutes"] = Math.Round(b.pauses.Where(p => p.end != null).Sum(p => (Clock.Parse(p.end) - Clock.Parse(p.start)).TotalMinutes)); }
            if (b.breaks.Count > 0) m["breaks"] = b.breaks.Count;
            if (b.priorSec > 0) m["minutes_on_earlier_days"] = Math.Round(b.priorSec / 60);
            if (!string.IsNullOrEmpty(b.reason)) m["reason"] = b.reason;
            else if (Planner.BigMiss(b)) m["missed_by_a_lot"] = true;
            if (b.lowConfidence) m["low_confidence"] = true;
            if (b.correction > 0) m["correction"] = b.correction;
            return m;
        }

        static Map Changed(Change c)
        {
            var m = new Map { { "at", c.at.Substring(0, 16).Replace('T', ' ') }, { "what", c.what }, { "title", c.title } };
            if (c.from != null) m["from"] = c.from;
            if (c.to != null) m["to"] = c.to;
            return m;
        }

        static string Size(Block b) { double m = b.EstimateMin(); return m <= 30 ? "up to 30 min" : m <= 60 ? "31-60 min" : m <= 120 ? "61-120 min" : "over 120 min"; }
        static string Hour(Block b) { int h = Clock.Parse(b.startedAt).Hour; return h < 12 ? "before 12:00" : h < 15 ? "12:00-15:00" : "after 15:00"; }

        static List<Map> Groups(IEnumerable<Block> done, Func<Block, string> by, string[] order)
        {
            var g = done.GroupBy(by).ToDictionary(x => x.Key, x => x.ToList());
            return order.Where(g.ContainsKey).Select(x => Group(x, g[x])).ToList();
        }

        static Map Group(string name, List<Block> done)
        {
            double est = done.Sum(b => b.EstimateMin()), act = done.Sum(b => b.ActualMin());
            return new Map { { "group", name }, { "tasks", done.Count }, { "estimated_minutes", est }, { "actual_minutes", Math.Round(act) }, { "accuracy", Math.Round(act / est, 2) }, { "average_miss_minutes", Math.Round(done.Average(b => Math.Abs(b.SavedMin()))) } };
        }

        /// <summary>Why tasks missed their estimates by a lot, and how many nobody has explained.</summary>
        static Map ReasonsOf(IEnumerable<Block> blocks)
        {
            var m = new Map();
            var missed = blocks.Where(b => Planner.BigMiss(b)).ToList();
            foreach (var g in missed.Where(b => !string.IsNullOrEmpty(b.reason)).GroupBy(b => b.reason).OrderByDescending(g => g.Count())) m[g.Key] = g.Count();
            int none = missed.Count(b => string.IsNullOrEmpty(b.reason));
            if (none > 0) m["not_explained"] = none;
            return m;
        }
    }
}
