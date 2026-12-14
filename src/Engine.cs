using System;
using System.Collections.Generic;
using System.Linq;

namespace FocusPlanner
{
    /// <summary>Runs sessions and breaks, and changes the plan. Every change goes through here.</summary>
    public class Engine
    {
        public readonly Data D;
        readonly Store store;
        DateTime last, lastSave;
        public int Version;
        public event Action Changed;
        public event Action PhaseEnded;

        public Engine(Data d, Store store)
        {
            D = d; this.store = store;
            DateTime now = Clock.Now;
            lastSave = now;
            last = R.savedAt != null ? Clock.Parse(R.savedAt) : now;
            if (last > now) last = now;
            if (R.phase != "idle" && last.Date != now.Date) StopRun();
            RollDay(now);
            Tick();               // A session that was running when the app closed comes back paused.
        }

        public Run R { get { return D.run; } }
        public Block Find(string id) { return id == null ? null : D.blocks.FirstOrDefault(b => b.id == id); }
        public Block Current { get { return R.phase == "idle" ? null : Find(R.blockId); } }
        public bool OnTask { get { var b = Current; return b != null && R.mode == "task" && b.status == Status.Active; } }
        /// <summary>The session is paused.</summary>
        public bool Paused { get { return R.phase == "focus" && !R.running; } }
        /// <summary>Paused between tasks, with no session to stop.</summary>
        public bool PausedIdle { get { return R.phase == "idle" && IsOpen(D.pauses); } }
        public bool AnyPause { get { return Paused || PausedIdle; } }
        /// <summary>How long the pause has lasted so far, in seconds.</summary>
        public double PausedFor
        {
            get
            {
                var list = OnTask ? Current.pauses : D.pauses;
                return IsOpen(list) ? Math.Max(0, (Clock.Now - Clock.Parse(list[list.Count - 1].start)).TotalSeconds) : 0;
            }
        }
        /// <summary>When the running timer ends, to the second. Counted from the last tick, so the shown time holds still between ticks.</summary>
        public DateTime PhaseEnd
        {
            get
            {
                var end = (R.running || R.phase == "break" ? last : Clock.Now).AddSeconds(R.remaining);
                return new DateTime((end.Ticks + TimeSpan.TicksPerSecond / 2) / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond);
            }
        }

        /// <summary>The current task went past its estimate.</summary>
        public bool PastEstimate
        {
            get
            {
                if (R.phase != "focus" || !OnTask) return false;
                var b = Current;
                return (!R.pulled && R.session > b.sessions) || b.ActualMin() > b.EstimateMin() + 0.02;
            }
        }

        /// <summary>The one quiet prompt, until it is answered.</summary>
        public bool AskOver { get { return PastEstimate && R.overAck != R.blockId; } }

        // ---- Time ----

        public void Tick()
        {
            DateTime now = Clock.Now, from = last;
            double d = (now - last).TotalSeconds;
            last = now;
            if (R.phase == "idle" || Paused) RollDay(now);
            // With nothing left to do, there is nothing to pause.
            if (PausedIdle && Planner.AllResolved(D, Clock.Day(now))) { CloseLast(D.pauses, now); Bump(); }
            if (d > 0 && R.phase == "focus" && R.running)
            {
                if (d > 60) PauseAt(from);            // The computer slept or the app was closed: not focus time.
                else
                {
                    if (OnTask) Current.focusSec += Math.Min(d, R.remaining);
                    R.remaining -= d;
                    if (R.remaining <= 0) EndSession(now);
                    else if ((now - lastSave).TotalSeconds >= 15) Save();
                }
            }
            else if (d > 0 && R.phase == "break")
            {
                R.remaining -= d;
                if (R.remaining <= 0) EndBreak(now, d > 60);
            }
            if (Changed != null) Changed();
        }

        /// <summary>The time-wasting site that the user is on now, or null.</summary>
        public string Site { get; private set; }
        DateTime wasting;

