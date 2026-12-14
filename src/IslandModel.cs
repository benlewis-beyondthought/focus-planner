using System;
using System.Collections.Generic;
using System.Linq;

namespace FocusPlanner
{
    public class Seg { public double fill; public string color; }
    public class Stat { public string label, value, note; }

    /// <summary>Everything the island shows, worked out from the plan. The wording follows the design.</summary>
    public class IslandModel
    {
        public string phase, title, meta, compact, trailing, time, lead, tone, note;
        /// <summary>In the taskbar: what is on now, and what its button does: "add", "start", "finish", "pause", "resume", "tomorrow", or "open" when there is nothing to do.</summary>
        public string name, act = "open";
        public double elapsed;
        public int waiting;
        public bool paused, showTime, controls;
        /// <summary>The finish time has passed, and tasks are left: the page offers to end the day.</summary>
        public bool late;
        /// <summary>The time wasted today, such as "12:04". Always in sight, from "0:00". Empty only when the user has chosen no sites.</summary>
        public string wasted = "";
        /// <summary>The user is on a time-wasting site now.</summary>
        public bool wasting;
        /// <summary>The unfinished tasks, once the day has ended.</summary>
        public List<string> carried = new List<string>();
        /// <summary>Nothing is planned for the rest of the day.</summary>
        public bool open;
        public Block next, reactive;
        /// <summary>A finished task that missed its estimate by a lot: ask why, once.</summary>
        public Block why;
        public List<Seg> segs = new List<Seg>();
        public List<Stat> stats = new List<Stat>();

        public static string Blue { get { return C.Accent; } }
        public static string Green { get { return C.Done; } }
        public static string Amber { get { return C.Amber; } }
        public static string Grey { get { return C.Soft; } }
        public const string Balance = "Time balance";
        const string Dot = " · ";

