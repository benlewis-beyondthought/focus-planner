using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace FocusPlanner
{
    using Map = Dictionary<string, object>;

    public class ApiError : Exception { public ApiError(string m) : base(m) { } }

    /// <summary>What Claude can read and change. A plan is checked as a whole: it is saved completely, or not at all.</summary>
    public static partial class Api
    {
        const string NoGo = "Nothing was changed. ";

        public static string Answer(Engine e, string line)
        {
            var reply = new Map();
            try
            {
                var req = Json().DeserializeObject(line) as Map;
                if (req == null) throw new ApiError("The request was not readable.");
                e.Tick();
                reply["result"] = Call(e, Str(req, "method", 40), req.ContainsKey("args") ? req["args"] as Map ?? new Map() : new Map());
                reply["ok"] = true;
            }
            catch (ApiError x) { reply["ok"] = false; reply["error"] = x.Message; }
            catch (Exception x) { reply["ok"] = false; reply["error"] = "Focus could not do that: " + x.Message; }
            return Json().Serialize(reply);
        }

        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 20 }; }

        static object Call(Engine e, string method, Map a)
        {
            switch (method)
            {
                case "get_plan": return GetPlan(e, a);
                case "check_plan": return Plan(e, a, false);
                case "save_plan": return Plan(e, a, true);
                case "add_to_inbox": return Inbox(e, a);
                case "update_task": return Update(e, a);
                case "control_session": return Session(e, a);
                case "set_time_wasting_sites": return SetSites(e, a);
                case "end_day": return EndDay(e, a);
                case "get_review": return Review(e, a);
                case "get_history": return History(e, a);
                case "set_finish_time": return SetFinish(e, a);
                case "set_estimate_correction": return Correction(e, a);
            }
            throw new ApiError("This version of Focus does not know \"" + method + "\". Update the app.");
        }

        // ---- Reading ----

        static object GetPlan(Engine e, Map a)
        {
            string date = Date(a, "date") ?? Clock.Today;
            int days = Math.Max(1, Math.Min(14, Int(a, "days", 1)));
            var r = new Map();
            r["now"] = Clock.Now.ToString("dddd yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            if (Planner.UsualStart(e.D) >= 0) r["usual_start"] = Fmt.Time(Planner.UsualStart(e.D));
            r["session"] = Now(e);
            // What could be planned on the last of these days, so that today's unfinished tasks are there for tomorrow.
            string last = Clock.Day(Clock.Parse(date).AddDays(days - 1));
            r["inbox"] = Planner.Inbox(e.D, string.CompareOrdinal(last, Clock.Today) > 0 ? last : Clock.Today).Select(b => Item(e, b)).ToList();
            if (e.D.sites.Count > 0) r["time_wasting_sites"] = e.D.sites;
            r["days"] = Enumerable.Range(0, days).Select(i => DayOf(e, Clock.Day(Clock.Parse(date).AddDays(i)))).ToList();
            r["estimating"] = Planner.Types.Select(t => Estimating(e, t)).ToList();
            return r;
        }

        static Map Now(Engine e)
        {
            var m = new Map();
            m["state"] = e.AnyPause ? "paused" : e.R.phase;
            if (e.AnyPause) m["paused_minutes"] = Math.Floor(e.PausedFor / 60);
            if (e.R.hold) m["pauses_after_break"] = true;
            if (e.R.phase == "idle") return m;
            var b = e.Current;
            if (b != null) { m["task_id"] = b.id; m["task"] = b.title; }
            m["minutes_left"] = Math.Round(e.R.remaining / 60, 1);
            if (e.R.phase == "break") m["ends"] = Fmt.Time(e.PhaseEnd);
            else if (e.R.running) m["break_at"] = Fmt.Time(e.PhaseEnd);
            if (e.R.mode != "task") m["note"] = "The task is finished; its session runs to the normal break.";
            if (e.PastEstimate) m["past_estimate"] = true;
            return m;
        }

        static Map Estimating(Engine e, string type)
        {
            var m = new Map();
            double c;
            m["type"] = type;
            m["basis"] = Planner.ColdStart(e.D, type) ? "default" : "measured";
            m["finished_tasks"] = e.D.blocks.Count(b => b.type == type && b.Measured());
            if (e.D.corrections.TryGetValue(type, out c)) m["correction"] = c;
            var p = Planner.PatternFor(e.D, type, Clock.Now);
            if (p != null) m["pattern"] = new Map { { "factor", p.ratio }, { "weeks", p.weeks } };
            return m;
        }

        static Map DayOf(Engine e, string date)
        {
            var m = new Map();
            var blocks = Planner.Day(e.D, date);
            m["date"] = date;
            m["weekday"] = Clock.Parse(date).ToString("dddd", CultureInfo.InvariantCulture);
            m["blocks"] = blocks.Select(b => Item(e, b)).ToList();
            m["focus_planned_minutes"] = Planner.PlannedFocus(e.D, date);
            m["focus_done_minutes"] = Math.Round(Planner.ActualFocus(e.D, date));
            m["balance_minutes"] = Math.Round(Planner.Balance(e.D, date));
            PausesOf(e, date, m);
            var wasted = Planner.WastedOn(e.D, date).Where(x => x.Value >= 1).ToDictionary(x => x.Key, x => (object)Math.Floor(x.Value));
            if (wasted.Count > 0) { m["wasted_minutes"] = Planner.Wasted(e.D, date); m["wasted_by_site"] = wasted; }
            double accuracy = Planner.DayAccuracy(e.D, date);
            if (accuracy > 0) m["accuracy"] = Math.Round(accuracy, 2);
            int finish = Planner.Finish(e.D, date);
            if (finish >= 0)
            {
                m["finish"] = Fmt.Time(finish);
                m["finish_from"] = e.D.ends.ContainsKey(date) ? "chosen for this day" : "last choice for this weekday";
                m["free"] = Free(e, date, finish);
            }
            else if (e.D.ends.ContainsKey(date))
            {
                m["finish"] = "none: the user chose no set time";
                m["free"] = Free(e, date, Planner.SeeTo);
            }
            else if (string.CompareOrdinal(date, Clock.Today) >= 0) m["finish"] = "not set: ask the user until when";
            return m;
        }

        static void PausesOf(Engine e, string date, Map m)
        {
            var pauses = Planner.Pauses(e.D, date);
            if (pauses.Count == 0) return;
            m["paused_minutes"] = Math.Floor(Planner.Paused(e.D, date));
            m["pauses"] = pauses.Select(p => Fmt.Time((int)p.from) + "-" + Fmt.Time((int)p.to)).ToList();
        }

        /// <summary>The free time that Claude may plan: never after the finish time, nor before the user starts.</summary>
        static List<string> Free(Engine e, string date, int end)
        {
            var list = new List<string>();
            if (string.CompareOrdinal(date, Clock.Today) < 0) return list;
            int t = Planner.PlanFrom(e.D, date, Clock.Now);
            foreach (var b in Planner.Day(e.D, date).Where(x => !x.Hidden()))
            {
                if (Math.Min(b.start, end) - t >= 15) list.Add(Fmt.Time(t) + "-" + Fmt.Time(Math.Min(b.start, end)));
                t = Math.Max(t, b.End());
            }
            if (end - t >= 15) list.Add(Fmt.Time(t) + "-" + Fmt.Time(end));
            return list;
        }

        static Map Item(Engine e, Block b)
        {
            var m = new Map();
            m["id"] = b.id; m["title"] = b.title;
            m["kind"] = b.kind == Kind.Focus ? "task" : b.kind;
            m["status"] = b.status;
            if (b.type != null) m["type"] = b.type;
            if (b.status == Status.Inbox) m["added"] = b.date;
            else { m["date"] = b.date; m["start"] = Fmt.Time(b.start); m["end"] = Fmt.Time(b.End()); }
            if (b.IsFocus() && b.sessions > 0)
            {
                m["sessions"] = b.sessions;
                if (b.doneBefore + b.doneSessions > 0) m["sessions_done"] = b.doneBefore + b.doneSessions;
                m["interval"] = b.work + "/" + b.rest;
                m["focus_minutes"] = Math.Round(b.ActualMin());
                // Saved time never goes without its accuracy.
                if (b.Measured()) { m["saved_minutes"] = Math.Round(b.SavedMin()); m["accuracy"] = Math.Round(b.Accuracy(), 2); }
                if (!string.IsNullOrEmpty(b.reason)) m["reason"] = b.reason;
                else if (b.reason == null && Planner.BigMiss(b)) m["missed_by_a_lot"] = true;
                if (b.correction > 0) m["correction"] = b.correction;
            }
            if (b.startedAt != null && b.status == Status.Planned) m["started"] = true;
            if (b.lowConfidence) m["low_confidence"] = true;
            if (!string.IsNullOrEmpty(b.note)) m["note"] = b.note;
            if (!string.IsNullOrEmpty(b.link)) m["link"] = b.link;
            if (!string.IsNullOrEmpty(b.source)) m["event_id"] = b.source;
            return m;
        }

        static object Review(Engine e, Map a)
        {
            DateTime now = Clock.Now, at = Clock.Parse(Date(a, "week_of") ?? Clock.Today), monday = Planner.Monday(at);
            if (monday > now) throw new ApiError("That week has not started yet.");
            if (monday < Planner.Monday(now)) now = monday.AddDays(6).AddHours(23);   // A past week is read as it ended.
            var rows = Planner.WeekRows(e.D, now);
            var week = Planner.InWeek(e.D, monday).ToList();
            var r = new Map();
            r["week"] = Fmt.WeekRange(monday, monday.AddDays(6));
            r["by_type"] = rows.Select(x => Row(x.type, x.tasks, x.est, x.actual)).ToList();
            if (rows.Count > 0) r["all_focus_work"] = Row("All", rows.Sum(x => x.tasks), rows.Sum(x => x.est), rows.Sum(x => x.actual));
            r["patterns"] = Planner.Patterns(e.D, now).Select(p => new Map { { "type", p.type }, { "factor", p.ratio }, { "weeks", p.weeks }, { "says", Planner.PatternClaim(p) }, { "corrected", e.D.corrections.ContainsKey(p.type) } }).ToList();
            r["days"] = Planner.WeekDays(e.D, now).Select(d => new Map { { "day", d.date.ToString("ddd d MMM", CultureInfo.InvariantCulture) }, { "focus_minutes", Math.Round(d.actual) }, { "planned_minutes", d.planned }, { "balance_minutes", Math.Round(Planner.Balance(e.D, Clock.Day(d.date))) } }).ToList();
            double paused = Math.Floor(Planner.WeekDays(e.D, now).Sum(d => d.paused)), before = Math.Floor(Planner.WeekDays(e.D, monday.AddDays(-7)).Sum(d => d.paused));
            if (paused > 0 || before > 0) { r["paused_minutes"] = paused; r["paused_minutes_week_before"] = before; }
            var wasted = Planner.WastedInWeek(e.D, monday);
            double lastWeek = Planner.WastedInWeek(e.D, monday.AddDays(-7)).Sum(x => x.Value);
            if (wasted.Count > 0 || lastWeek > 0) { r["wasted_minutes"] = wasted.Sum(x => x.Value); r["wasted_minutes_week_before"] = lastWeek; r["wasted_by_site"] = wasted.ToDictionary(x => x.Key, x => (object)x.Value); }
            r["carried_over"] = week.Where(b => b.status == Status.Carried).Select(b => b.title).ToList();
            r["abandoned"] = week.Where(b => b.status == Status.Abandoned).Select(b => b.title).ToList();
            double miss = Planner.AverageMiss(e.D, monday), was = Planner.AverageMiss(e.D, monday.AddDays(-7));
            if (miss >= 0) r["average_miss_minutes"] = Math.Round(miss);
            if (was >= 0) r["average_miss_minutes_week_before"] = Math.Round(was);
            r["reasons"] = ReasonsOf(week);
            if (!Planner.SameIntervals(e.D, now)) r["caution"] = "Session lengths changed during the week, so the numbers do not compare like for like.";
            return r;
        }

        static Map Row(string type, int tasks, double est, double actual)
        {
            return new Map { { "type", type }, { "tasks", tasks }, { "estimated_minutes", est }, { "actual_minutes", Math.Round(actual) }, { "saved_minutes", Math.Round(est - actual) }, { "accuracy", Math.Round(actual / est, 2) } };
        }

        // ---- The plan ----

        static object Plan(Engine e, Map a, bool save)
        {
            // Always tried on a copy first, so that a mistake anywhere leaves the real plan untouched.
            var copy = new Engine(Store.Parse(Store.ToJson(e.D)), null);
            var dates = Apply(copy, a);
            if (save) { e.Batch = true; try { Apply(e, a); } finally { e.Batch = false; e.Undo = null; e.Bump(); } }
            var shown = save ? e : copy;
            var r = new Map();
            r["saved"] = save;
            r["days"] = dates.Select(d => DayOf(shown, d)).ToList();
            r["warnings"] = dates.SelectMany(d => Warnings(shown, d)).ToList();
            return r;
        }

        static List<string> Apply(Engine e, Map a)
        {
            string date = Date(a, "date") ?? Clock.Today;
            if (string.CompareOrdinal(date, Clock.Today) < 0) throw new ApiError(NoGo + date + " is in the past.");
            var errors = new List<string>();
            var dates = new List<string> { date };

            foreach (object o in List(a, "remove"))
                Try(errors, delegate
                {
                    var b = Known(e, o as string);
                    if (b.startedAt != null || b.id == e.R.blockId || (b.status != Status.Planned && b.status != Status.Inbox)) throw new ApiError("\"" + b.title + "\" cannot be removed: it has started or is already dealt with. Carry it over or abandon it instead.");
                    e.Remove(b);
                });

            // Lift everything that moves before placing anything, so that two blocks can swap places.
            var places = new List<Place>();
            foreach (object o in List(a, "move"))
                Try(errors, delegate
                {
                    var m = AsMap(o, "move");
                    var b = Known(e, Str(m, "id", 64));
                    string to = Date(m, "date") ?? b.date;
                    if (b.status != Status.Planned) throw new ApiError("\"" + b.title + "\" cannot be moved: it is " + b.status + ".");
                    if (b.startedAt != null && to != b.date) throw new ApiError("\"" + b.title + "\" has started, so it cannot go to another day. Carry it over, then plan it again with \"from\".");
                    if (string.CompareOrdinal(to, Clock.Today) < 0) throw new ApiError(to + " is in the past.");
                    e.D.blocks.Remove(b);
                    string was = Engine.When(b);
                    b.date = to;
                    places.Add(new Place { b = b, was = was, start = TimeOf(m, "start"), old = true });
                    if (!dates.Contains(to)) dates.Add(to);
                });
            foreach (object o in List(a, "add")) Try(errors, delegate
                {
                    var m = AsMap(o, "add");
                    string on = Date(m, "date") ?? date;
                    if (string.CompareOrdinal(on, Clock.Today) < 0) throw new ApiError(on + " is in the past.");
                    places.Add(Read(e, m, on));
                    if (!dates.Contains(on)) dates.Add(on);
                });

            // Calendar events first, then blocks with a start time, then the rest in the order given.
            foreach (var p in places.OrderBy(x => x.b.kind == Kind.Event ? 0 : x.start >= 0 ? 1 : 2)) Try(errors, delegate { Put(e, p); });
            if (errors.Count > 0) throw new ApiError(NoGo + string.Join(" ", errors.Distinct()));
            foreach (var p in places.Where(x => x.from != null))
                if (p.from.status == Status.Inbox) e.Remove(p.from); else p.from.placed = true;
            foreach (var p in places.Where(x => x.old)) e.Record("moved", p.b, p.was, Engine.When(p.b));
            e.Bump();
            dates.Sort(StringComparer.Ordinal);
            return dates;
        }

        class Place { public Block b, from; public string was; public int start; public bool old; }

        static void Try(List<string> errors, Action act) { try { act(); } catch (ApiError x) { errors.Add(x.Message); } }

        static Place Read(Engine e, Map m, string date)
        {
            var b = new Block { date = date, note = Str(m, "note", 1000), link = Str(m, "link", 2000) };
            if (!string.IsNullOrEmpty(b.link) && !Links.Ok(b.link)) throw new ApiError("\"" + b.link + "\" is not a web address.");
            var p = new Place { b = b, start = TimeOf(m, "start") };
            string id = Str(m, "from", 64);
            if (id != null)
            {
                p.from = Known(e, id);
                if (p.from.status != Status.Inbox && (p.from.status != Status.Carried || p.from.placed)) throw new ApiError("\"" + p.from.title + "\" is not in the inbox.");
                b.note = b.note ?? p.from.note; b.link = b.link ?? p.from.link;
            }
            b.title = Str(m, "title", 120) ?? (p.from == null ? null : p.from.title);
            string kind = Str(m, "kind", 20) ?? "task";
            b.kind = kind == "task" ? Kind.Focus : kind;
            if (b.kind == Kind.Buffer) throw new ApiError("Focus no longer plans buffer blocks. Leave it out: time saved comes from finishing tasks under their estimate.");
            if (!new[] { Kind.Focus, Kind.Reactive, Kind.Rest, Kind.Event }.Contains(b.kind)) throw new ApiError("\"" + kind + "\" is not a kind of block.");
            if (b.title == null) b.title = b.kind == Kind.Rest ? "Lunch" : null;
            if (b.title == null) throw new ApiError("Every block needs a title.");
            string what = "\"" + b.title + "\": ";

            if (b.IsFocus())
            {
                var old = p.from != null && p.from.status == Status.Carried ? p.from : null;
                if (old != null)
                {
                    // A carried-over task keeps its first estimate and its recorded time.
                    b.type = old.type; b.sessions = old.sessions; b.work = old.work; b.rest = old.rest; b.lowConfidence = old.lowConfidence; b.correction = old.correction;
                    b.taskId = old.taskId; b.estimatedAt = old.estimatedAt; b.doneBefore = old.doneBefore + old.doneSessions; b.priorSec = old.priorSec + old.focusSec;
                }
                else
                {
                    b.type = TypeOf(Str(m, "type", 40) ?? (p.from == null ? null : p.from.type), what);
                    b.sessions = Int(m, "sessions", 0);
                    SetInterval(b, Str(m, "interval", 10) ?? "25/5", what);
                    b.lowConfidence = Flag(m, "low_confidence");
                    double c;
                    if (Flag(m, "corrected") && e.D.corrections.TryGetValue(b.type, out c)) b.correction = c;
                    CheckEstimate(b, what);
                }
                b.len = Planner.BlockLength(b.SessionsHere(), b.work, b.rest);
            }
            else
            {
                b.len = Int(m, "minutes", b.kind == Kind.Reactive ? 30 : b.kind == Kind.Rest ? 45 : 0);
                if (b.len < 5 || b.len > 720) throw new ApiError(what + "give \"minutes\" between 5 and 720.");
                if (b.kind == Kind.Event)
                {
                    b.source = Str(m, "event_id", 200);
                    if (p.start < 0) throw new ApiError(what + "a calendar event needs its start time.");
                    // Sending an event again updates it.
                    var same = b.source == null ? null : e.D.blocks.FirstOrDefault(x => x.kind == Kind.Event && x.source == b.source);
                    if (same != null) e.D.blocks.Remove(same);
                }
            }
            return p;
        }

        static void CheckEstimate(Block b, string what)
        {
            if (b.sessions < 1) throw new ApiError(what + "a task needs an estimate in sessions.");
            if (b.sessions > Planner.MaxSessions) throw new ApiError(what + "more than " + Planner.MaxSessions + " sessions. Split the task.");
            if (b.sessions > Planner.SplitAbove && !b.lowConfidence) throw new ApiError(what + "more than " + Planner.SplitAbove + " sessions. Split it, or mark it low_confidence.");
        }

        static void SetInterval(Block b, string s, string what)
        {
            var i = Planner.Intervals.FirstOrDefault(x => x[0] + "/" + x[1] == s);
            if (i == null) throw new ApiError(what + "the interval must be 25/5, 50/10 or 90/15.");
            b.work = i[0]; b.rest = i[1];
        }

        static string TypeOf(string t, string what)
        {
            string known = t == null ? null : Planner.Types.FirstOrDefault(x => string.Equals(x, t, StringComparison.OrdinalIgnoreCase));
            if (known == null) throw new ApiError(what + "the type must be one of: " + string.Join(", ", Planner.Types) + ".");
            return known;
        }

        static void Put(Engine e, Place p)
        {
            var b = p.b;
            string what = "\"" + b.title + "\" ";
            bool ev = b.kind == Kind.Event;
            int at = p.start >= 0 ? p.start : Planner.NextSlot(e.D, b.date, b.len, Clock.Now, null);
            if (at + b.len > 1440) throw new ApiError(what + "runs past midnight.");
            if (!ev && b.date == Clock.Today && at < Clock.Now.TimeOfDay.TotalMinutes - 5) throw new ApiError(what + "at " + Fmt.Time(at) + " is in the past.");
            var clash = Planner.Day(e.D, b.date).FirstOrDefault(x => !x.Hidden() && at < x.End() && x.start < at + b.len && !(ev && x.kind == Kind.Event));
            // A meeting that overlaps finished work is history, not a conflict.
            if (clash != null && !(ev && !clash.Open())) throw new ApiError(what + Fmt.Time(at) + "-" + Fmt.Time(at + b.len) + " overlaps \"" + clash.title + "\" " + Fmt.Time(clash.start) + "-" + Fmt.Time(clash.End()) + ".");
            if (p.old) { b.start = at; e.D.blocks.Add(b); } else e.Add(b, at);
        }

        static IEnumerable<string> Warnings(Engine e, string date)
        {
            var all = Planner.Day(e.D, date).Where(b => !b.Hidden()).ToList();
            var open = all.Where(b => b.Open()).ToList();
            string on = date == Clock.Today ? "Today" : Clock.Parse(date).ToString("dddd", CultureInfo.InvariantCulture);
            if (open.Count == 0) yield break;
            var work = open.Where(b => b.kind != Kind.Event).ToList();
            int finish = Planner.Finish(e.D, date), end = work.Count == 0 ? 0 : work.Max(b => b.End());
            if (finish >= 0 && end > finish) yield return on + " ends at " + Fmt.Time(end) + ", after the user's finish time of " + Fmt.Time(finish) + ". Unless the user asked for that, propose moving a task to another day; do not shorten breaks.";
            else if (finish < 0 && work.Count > 0 && !e.D.ends.ContainsKey(date)) yield return on + " has no finish time. Ask the user until when, and set it with set_finish_time.";
            if (!all.Any(b => b.kind == Kind.Reactive)) yield return on + " has no block for reactive work (email, messages, calls).";
            var events = all.Where(b => b.kind == Kind.Event).ToList();
            for (int i = 1; i < events.Count; i++)
                if (events[i].start < events[i - 1].End()) yield return "\"" + events[i].title + "\" overlaps \"" + events[i - 1].title + "\" in the calendar.";
        }

        static object Inbox(Engine e, Map a)
        {
            var items = List(a, "items").Select(o => AsMap(o, "items")).Select(m => new Block
            {
                kind = Kind.Focus, status = Status.Inbox, date = Clock.Today, title = Need(m, "title", 120), type = m.ContainsKey("type") ? TypeOf(Str(m, "type", 40), "") : null,
                note = Str(m, "note", 1000), link = Str(m, "link", 2000)
            }).ToList();
            if (items.Count == 0) throw new ApiError("Give at least one item.");
            var bad = items.FirstOrDefault(b => !string.IsNullOrEmpty(b.link) && !Links.Ok(b.link));
            if (bad != null) throw new ApiError(NoGo + "\"" + bad.link + "\" is not a web address.");
            foreach (var b in items) e.Add(b, 0);
            return new Map { { "inbox", Planner.Inbox(e.D, Clock.Today).Select(b => Item(e, b)).ToList() } };
        }

        static object Update(Engine e, Map a)
        {
            var b = Known(e, Need(a, "id", 64));
            string what = "\"" + b.title + "\" ";
            bool estimate = a.ContainsKey("sessions") || a.ContainsKey("interval") || a.ContainsKey("type") || a.ContainsKey("minutes") || a.ContainsKey("low_confidence");
            string link = Str(a, "link", 2000), outcome = Str(a, "outcome", 20), title = Str(a, "title", 120), reason = Str(a, "reason", 20);
            if (reason != null && !Why.Over.Concat(Why.Under).Contains(reason)) throw new ApiError(NoGo + "The reason must be one of: " + string.Join(", ", Why.Over.Concat(Why.Under)) + ".");
            if (reason != null && (!b.IsFocus() || (b.status != Status.Finished && outcome != "finished"))) throw new ApiError(NoGo + what + "is not a finished task, so there is no reason to record.");
            if (!string.IsNullOrEmpty(link) && !Links.Ok(link)) throw new ApiError(NoGo + "\"" + link + "\" is not a web address.");
            if (outcome != null && !new[] { "finished", "carried_over", "abandoned" }.Contains(outcome)) throw new ApiError(NoGo + "The outcome must be finished, carried_over or abandoned.");
            if (outcome != null && !b.IsTask()) throw new ApiError(NoGo + what + "is not a task.");
            if (outcome == "abandoned" && b.status == Status.Inbox) { e.Remove(b); return new Map { { "dropped", b.title } }; }
            if (outcome != null && !b.Open() && !(outcome == "abandoned" && b.status == Status.Carried)) throw new ApiError(NoGo + what + "is already " + b.status + ".");
            if (outcome == "carried_over" && !b.IsFocus()) throw new ApiError(NoGo + what + "is reactive work, which is not carried over.");

            if (estimate)
            {
                if (!Engine.Editable(b)) throw new ApiError(NoGo + what + "has started or is dealt with, so its estimate is fixed. Accuracy is measured against the first estimate.");
                var t = new Block { title = b.title, type = b.type, sessions = Int(a, "sessions", b.sessions), work = b.work, rest = b.rest, len = Int(a, "minutes", b.len), lowConfidence = a.ContainsKey("low_confidence") ? Flag(a, "low_confidence") : b.lowConfidence };
                if (b.IsFocus())
                {
                    if (a.ContainsKey("type")) t.type = TypeOf(Str(a, "type", 40), what);
                    if (a.ContainsKey("interval")) SetInterval(t, Str(a, "interval", 10), what);
                    CheckEstimate(t, NoGo + what);
                    t.len = Planner.BlockLength(t.sessions, t.work, t.rest);
                }
                else if (t.len < 5 || t.len > 720) throw new ApiError(NoGo + "Give \"minutes\" between 5 and 720.");
                var clash = Planner.Day(e.D, b.date).FirstOrDefault(x => x.id != b.id && !x.Hidden() && b.start < x.End() && x.start < b.start + t.len);
                if (clash != null) throw new ApiError(NoGo + what + "would be " + Fmt.Dur(t.len) + " and overlap \"" + clash.title + "\" at " + Fmt.Time(clash.start) + ". Move that first.");
                e.Edit(b, b.kind, title ?? b.title, t.type, t.sessions, t.work, t.rest, t.len, t.lowConfidence);
            }
            else if (title != null) b.title = title;
            if (a.ContainsKey("note")) b.note = Str(a, "note", 1000);
            if (a.ContainsKey("link")) b.link = link;
            if (outcome == "finished") e.Finish(b);
            else if (outcome != null) e.Resolve(b, outcome == "abandoned" ? Status.Abandoned : Status.Carried);
            else e.Bump();
            if (reason != null) e.Explain(b, reason);
            return Item(e, b);
        }

        static object Session(Engine e, Map a)
        {
            string act = Need(a, "action", 10), id = Str(a, "id", 64);
            if (act == "start")
            {
                var b = id == null ? Planner.Next(e.D, Clock.Today, null, true) : Known(e, id);
                if (b == null) throw new ApiError("There is no task to start.");
                if (b.date != Clock.Today || !b.Open() || !b.IsFocus()) throw new ApiError("\"" + b.title + "\" cannot start: only an open focus task planned for today can.");
                e.Start(b);
            }
            else if (act == "pause" || act == "resume")
            {
                bool stop = act == "pause";
                if (stop && e.R.phase == "idle" && Planner.Unfinished(e.D, Clock.Today).Count == 0) throw new ApiError("There is nothing to pause.");
                // In a break, the pause comes after it.
                if (stop != (e.R.phase == "break" ? e.R.hold : e.AnyPause)) e.Toggle();
            }
            else throw new ApiError("The action must be start, pause or resume.");
            return Now(e);
        }

        static object SetSites(Engine e, Map a)
        {
            if (!a.ContainsKey("sites")) throw new ApiError("\"sites\" is missing.");
            var sites = List(a, "sites").Select(o => new KeyValuePair<object, string>(o, SiteWatch.Host(o as string))).ToList();
            foreach (var s in sites) if (s.Value == null) throw new ApiError(NoGo + "\"" + s.Key + "\" is not a site, such as x.com.");
            e.SetSites(sites.Select(s => s.Value));
            return new Map { { "time_wasting_sites", e.D.sites } };
        }

        static object EndDay(Engine e, Map a)
        {
            var said = new Dictionary<string, string>();
            foreach (string way in new[] { Status.Finished, Status.Abandoned })
                foreach (object o in List(a, way))
                {
                    var b = Known(e, o as string);
                    if (b.date != Clock.Today || !b.Open() || !b.IsTask()) throw new ApiError(NoGo + "\"" + b.title + "\" is not an unfinished task of today.");
                    if (way == Status.Abandoned && !b.IsFocus()) throw new ApiError(NoGo + "\"" + b.title + "\" is reactive work, which is not carried over anyway.");
                    said[b.id] = way;
                }
            if (e.R.phase == "idle" && Planner.Unfinished(e.D, Clock.Today).Count == 0) throw new ApiError(NoGo + "No task of today is unfinished.");
            e.EndDay(said);
            return new Map { { "day", DayOf(e, Clock.Today) }, { "carried_over", Planner.Tasks(e.D, Clock.Today).Where(b => b.status == Status.Carried).Select(b => b.title).ToList() } };
        }

        static object SetFinish(Engine e, Map a)
        {
            var dates = new List<string>();
            foreach (object o in List(a, "dates")) dates.Add(Date(new Map { { "dates", o } }, "dates"));
            if (dates.Count == 0) dates.Add(Clock.Today);
            string time = Need(a, "time", 10);
            int at = time == "none" ? 0 : TimeOf(a, "time");
            if (dates.Any(d => d == null || string.CompareOrdinal(d, Clock.Today) < 0)) throw new ApiError(NoGo + "Give dates from today on.");
            if (time != "none" && at < 15) throw new ApiError(NoGo + "The finish time must be between 0:15 and 23:59.");
            if (at > 0 && dates.Contains(Clock.Today) && at <= Clock.Now.TimeOfDay.TotalMinutes) throw new ApiError(NoGo + Fmt.Time(at) + " has already passed today.");
            foreach (string d in dates) e.SetFinish(d, at);
            return new Map { { "days", dates.Select(d => DayOf(e, d)).ToList() }, { "warnings", dates.SelectMany(d => Warnings(e, d)).ToList() } };
        }

        static object Correction(Engine e, Map a)
        {
            string type = TypeOf(Need(a, "type", 40), "");
            double f = a.ContainsKey("factor") && a["factor"] != null ? Convert.ToDouble(a["factor"], CultureInfo.InvariantCulture) : 0;
            if (f != 0 && !(f >= 0.3 && f <= 3)) throw new ApiError("The factor must be between 0.3 and 3, or left out to remove the correction.");
            e.Correct(type, f);
            return Estimating(e, type);
        }

        // ---- Arguments ----

        static Block Known(Engine e, string id)
        {
            var b = e.Find(id);
            if (b == null) throw new ApiError("There is no block with id \"" + id + "\". Read the plan again.");
            return b;
        }

        static string Str(Map m, string key, int max)
        {
            object o;
            if (!m.TryGetValue(key, out o) || o == null) return null;
            string s = Convert.ToString(o, CultureInfo.InvariantCulture).Trim();
            if (max <= 200) s = new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            if (s.Length > max) throw new ApiError("\"" + key + "\" is longer than " + max + " characters.");
            return s == "" ? null : s;
        }

        static string Need(Map m, string key, int max)
        {
            string s = Str(m, key, max);
            if (s == null) throw new ApiError("\"" + key + "\" is missing.");
            return s;
        }

        static int Int(Map m, string key, int fallback)
        {
            object o;
            if (!m.TryGetValue(key, out o) || o == null) return fallback;
            int n;
            if (!int.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) throw new ApiError("\"" + key + "\" must be a whole number.");
            return n;
        }

        static bool Flag(Map m, string key) { object o; return m.TryGetValue(key, out o) && o is bool && (bool)o; }

        static string Date(Map m, string key)
        {
            string s = Str(m, key, 20);
            if (s == null) return null;
            DateTime d;
            if (s.ToLowerInvariant() == "today") return Clock.Today;
            if (s.ToLowerInvariant() == "tomorrow") return Clock.Day(Clock.Now.AddDays(1));
            if (!DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) throw new ApiError("\"" + s + "\" is not a date like 2026-12-31.");
            return s;
        }

        static int TimeOf(Map m, string key)
        {
            string s = Str(m, key, 10);
            if (s == null) return -1;
            TimeSpan t;
            if (!TimeSpan.TryParseExact(s, new[] { "h\\:mm", "hh\\:mm" }, CultureInfo.InvariantCulture, out t)) throw new ApiError("\"" + s + "\" is not a time like 9:30 or 14:00.");
            return (int)t.TotalMinutes;
        }

        static IEnumerable<object> List(Map m, string key)
        {
            object o;
            if (!m.TryGetValue(key, out o) || o == null) return new object[0];
            var l = o as object[];
            if (l == null) throw new ApiError("\"" + key + "\" must be a list.");
            return l;
        }

        static Map AsMap(object o, string key)
        {
            var m = o as Map;
            if (m == null) throw new ApiError("Each item in \"" + key + "\" must be an object.");
            return m;
        }
    }
}