        /// <summary>Called all the time with the site in front: the time between two calls on the same site is wasted.</summary>
        public void Waste(string site)
        {
            DateTime now = Clock.Now;
            double d = (now - wasting).TotalSeconds;
            wasting = now;
            bool turned = site != Site;
            if (site != null && !turned && d > 0 && d <= 5)   // Longer: the computer slept.
            {
                Dictionary<string, double> day;
                if (!D.wasted.TryGetValue(Clock.Today, out day)) D.wasted[Clock.Today] = day = new Dictionary<string, double>();
                double was;
                day.TryGetValue(site, out was);
                day[site] = was + d;
            }
            Site = site;
            if (turned || (site != null && (now - lastSave).TotalSeconds >= 15)) Save();
        }

        public void SetSites(IEnumerable<string> sites) { D.sites = sites.Distinct().ToList(); Bump(); }

        void EndSession(DateTime now)
        {
            Undo = null;
            bool onTask = OnTask;
            if (onTask && !R.pulled) Current.doneSessions++;
            R.streak++;
            int rest = R.rest + (R.work == 25 && R.streak % 4 == 0 ? Planner.LongBreakExtra : 0);
            if (onTask) Current.breaks.Add(new TimeSpanRecord { start = Clock.Stamp(now) });
            else { R.blockId = null; R.mode = "task"; }
            R.phase = "break"; R.running = true; R.pulled = false;
            R.total = R.remaining = rest * 60;
            Bump();
            Ring();
        }

        void EndBreak(DateTime now, bool away)
        {
            Undo = null;
            var b = Find(R.blockId);
            bool hold = R.hold;
            R.hold = false;
            if (b != null && R.mode == "task" && b.status == Status.Active)
            {
                CloseLast(b.breaks, now);
                BeginSession(b);
                if (away || hold) PauseAt(now);
            }
            else
            {
                SetIdle();
                if (hold) PauseAt(now);
            }
            Bump();
            Ring();
        }

        void BeginSession(Block b)
        {
            R.phase = "focus"; R.mode = "task"; R.pulled = false; R.running = true;
            R.blockId = b.id; R.work = b.work; R.rest = b.rest;
            R.session = b.doneBefore + b.doneSessions + 1;
            R.total = R.remaining = b.work * 60;
        }

        void SetIdle()
        {
            R.phase = "idle"; R.mode = "task"; R.blockId = null;
            R.running = R.pulled = R.hold = false; R.remaining = R.total = 0;
        }

        void StopRun()
        {
            var b = Find(R.blockId);
            if (b != null)
            {
                EndPause(b.pauses, last); CloseLast(b.breaks, last);
                if (b.status == Status.Active) b.status = Status.Planned;
            }
            EndPause(D.pauses, last);
            SetIdle();
        }

        /// <summary>The day ends during a pause: the pause lasts until the finish time at the most. If nobody came back by midnight and there is no finish time, the work had simply ended.</summary>
        void EndPause(List<TimeSpanRecord> list, DateTime now)
        {
            if (!IsOpen(list)) return;
            var p = list[list.Count - 1];
            DateTime start = Clock.Parse(p.start), end = now;
            int finish = Planner.Wanted(D, Clock.Day(start));
            if (finish >= 0 && start.Date.AddMinutes(finish) < end) end = start.Date.AddMinutes(finish);
            else if (finish < 0 && end.Date > start.Date) end = start;
            if (end > start) p.end = Clock.Stamp(end); else list.RemoveAt(list.Count - 1);
        }

        /// <summary>At the end of a day, unfinished tasks go to the inbox. They are not rescheduled.</summary>
        void RollDay(DateTime now)
        {
            string today = Clock.Day(now);
            bool any = IsOpen(D.pauses) && string.CompareOrdinal(D.pauses[D.pauses.Count - 1].start.Substring(0, 10), today) < 0;
            if (any) EndPause(D.pauses, now);
            foreach (var b in D.blocks)
            {
                if (!b.Open() || !b.IsTask() || string.CompareOrdinal(b.date, today) >= 0) continue;
                if (b.id == R.blockId) StopRun();
                b.status = b.IsFocus() ? Status.Carried : Status.Lapsed;
                any = true;
            }
            if (any) Bump();
        }

        // ---- The current session ----