        public static IslandModel From(Engine e)
        {
            var d = e.D; var r = e.R; var b = e.Current;
            DateTime now = Clock.Now;
            string today = Clock.Today;
            var m = new IslandModel();
            double balance = Planner.Balance(d, today), accuracy = Planner.DayAccuracy(d, today);
            m.paused = e.AnyPause;
            m.time = Fmt.Clock(r.remaining);
            // A pause is counted up where a session is counted down.
            m.trailing = m.paused ? Fmt.Timer(e.PausedFor) : m.time;
            string since = "Paused at " + Fmt.Time(now.AddSeconds(-e.PausedFor));
            m.elapsed = r.total > 0 ? Math.Max(0, Math.Min(1, 1 - r.remaining / r.total)) : 0;
            m.next = Planner.Next(d, today, r.blockId, true);
            Block upNext = null;
            var nextAny = Planner.NextUp(d, now, r.blockId);
            m.lead = m.paused ? "pause" : "ring"; m.tone = Blue; m.showTime = true;

            if (r.phase == "break")
            {
                m.phase = "break"; m.title = m.compact = "Break"; m.tone = Green;
                if (b != null && b.status == Status.Active)
                {
                    int n = b.doneBefore + b.doneSessions + 1;
                    m.meta = "Session " + n + (n <= b.sessions ? " of " + b.sessions : "") + " starts at " + Fmt.Time(e.PhaseEnd);
                }
                else m.meta = nextAny != null ? "Next: " + nextAny.title + (nextAny.start > now.TimeOfDay.TotalMinutes ? " at " + Fmt.Time(nextAny.start) : "") : "Nothing else planned today";
                if (r.hold) m.meta = "Pauses when the break ends";
                m.segs.Add(new Seg { fill = m.elapsed, color = Green });
            }
            else if (r.phase == "focus" && r.mode == "finished" && b != null)
            {
                m.phase = "finished"; m.title = b.title; m.compact = "Finished"; m.lead = "check";
                m.meta = "Finished" + (b.Measured() ? Dot + Fmt.SavedSays(b.SavedMin()) + Dot + "accuracy " + Fmt.Ratio(b.Accuracy()) : "");
                m.note = m.paused ? "The session is paused." : "The session keeps running. Break at " + Fmt.Time(e.PhaseEnd) + " as planned.";
            }
            else if (r.phase == "focus" && b != null && e.AskOver)
            {
                m.phase = "over"; m.title = m.compact = b.title; m.lead = "dot";
                m.meta = OverMeta(b, r); OverSegs(m, r);
            }
            else if (r.phase == "focus" && b != null)
            {
                m.phase = "focus"; m.title = m.compact = b.title; m.controls = true;
                string live = m.paused ? Grey : Blue;
                if (r.mode == "review") { m.meta = "Reviewing the finished work"; m.segs.Add(new Seg { fill = m.elapsed, color = live }); }
                else if (e.PastEstimate) { m.meta = OverMeta(b, r); OverSegs(m, r); }
                else if (r.pulled) { m.meta = "In the rest of this session"; m.segs.Add(new Seg { fill = m.elapsed, color = live }); }
                else
                {
                    m.meta = "Session " + r.session + " of " + b.sessions;
                    for (int i = 1; i <= b.sessions; i++)
                        m.segs.Add(new Seg { fill = i < r.session ? 1 : i == r.session ? m.elapsed : 0, color = i < r.session ? Green : live });
                }
                if (m.paused) m.meta = since + Dot + char.ToLowerInvariant(m.meta[0]) + m.meta.Substring(1);
            }
            else if (Planner.AllResolved(d, today))
            {
                m.phase = "day"; m.title = m.compact = "Day done"; m.lead = "check"; m.showTime = false;
                m.meta = Fmt.LongDay(now); m.trailing = Planner.Done(d, today) + " of " + Planner.Tasks(d, today).Count;   // The balance would need its accuracy beside it.
                m.carried = Planner.Tasks(d, today).Where(x => x.status == Status.Carried).Select(x => x.title).ToList();
                m.note = m.carried.Count == 1 ? m.carried[0] + " was carried over."
                    : m.carried.Count > 1 ? m.carried.Count + " tasks were carried over." : "Nothing was carried over.";
            }
            else
            {
                // Not in the design: what the island shows before the first session and between tasks.
                m.phase = "idle"; m.lead = "none"; m.showTime = false;
                // The first thing that is still to do, whether it runs in sessions or not.
                var first = upNext = Planner.Next(d, today, null, false);
                m.next = first != null && first.IsFocus() ? first : null;
                nextAny = Planner.NextUp(d, now, first == null ? null : first.id);
                // It has not begun, so the page says that it is next, and when.
                bool ahead = first != null && first.start > now.TimeOfDay.TotalMinutes;
                string upcoming = first == null ? "" : ahead ? "Next at " + Fmt.Time(first.start) + Dot : "Next" + Dot;
                if (first != null) { m.title = first.title; m.compact = "Next: " + first.title; m.trailing = ahead ? "at " + Fmt.Time(first.start) : ""; }   // "at": elsewhere in this place is a clock that counts down.
                if (m.next != null)
                {
                    m.meta = upcoming + Fmt.Count(m.next.SessionsHere(), "session", "sessions") + (m.next.work == 25 ? "" : Dot + m.next.work + "/" + m.next.rest);
                }
                else if (first != null) { m.reactive = first; m.meta = (ahead ? "Next" + Dot : "") + "Reactive" + Dot + Fmt.Time(first.start) + "\u2013" + Fmt.Time(first.End()); }
                else
                {
                    m.waiting = Planner.Inbox(d, today).Count;
                    int left = Planner.Left(d, now), then = Planner.Tasks(d, Clock.Day(now.AddDays(1))).Count;
                    // Without a finish time, the day is over when its hours are.
                    bool more = left > 0 || (left < 0 && now.TimeOfDay.TotalMinutes < Planner.SeeTo);
                    m.open = true; m.act = more ? "add" : "tomorrow";
                    m.title = m.compact = more ? "No tasks planned" : "No tasks left today";
                    m.trailing = left > 0 ? Fmt.Dur(left) + " left" : "";
                    m.meta = m.waiting > 0 ? Fmt.Count(m.waiting, "task", "tasks") + " in the inbox"
                        : left > 0 ? Fmt.Dur(left) + " left" : more ? "" : "Tomorrow: " + (then > 0 ? Fmt.Count(then, "task", "tasks") : "no tasks planned");
                }
            }

            if (m.phase == "idle" && m.paused)
            {
                m.title = "Paused"; m.lead = "pause"; m.open = false;
                m.meta = since.Replace("Paused at", "Since") + (upNext != null ? Dot + "next: " + upNext.title : "");
                m.trailing = Fmt.Timer(e.PausedFor);
                m.next = m.reactive = null;
            }
            if (m.paused && m.phase != "day") { m.compact = "Paused"; m.act = "resume"; }
            else if (m.phase == "focus" || m.phase == "over") m.act = "pause";
            else if (m.phase == "idle" && m.next != null) m.act = "start";
            else if (m.reactive != null) m.act = "finish";
            m.name = m.phase == "idle" ? m.title : m.compact;

            double lost = Planner.Wasted(d, today);
            m.wasting = e.Site != null;
            if (d.sites.Count > 0) m.wasted = Fmt.Timer(Planner.WastedOn(d, today).Values.Sum() * 60 + 0.001);
            m.late = (m.phase == "idle" || m.phase == "break") && !m.paused && Planner.Late(d, now);
            int done = Planner.Done(d, today), total = Planner.Tasks(d, today).Count;
            if (m.phase != "focus" && m.phase != "over") m.why = Planner.Unexplained(d, today);
            // The balance never goes without its accuracy.
            var won = new Stat { label = Balance, value = Fmt.Signed(balance), note = accuracy > 0 ? "accuracy " + Fmt.Ratio(accuracy) : null };
            var pauses = Planner.Pauses(d, today);
            var paused = new Stat { label = m.phase == "day" ? "Paused" : "Paused today", value = Fmt.Dur(Math.Floor(Planner.Paused(d, today))), note = Fmt.Count(pauses.Count, "time", "times") };
            if (m.phase == "day")
            {
                m.stats.Add(new Stat { label = "Finished", value = done + " of " + total });
                m.stats.Add(won);
                m.stats.Add(new Stat { label = "Focus time", value = Fmt.Dur(Planner.ActualFocus(d, today)), note = "planned " + Fmt.Dur(Planner.PlannedFocus(d, today)) });
                if (pauses.Count > 0) m.stats.Add(paused);
            }
            else
            {
                // Before the first task there is nothing to count.
                bool begun = m.phase != "idle" || done > 0 || m.paused;
                // In a pause, what it costs matters more than what comes next.
                if (m.paused) m.stats.Add(paused);
                else if (nextAny != null) m.stats.Add(new Stat { label = (m.phase != "idle" ? "Next" : upNext != null && nextAny.start < upNext.start ? "Before that" : "After that") + Dot + Fmt.Time(nextAny.start), value = nextAny.title });
                if (begun || Math.Round(balance) != 0) m.stats.Add(won);
                if (begun) m.stats.Add(new Stat { label = "Done today", value = done + " of " + total });
            }
            if (lost >= 1) m.stats.Add(new Stat { label = "Time wasted", value = Fmt.Dur(lost) });
            return m;
        }

        static string OverMeta(Block b, Run r) { return "Session " + r.session + Dot + "estimate was " + b.sessions; }

        static void OverSegs(IslandModel m, Run r)
        {
            for (int i = 1; i < r.session; i++) m.segs.Add(new Seg { fill = 1, color = Green });
            m.segs.Add(new Seg { fill = m.elapsed, color = m.paused ? Grey : Amber });
        }
    }
}
