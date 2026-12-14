using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FocusPlanner
{
    public static class Fmt
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string Time(int min) { return (min / 60 % 24) + ":" + (min % 60).ToString("00"); }
        public static string Time(DateTime d) { return d.ToString("H:mm", Inv); }
        /// <summary>"today", "tomorrow", or the weekday.</summary>
        public static string DayName(int ahead) { return ahead == 0 ? "today" : ahead == 1 ? "tomorrow" : FocusPlanner.Clock.Now.AddDays(ahead).ToString("dddd", Inv); }
        public static string LongDay(DateTime d) { return d.ToString("dddd d MMMM", Inv); }

        /// <summary>"1h 40m", "2h", "25m".</summary>
        public static string Dur(double minutes)
        {
            int t = (int)Math.Round(minutes), h = t / 60, m = t % 60;
            return h == 0 ? m + "m" : (m == 0 ? h + "h" : h + "h " + m + "m");
        }

        /// <summary>As Dur, with minutes always shown: "7h 0m".</summary>
        public static string DurFull(double minutes)
        {
            int t = (int)Math.Round(minutes), h = t / 60;
            return h == 0 ? t + "m" : h + "h " + (t % 60) + "m";
        }

        /// <summary>Time saved, in plain words: "15 min", "1h 5m", or "5 min over" below zero.</summary>
        public static string Saved(double minutes)
        {
            int t = (int)Math.Round(minutes), n = Math.Abs(t);
            return (n >= 60 ? Dur(n) : n + " min") + (t < 0 ? " over" : "");
        }

        /// <summary>The balance of a day: "+15 min", "−20 min" or "0 min".</summary>
        public static string Signed(double minutes) { return Sign(minutes) + Saved(Math.Abs(minutes)); }
        /// <summary>The same, short: "+15m".</summary>
        public static string SignedShort(double minutes) { return Sign(minutes) + Dur(Math.Abs(minutes)); }
        static string Sign(double minutes) { int t = (int)Math.Round(minutes); return t > 0 ? "+" : t < 0 ? "−" : ""; }

        /// <summary>The same where no label says what it is: "15 min saved", "5 min over".</summary>
        public static string SavedSays(double minutes) { return Saved(minutes) + (Math.Round(minutes) < 0 ? "" : " saved"); }

        public static string Clock(double seconds)
        {
            int s = Math.Max(0, (int)Math.Ceiling(seconds));
            return s / 60 + ":" + (s % 60).ToString("00");
        }

        /// <summary>Time that counts up: "4:12", then "1h 5m".</summary>
        public static string Timer(double seconds) { int s = Math.Max(0, (int)seconds); return s < 3600 ? s / 60 + ":" + (s % 60).ToString("00") : Dur(Math.Floor(s / 60.0)); }

        public static string Ratio(double r) { return r.ToString("0.00", Inv); }
        public static string Short(double r) { return r.ToString("0.#", Inv); }
        public static string Count(int n, string one, string many) { return n + " " + (n == 1 ? one : many); }

        public static string Word(int n)
        {
            string[] w = { "No", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten" };
            return n < w.Length ? w[n] : n.ToString();
        }

        public static string WeekRange(DateTime a, DateTime b)
        {
            return a.Month == b.Month ? a.Day + "–" + b.Day + " " + b.ToString("MMM", Inv)
                : a.ToString("d MMM", Inv) + "–" + b.ToString("d MMM", Inv);
        }
    }

    public class Pattern { public string type; public double ratio; public int weeks; }

    public class WeekRow
    {
        public string type; public int tasks; public double est, actual; public bool pattern;
        public double Saved { get { return est - actual; } }
        public double Accuracy { get { return est > 0 ? actual / est : 0; } }
    }

    public class DayFocus { public DateTime date; public double actual, planned, paused; }

    /// <summary>A pause, in minutes from midnight.</summary>
    public class Pause { public double from, to; }

    /// <summary>The planning rules: estimates, scheduling, saved time, weekly patterns. No UI, no state.</summary>
    public static class Planner
    {
        public static readonly string[] Types = { "Client deliverable", "Research", "Writing", "Building", "Planning", "Admin" };
        public static readonly string[] Deep = { "Client deliverable", "Research", "Writing", "Building" };
        public static readonly int[][] Intervals = { new[] { 25, 5 }, new[] { 50, 10 }, new[] { 90, 15 } };
        /// <summary>The hours in sight. The rest of the day is a scroll away.</summary>
        public const int SeeFrom = 7 * 60, SeeTo = 22 * 60;
        public const int LongBreakExtra = 15, MaxSessions = 12, SplitAbove = 6;

        public static int LongBreaks(int sessions, int work) { return work == 25 ? sessions / 4 : 0; }

        /// <summary>Calendar minutes for an estimate: sessions, breaks and long breaks.</summary>
        public static int BlockLength(int sessions, int work, int rest)
        {
            return sessions * (work + rest) + LongBreaks(sessions, work) * LongBreakExtra;
        }

        /// <summary>When the user wants to stop on a day, or -1: not set. Without a choice for the day, it is the last one for that weekday.</summary>
        public static int Finish(Data d, string date)
        {
            return !d.ends.ContainsKey(date) && string.CompareOrdinal(date, Clock.Today) < 0 ? -1 : Wanted(d, date);
        }

        /// <summary>The same, also for a day that is over.</summary>
        public static int Wanted(Data d, string date)
        {
            int at;
            if (d.ends.TryGetValue(date, out at)) return at > 0 ? at : -1;
            return d.usualEnds.TryGetValue(Clock.Parse(date).DayOfWeek.ToString(), out at) ? at : -1;
        }

        /// <summary>When the user usually starts: the middle of the last 20 days with work. -1: fewer than three days to learn from.</summary>
        public static int UsualStart(Data d)
        {
            var first = d.blocks.Where(b => b.startedAt != null).GroupBy(b => b.startedAt.Substring(0, 10)).OrderByDescending(g => g.Key, StringComparer.Ordinal).Take(20)
                .Select(g => (int)Clock.Parse(g.Min(b => b.startedAt)).TimeOfDay.TotalMinutes).OrderBy(x => x).ToList();
            return first.Count < 3 ? -1 : first[(first.Count - 1) / 2] / 15 * 15;
        }

        /// <summary>Where Focus begins to place tasks on a day. Earlier hours are the user's: only they put something there.</summary>
        public static int StartOf(Data d) { int at = UsualStart(d); return at < 0 ? 9 * 60 : at; }

        /// <summary>The minutes until the user wants to stop today, or -1 when that is not set.</summary>
        public static int Left(Data d, DateTime now)
        {
            int end = Finish(d, Clock.Day(now));
            return end < 0 ? -1 : Math.Max(0, end - Math.Max(UsualStart(d), (int)now.TimeOfDay.TotalMinutes));
        }

        /// <summary>The first minute of a day that Focus may plan: from now on, once the user has started.</summary>
        public static int PlanFrom(Data d, string date, DateTime now)
        {
            if (date != Clock.Day(now)) return StartOf(d);
            int t = Ceil5(now.TimeOfDay.TotalMinutes);
            return d.blocks.Any(b => b.startedAt != null && b.startedAt.StartsWith(date, StringComparison.Ordinal)) ? t : Math.Max(t, StartOf(d));
        }

        public static int Ceil5(double minutes) { return (int)Math.Ceiling(minutes / 5 - 1e-9) * 5; }

        static IEnumerable<Block> Occupied(Data d, string date, string except)
        {
            return d.blocks.Where(b => b.date == date && !b.Hidden() && b.id != except).OrderBy(b => b.start);
        }

        public static bool IsFree(Data d, string date, int start, int len, string except)
        {
            return start >= 0 && start + len <= 1440 && !Occupied(d, date, except).Any(b => start < b.End() && b.start < start + len);
        }

        /// <summary>The first free slot of this length, from the minute that Focus may plan.</summary>
        public static int NextSlot(Data d, string date, int len, DateTime now, string except)
        {
            int t = PlanFrom(d, date, now);
            foreach (var b in Occupied(d, date, except))
                if (b.End() > t && b.start < t + len) t = Ceil5(b.End());
            return Math.Max(0, Math.Min(t, 1440 - len));
        }

        /// <summary>The free slot nearest to a wanted start, or -1.</summary>
        public static int NearestSlot(Data d, string date, int want, int len, string except)
        {
            want = Math.Max(0, Math.Min(1440 - len, want));
            for (int off = 0; off < 1440; off += 5)
            {
                if (IsFree(d, date, want + off, len, except)) return want + off;
                if (IsFree(d, date, want - off, len, except)) return want - off;
            }
            return -1;
        }

        // ---- One day ----

        public static List<Block> Day(Data d, string date) { return d.blocks.Where(b => b.date == date && b.status != Status.Inbox).OrderBy(b => b.start).ToList(); }
        public static List<Block> Tasks(Data d, string date) { return Day(d, date).Where(b => b.IsTask()).ToList(); }
        public static int Done(Data d, string date) { return Tasks(d, date).Count(b => b.status == Status.Finished); }
        public static double PlannedFocus(Data d, string date) { return Day(d, date).Where(b => b.IsFocus()).Sum(b => (double)b.SessionsHere() * b.work); }
        public static double ActualFocus(Data d, string date) { return Day(d, date).Sum(b => b.focusSec) / 60.0; }

        /// <summary>The tasks of a day that still wait for an outcome.</summary>
        public static List<Block> Unfinished(Data d, string date) { return Tasks(d, date).Where(b => b.Open()).ToList(); }

        /// <summary>The finish time has passed, and there are still tasks on today's plan.</summary>
        public static bool Late(Data d, DateTime now) { return Left(d, now) == 0 && Unfinished(d, Clock.Day(now)).Count > 0; }

        /// <summary>The pauses of a day, first to last, with the one that is going on. One of less than a minute is left out.</summary>
        public static List<Pause> Pauses(Data d, string date)
        {
            bool still = d.run.phase == "focus" && !d.run.running;
            var all = new List<Pause>();
            Action<TimeSpanRecord, bool> add = (p, running) =>
            {
                if (!p.start.StartsWith(date, StringComparison.Ordinal) || (p.end == null && !running)) return;
                DateTime from = Clock.Parse(p.start), to = p.end == null ? Clock.Now : Clock.Parse(p.end);
                if (to.Date > from.Date) to = from.Date.AddDays(1);
                if (running && p.end == null || (to - from).TotalMinutes >= 1) all.Add(new Pause { from = from.TimeOfDay.TotalMinutes, to = (to - from.Date).TotalMinutes });
            };
            foreach (var b in d.blocks.Where(b => b.date == date)) foreach (var p in b.pauses) add(p, still && d.run.mode == "task" && d.run.blockId == b.id);
            foreach (var p in d.pauses) add(p, still || d.run.phase == "idle");
            return all.OrderBy(p => p.from).ToList();
        }

        /// <summary>The time of a day that went to pauses, in minutes.</summary>
        public static double Paused(Data d, string date) { return Pauses(d, date).Sum(p => p.to - p.from); }

        /// <summary>The minutes of a day on each time-wasting site.</summary>
        public static Dictionary<string, double> WastedOn(Data d, string date)
        {
            Dictionary<string, double> day;
            return d.wasted.TryGetValue(date, out day) ? day.ToDictionary(x => x.Key, x => x.Value / 60) : new Dictionary<string, double>();
        }

        /// <summary>The time wasted on a day, in whole minutes.</summary>
        public static double Wasted(Data d, string date) { return Math.Floor(WastedOn(d, date).Values.Sum()); }

        /// <summary>The same for the seven days from a Monday: the sites, the worst first.</summary>
        public static List<KeyValuePair<string, double>> WastedInWeek(Data d, DateTime monday)
        {
            return Enumerable.Range(0, 7).SelectMany(i => WastedOn(d, Clock.Day(monday.AddDays(i)))).GroupBy(x => x.Key).Select(g => new KeyValuePair<string, double>(g.Key, Math.Floor(g.Sum(x => x.Value)))).Where(x => x.Value >= 1).OrderByDescending(x => x.Value).ToList();
        }

        /// <summary>The time balance of a day. It starts at zero, goes up when a task is finished under its estimate, and down when a task goes over. Near zero is best: the estimates were right.</summary>
        public static double Balance(Data d, string date) { return Day(d, date).Sum(b => Won(b)); }

        /// <summary>The tasks that changed the balance of a day, first to last.</summary>
        public static List<KeyValuePair<Block, double>> Ledger(Data d, string date)
        {
            return Day(d, date).Select(b => new KeyValuePair<Block, double>(b, Won(b))).Where(x => Math.Round(x.Value) != 0).OrderBy(x => x.Key.endedAt ?? "~", StringComparer.Ordinal).ToList();
        }

        /// <summary>It missed its estimate by a lot: worth asking why. A small miss is noise.</summary>
        public static bool BigMiss(Block b) { return b.Measured() && Math.Abs(b.SavedMin()) >= 10 && Math.Abs(b.Accuracy() - 1) >= 0.25; }

        /// <summary>The last finished task of the day, if it missed by a lot and nobody has said why.</summary>
        public static Block Unexplained(Data d, string date)
        {
            var b = Day(d, date).Where(x => x.IsFocus() && x.status == Status.Finished).OrderBy(x => x.endedAt ?? "", StringComparer.Ordinal).LastOrDefault();
            return b != null && b.reason == null && BigMiss(b) ? b : null;
        }

        /// <summary>How far the finished tasks of a week were off, on average, in minutes and either way. -1: there are none. Unlike the balance, a miss up and a miss down do not cancel out.</summary>
        public static double AverageMiss(Data d, DateTime monday)
        {
            var done = InWeek(d, monday).Where(b => b.Measured()).ToList();
            return done.Count == 0 ? -1 : done.Average(b => Math.Abs(b.SavedMin()));
        }

        /// <summary>What one task adds to the day's balance. Only a finished task adds to it; any task past its estimate takes from it, minute by minute.</summary>
        public static double Won(Block b)
        {
            if (!b.IsFocus() || b.sessions < 1) return 0;
            // A task from an earlier day that was already over then: that part was spent on that day.
            double spent = Math.Min(0, b.EstimateMin() - b.priorSec / 60);
            if (b.Measured()) return b.SavedMin() - spent;
            return b.status == Status.Finished ? 0 : Math.Min(0, b.SavedMin()) - spent;
        }

        /// <summary>Actual against estimated focus time of the day's finished tasks, or 0 when there are none.</summary>
        public static double DayAccuracy(Data d, string date) { return Accuracy(Day(d, date).Where(b => b.Measured())); }

        static double Accuracy(IEnumerable<Block> done)
        {
            double est = 0, act = 0;
            foreach (var b in done) { est += b.EstimateMin(); act += b.ActualMin(); }
            return est > 0 ? act / est : 0;
        }

        public static double WeekAccuracy(Data d, DateTime now) { return Accuracy(InWeek(d, Monday(now)).Where(b => b.Measured())); }

        /// <summary>Every task is finished, carried over or dropped: nothing is left to do.</summary>
        public static bool AllResolved(Data d, string date)
        {
            var t = Tasks(d, date);
            return t.Count > 0 && t.All(b => !b.Open());
        }

        public static Block Next(Data d, string date, string except, bool focusOnly)
        {
            return Tasks(d, date).FirstOrDefault(b => b.status == Status.Planned && b.id != except && (!focusOnly || b.IsFocus()));
        }

        /// <summary>What comes next on the day: the next task, or a calendar event before it.</summary>
        public static Block NextUp(Data d, DateTime now, string except)
        {
            double m = now.TimeOfDay.TotalMinutes;
            return Day(d, Clock.Day(now)).FirstOrDefault(b => b.id != except && b.status == Status.Planned && (b.IsTask() || (b.kind == Kind.Event && b.start > m)));
        }

        /// <summary>What could be planned on a day: new tasks without an estimate, and unfinished ones from the days before it. They wait for a decision and are never scheduled silently.</summary>
        public static List<Block> Inbox(Data d, string date)
        {
            return d.blocks.Where(b => b.status == Status.Inbox || (b.status == Status.Carried && !b.placed && string.CompareOrdinal(b.date, date) < 0)).OrderBy(b => b.date).ToList();
        }

        // ---- The week ----

        public static DateTime Monday(DateTime day) { return day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7)); }

        public static IEnumerable<Block> InWeek(Data d, DateTime monday)
        {
            string a = Clock.Day(monday), z = Clock.Day(monday.AddDays(7));
            return d.blocks.Where(b => string.CompareOrdinal(b.date, a) >= 0 && string.CompareOrdinal(b.date, z) < 0);
        }

        /// <summary>A type of work that missed its estimates in the same direction for three or more weeks. One miss is noise.</summary>
        public static Pattern PatternFor(Data d, string type, DateTime now)
        {
            DateTime monday = Monday(now);
            double est = 0, act = 0;
            int weeks = 0, dir = 0;
            for (int w = 0; w < 26; w++)
            {
                var f = InWeek(d, monday.AddDays(-7 * w)).Where(b => b.type == type && b.Measured()).ToList();
                if (f.Count == 0) { if (w == 0) continue; break; }
                double e = f.Sum(b => b.EstimateMin()), a = f.Sum(b => b.ActualMin()), r = a / e;
                int here = r >= 1.15 ? 1 : r <= 0.85 ? -1 : 0;
                if (here == 0 || (dir != 0 && here != dir)) break;
                dir = here; weeks++; est += e; act += a;
            }
            if (weeks < 3) return null;
            double ratio = Math.Round(act / est, 1);
            return Math.Abs(ratio - 1) < 0.05 ? null : new Pattern { type = type, ratio = ratio, weeks = weeks };
        }

        public static List<Pattern> Patterns(Data d, DateTime now)
        {
            return Types.Select(t => PatternFor(d, t, now)).Where(p => p != null).ToList();
        }

        public static string PatternClaim(Pattern p)
        {
            return p.ratio > 1 ? p.type + " takes " + Fmt.Short(p.ratio) + "× your estimate"
                : p.type + " takes " + (int)Math.Round((1 - p.ratio) * 100) + "% less time than you estimate";
        }

        /// <summary>Too little history to correct an estimate: it is a default, not a measurement.</summary>
        public static bool ColdStart(Data d, string type) { return d.blocks.Count(b => b.type == type && b.Measured()) < 3; }

        public static List<WeekRow> WeekRows(Data d, DateTime now)
        {
            var pat = Patterns(d, now).Select(p => p.type).ToList();
            var done = InWeek(d, Monday(now)).Where(b => b.Measured()).ToList();
            return Types.Select(t => new WeekRow
            {
                type = t,
                pattern = pat.Contains(t),
                tasks = done.Count(b => b.type == t),
                est = done.Where(b => b.type == t).Sum(b => b.EstimateMin()),
                actual = done.Where(b => b.type == t).Sum(b => b.ActualMin())
            }).Where(r => r.tasks > 0).ToList();
        }

        public static List<DayFocus> WeekDays(Data d, DateTime now)
        {
            DateTime m = Monday(now);
            var list = new List<DayFocus>();
            for (int i = 0; i < 7; i++)
            {
                string day = Clock.Day(m.AddDays(i));
                list.Add(new DayFocus { date = m.AddDays(i), actual = ActualFocus(d, day), planned = PlannedFocus(d, day), paused = Paused(d, day) });
            }
            return list;
        }

        /// <summary>False when the interval changed from task to task, so the numbers do not compare like for like.</summary>
        public static bool SameIntervals(Data d, DateTime now)
        {
            return InWeek(d, Monday(now)).Where(b => b.Measured()).Select(b => b.work).Distinct().Count() <= 1;
        }
    }
}