        public void Start(Block b)
        {
            if (b == null || !b.IsFocus() || !b.Open()) return;
            Undo = null;
            Tick();                                   // Settle time that passed unseen, such as sleep, first.
            if (OnTask && R.blockId == b.id) { if (Paused) Toggle(); return; }
            DateTime now = Clock.Now;
            CloseLast(D.pauses, now);
            R.hold = false;
            var old = Current;
            if (old != null && old.status == Status.Active) { CloseLast(old.pauses, now); CloseLast(old.breaks, now); old.status = Status.Planned; }
            // The plan follows what happens: the block moves to now, if that time is free.
            int at = (int)(now.TimeOfDay.TotalMinutes / 5) * 5;
            if (b.startedAt == null) b.plannedStart = b.start;
            if (b.startedAt == null && b.date == Clock.Day(now) && (at < b.start || at >= b.End()) && Planner.IsFree(D, b.date, at, b.len, b.id)) b.start = at;
            if (b.startedAt == null) b.startedAt = Clock.Stamp(now);
            b.status = Status.Active;
            if (R.phase == "idle") { R.streak = 0; BeginSession(b); }
            else
            {
                // A running session is never reset, and a break is never skipped.
                R.blockId = b.id; R.mode = "task";
                if (R.phase == "focus") { R.pulled = true; R.running = true; }
            }
            Bump();
        }

        /// <summary>Pauses, or resumes. A break always runs to its end: the pause then comes after it.</summary>
        public void Toggle()
        {
            if (R.phase == "break") { R.hold = !R.hold; Bump(); return; }
            if (!AnyPause) { PauseAt(Clock.Now); return; }
            if (Paused) R.running = true;
            if (Current != null) CloseLast(Current.pauses, Clock.Now);
            CloseLast(D.pauses, Clock.Now);
            Bump();
        }

        void PauseAt(DateTime when)
        {
            R.running = false;
            (OnTask ? Current.pauses : D.pauses).Add(new TimeSpanRecord { start = Clock.Stamp(when) });
            Bump();
        }

        /// <summary>Finishes a task. The session keeps running; the break stays at its normal time.</summary>
        public void Finish(Block b)
        {
            if (b == null || !b.Open()) return;
            Mark(b, "Finished");
            DateTime now = Clock.Now;
            b.status = Status.Finished; b.endedAt = Clock.Stamp(now);
            CloseLast(b.pauses, now); CloseLast(b.breaks, now);
            int at = Planner.Ceil5(now.TimeOfDay.TotalMinutes);
            if (b.date == Clock.Day(now) && b.startedAt != null && at > b.start && at < b.End()) b.len = Math.Min(b.len, Math.Max(20, at - b.start));
            if (b.id == R.blockId)
            {
                if (R.phase == "focus") { R.mode = "finished"; R.running = true; }
                else { R.blockId = null; R.mode = "task"; }
            }
            Bump();
        }

        public void Review() { if (R.phase == "focus" && R.mode == "finished") { R.mode = "review"; Bump(); } }
        /// <summary>Why a task took much more or less time than estimated. "" when the user would rather not say.</summary>
        public void Explain(Block b, string reason) { if (b != null && b.status == Status.Finished) { b.reason = reason; Bump(); } }

        /// <summary>Keeps what the plan itself would forget, for reviews.</summary>
        public void Record(string what, Block b, string from, string to)
        {
            if (from != to) D.log.Add(new Change { at = Clock.Stamp(Clock.Now), what = what, id = b.id, title = b.title, from = from, to = to });
        }

        public static string When(Block b) { return b.date + " " + Fmt.Time(b.start); }

        public void AnswerOver() { R.overAck = R.blockId; Bump(); }

        // ---- The plan ----

        /// <summary>When the user wants to stop on a day (0: no set time). The same weekday starts from it next time.</summary>
        public void SetFinish(string date, int minutes)
        {
            string day = Clock.Parse(date).DayOfWeek.ToString();
            D.ends[date] = minutes;
            if (minutes > 0) D.usualEnds[day] = minutes; else D.usualEnds.Remove(day);
            Bump();
        }

        /// <summary>Adds a block at a start time, or in the first free slot (-1).</summary>
        public Block Add(Block b, int start)
        {
            b.id = Guid.NewGuid().ToString("N");
            b.taskId = b.taskId ?? b.id;
            b.status = b.status ?? Status.Planned;
            b.estimatedAt = b.estimatedAt ?? Clock.Stamp(Clock.Now);
            if (b.IsFocus() && b.status == Status.Planned) b.len = Planner.BlockLength(b.SessionsHere(), b.work, b.rest);
            b.start = start >= 0 ? start : Planner.NextSlot(D, b.date, b.len, Clock.Now, null);
            D.blocks.Add(b);
            Bump();
            return b;
        }

        /// <summary>Changes a task. Once it has started, its estimate is fixed and only the name can change.</summary>
        public void Edit(Block b, string kind, string title, string type, int sessions, int work, int rest, int len, bool lowConfidence)
        {
            b.title = title;
            if (Editable(b))
            {
                if (kind == Kind.Focus && b.kind == Kind.Focus) Record("estimate", b, b.EstimateMin() + " min", sessions * work + " min");
                b.kind = kind; b.type = type; b.sessions = sessions; b.work = work; b.rest = rest; b.lowConfidence = lowConfidence;
                b.len = kind == Kind.Focus ? Planner.BlockLength(sessions, work, rest) : len;
                b.estimatedAt = Clock.Stamp(Clock.Now);
                if (!Planner.IsFree(D, b.date, b.start, b.len, b.id)) b.start = Planner.NextSlot(D, b.date, b.len, Clock.Now, b.id);
            }
            Bump();
        }

        public static bool Editable(Block b) { return b.startedAt == null && b.priorSec == 0 && b.status == Status.Planned; }

        public void Move(Block b, int start) { Move(b, b.date, start); }

        public void Move(Block b, string date, int start)
        {
            int at = Landing(b, date, start);
            string was = When(b);
            if (at >= 0) { b.date = date; b.start = at; Record("moved", b, was, When(b)); }
            Bump();
        }

        public int Landing(Block b, int start) { return Landing(b, b.date, start); }

        /// <summary>Where a block would land if it were moved to a day and a time: the nearest free slot, and never in the past. -1: it cannot go to that day.</summary>
        public int Landing(Block b, string date, int start)
        {
            if (date != b.date && (b.startedAt != null || string.CompareOrdinal(date, Clock.Today) < 0)) return -1;
            bool today = date == Clock.Today;
            int now = Planner.Ceil5(Clock.Now.TimeOfDay.TotalMinutes), want = (int)Math.Round(start / 5.0) * 5;
            int at = Planner.NearestSlot(D, date, today ? Math.Max(want, now) : want, b.len, b.id);
            return today && at < now ? Planner.NextSlot(D, date, b.len, Clock.Now, b.id) : at;
        }

        // ---- Second thoughts ----

        public class Step { public string says, run; public List<string> blocks; public bool day; public DateTime until; }

        /// <summary>The last change that can be taken back, for a few seconds.</summary>
        public Step Undo;
        public bool CanUndo { get { return Undo != null && Clock.Now < Undo.until; } }

        void Mark(Block b, string verb)
        {
            if (Batch) return;
            Undo = Before(verb + " \u201c" + b.title + "\u201d", new[] { b });
        }

        /// <summary>The blocks and the session as they are now, to come back to.</summary>
        Step Before(string says, IEnumerable<Block> blocks)
        {
            return new Step { says = says, until = Clock.Now.AddSeconds(8), blocks = blocks.Select(b => Store.Json().Serialize(b)).ToList(), run = Store.Json().Serialize(R) };
        }

        public void TakeBack()
        {
            var u = Undo;
            if (!CanUndo) return;
            Undo = null;
            var run = Store.Json().Deserialize<Run>(u.run);
            Block on = null;
            foreach (string s in u.blocks)
            {
                var was = Store.Json().Deserialize<Block>(s);
                int i = D.blocks.FindIndex(b => b.id == was.id);
                if (i >= 0) D.blocks[i] = was;
                else { D.blocks.Add(was); int last = D.log.FindLastIndex(x => x.id == was.id && x.what == "removed"); if (last >= 0) D.log.RemoveAt(last); }
                if (was.Open() && !Planner.IsFree(D, was.date, was.start, was.len, was.id)) was.start = Planner.NextSlot(D, was.date, was.len, Clock.Now, was.id);
                if (run.blockId == was.id) on = was;
            }
            if (on != null || u.day)
            {
                // The session goes on from where it is now; one that was stopped comes back as it was.
                if (R.phase == run.phase) { R.blockId = run.blockId; R.mode = run.mode; R.pulled = run.pulled; R.running = run.running; }
                else if (R.phase == "idle") { CloseLast(D.pauses, Clock.Now); D.run = run; }
                else if (on != null && on.status == Status.Active) on.status = Status.Planned;
            }
            Bump();
        }

        /// <summary>Opens a finished task again.</summary>
        public void Reopen(Block b)
        {
            if (b == null || b.status != Status.Finished || !b.IsTask()) return;
            b.status = Status.Planned; b.endedAt = null; b.reason = null;
            Record("reopened", b, When(b), null);
            if (b.IsFocus())
            {
                int len = Planner.BlockLength(b.SessionsHere(), b.work, b.rest);
                if (Planner.IsFree(D, b.date, b.start, len, b.id)) b.len = len;
            }
            if (b.id == R.blockId && R.phase == "focus") { R.mode = "task"; b.status = Status.Active; }
            Undo = null;
            Bump();
        }

        public void Resolve(Block b, string status)
        {
            if (b == null) return;
            Mark(b, status == Status.Carried ? "Carried over" : "Abandoned");
            if (b.id == R.blockId && R.phase != "idle")
            {
                CloseLast(b.pauses, Clock.Now); CloseLast(b.breaks, Clock.Now);
                if (R.phase == "focus") SetIdle(); else { R.blockId = null; R.mode = "task"; }
            }
            b.status = status; b.endedAt = Clock.Stamp(Clock.Now);
            Bump();
        }

        /// <summary>Plans a carried-over task again, today unless a date is given. Its estimate and recorded focus time stay with it.</summary>
        public Block Replan(Block old, string date, int start)
        {
            old.placed = true;
            return Add(new Block
            {
                kind = Kind.Focus, title = old.title, type = old.type, sessions = old.sessions, work = old.work, rest = old.rest, date = date ?? Clock.Today,
                lowConfidence = old.lowConfidence, correction = old.correction, taskId = old.taskId, estimatedAt = old.estimatedAt, note = old.note, link = old.link,
                doneBefore = old.doneBefore + old.doneSessions, priorSec = old.priorSec + old.focusSec
            }, start);
        }

        /// <summary>Saves a correction to the estimates of one type of work. 0 removes it.</summary>
        public void Correct(string type, double ratio)
        {
            if (ratio > 0) D.corrections[type] = ratio; else D.corrections.Remove(type);
            Bump();
        }

        public void Remove(Block b) { if (b != null && b.startedAt == null && b.id != R.blockId) { Mark(b, "Removed"); if (b.status == Status.Planned) Record("removed", b, When(b), null); D.blocks.Remove(b); Bump(); } }

        public void EndDay() { EndDay(new Dictionary<string, string>()); }

        /// <summary>Stops for the day. Unfinished tasks are carried over, but for those that the user says were finished or abandoned.</summary>
        public void EndDay(IDictionary<string, string> said)
        {
            var open = Planner.Unfinished(D, Clock.Today);
            var was = Before("Ended the day", open);
            was.day = true;
            StopRun();
            Batch = true;
            foreach (var b in open)
            {
                string to;
                if (!said.TryGetValue(b.id, out to)) to = b.IsFocus() ? Status.Carried : Status.Lapsed;
                if (to == Status.Finished) Finish(b);
                else { b.status = to; b.endedAt = Clock.Stamp(Clock.Now); }
            }
            Batch = false;
            Undo = was;
            Bump();
        }

        static bool IsOpen(List<TimeSpanRecord> list) { return list.Count > 0 && list[list.Count - 1].end == null; }

        static void CloseLast(List<TimeSpanRecord> list, DateTime now)
        {
            if (IsOpen(list)) list[list.Count - 1].end = Clock.Stamp(now);
        }

        /// <summary>True while several changes are made as one: they are saved and shown once, at the end.</summary>
        public bool Batch;
        public void Bump() { if (Batch) return; Version++; Save(); if (Changed != null) Changed(); }
        void Ring() { if (PhaseEnded != null) PhaseEnded(); }
        public void Save() { lastSave = Clock.Now; R.savedAt = Clock.Stamp(lastSave); if (store != null) store.Save(D); }
    }
}
