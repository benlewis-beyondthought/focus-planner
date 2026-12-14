using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace FocusPlanner
{
    public static class Tests
    {
        static int passed, failed;
        static DateTime now;

        static void Eq(object want, object got, string what)
        {
            if (object.Equals(want, got)) { passed++; return; }
            failed++;
            Console.WriteLine("FAIL  " + what + ": expected " + want + ", got " + got);
        }

        static void Near(double want, double got, string what) { Eq(true, Math.Abs(want - got) < 0.05, what + " (" + want + " ~ " + got + ")"); }
        static void At(string s) { now = DateTime.Parse(s); }

        /// <summary>Lets time pass one second at a time, as the app does.</summary>
        static void Pass(Engine e, double seconds) { for (int i = 0; i < seconds; i++) { now = now.AddSeconds(1); e.Tick(); } }

        [STAThread]
        public static int Main(string[] args)
        {
            Clock.Source = () => now;
            Motion.Off = true;
            Estimates(); Scheduling(); Session(); EarlyFinish(); OverEstimate(); Away(); Days(); Pausing(); Ending(); Wasting(); SavedTime(); Patterns(); Files(); Model(); Claude(); Forgiving(); Moving(); Feel();
            try { Pictures(args.Length > 0 ? args[0] : "shots"); } catch (Exception ex) { failed++; Console.WriteLine("FAIL  pictures: " + ex); }
            Console.WriteLine(passed + " checks passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }

        static Engine New() { At("2026-12-10T09:00:00"); return new Engine(new Data(), null); }
        static Block Task(Engine e, string title, int sessions) { return e.Add(new Block { kind = Kind.Focus, title = title, type = "Writing", sessions = sessions, work = 25, rest = 5, date = Clock.Today }, -1); }

        static void Estimates()
        {
            Eq(30, Planner.BlockLength(1, 25, 5), "1 session = 30 min"); Eq(90, Planner.BlockLength(3, 25, 5), "3 sessions = 1h 30m, with no padding");
            Eq(135, Planner.BlockLength(4, 25, 5), "4 sessions = 2h 15m, with a long break");
            Eq(120, Planner.BlockLength(2, 50, 10), "2 x 50/10");
            Eq(0, Planner.LongBreaks(4, 50), "no long break for 50/10");
            Eq("1h 40m", Fmt.Dur(100), "dur"); Eq("2h", Fmt.Dur(120), "dur whole hours"); Eq("7h 0m", Fmt.DurFull(420), "full dur");
            Eq("5 min over", Fmt.Saved(-5), "below zero in words"); Eq("15 min", Fmt.Saved(15), "time saved"); Eq("0 min", Fmt.Saved(-0.2), "nothing yet"); Eq("2h 5m over", Fmt.Saved(-125), "long"); Eq("15 min saved", Fmt.SavedSays(15), "without a label"); Eq("5 min over", Fmt.SavedSays(-5), "or over");
            Eq("7–11 Dec", Fmt.WeekRange(new DateTime(2026, 12, 7), new DateTime(2026, 12, 11)), "week range");
        }

        static void Scheduling()
        {
            var e = New();
            var a = Task(e, "A", 1); var b = Task(e, "B", 1);
            Eq(540, a.start, "first task at 9:00"); Eq(570, b.start, "second task after the first");
            e.Move(b, 545); Eq(570, b.start, "a move never overlaps");
            e.Move(b, 720); Eq(720, b.start, "a free move lands where it was dropped");
            Eq(570, Task(e, "C", 2).start, "a new task takes the first gap");
            At("2026-12-10T14:02:00"); Eq(845, Task(e, "D", 1).start, "never in the past");
            e.Remove(a); Eq(3, Planner.Tasks(e.D, Clock.Today).Count, "remove");
        }

        static void Session()
        {
            var e = New();
            var a = Task(e, "A", 5);
            e.Start(a);
            Eq("focus", e.R.phase, "starts a session"); Eq(1500.0, e.R.remaining, "25 minutes");
            Pass(e, 600); e.Toggle(); Pass(e, 300);
            Eq(900.0, e.R.remaining, "a pause stops the clock"); Near(10, a.ActualMin(), "a pause is not focus time");
            e.Toggle(); Pass(e, 900);
            Eq("break", e.R.phase, "then a break"); Eq(300.0, e.R.remaining, "of 5 minutes"); Eq(1, a.doneSessions, "session counted");
            Near(25, a.ActualMin(), "25 min of focus"); Eq(1, a.pauses.Count, "pause recorded"); Eq(true, a.pauses[0].end != null, "pause closed");
            Pass(e, 300);
            Eq("focus", e.R.phase, "the next session starts"); Eq(2, e.R.session, "session 2"); Near(25, a.ActualMin(), "a break is not focus time");
            Eq(true, a.breaks[0].end != null, "break closed");
            for (int i = 0; i < 3; i++) { Pass(e, 1500); if (i < 2) Pass(e, 300); }
            Eq(4, a.doneSessions, "4 sessions"); Eq(1200.0, e.R.remaining, "long break after 4 sessions");
        }

        static void EarlyFinish()
        {
            var e = New();
            var a = Task(e, "A", 2); var b = Task(e, "B", 1);
            e.Start(a); Pass(e, 600); e.Finish(a);
            Eq("focus", e.R.phase, "the session keeps running"); Eq(900.0, e.R.remaining, "the timer is not reset");
            Near(40, a.SavedMin(), "saved time"); Near(0.2, a.Accuracy(), "accuracy");
            var m = IslandModel.From(e);
            Eq("finished", m.phase, "island: finished"); Eq("Finished · 40 min saved · accuracy 0.20", m.meta, "saved time comes with accuracy");
            Eq("The session keeps running. Break at 9:25 as planned.", m.note, "break at its normal time"); Eq(b.id, m.next.id, "offers the next task");
            e.Start(b); Eq(900.0, e.R.remaining, "next task joins the same session"); Eq("In the rest of this session", IslandModel.From(e).meta, "pulled in");
            Pass(e, 900);
            Eq("break", e.R.phase, "break at the normal time"); Eq(300.0, e.R.remaining, "and of normal length"); Near(15, b.ActualMin(), "time is measured per task"); Near(10, a.ActualMin(), "not per session");
            e.Start(b); Eq("break", e.R.phase, "a break cannot be skipped");
            Pass(e, 300); Eq("focus", e.R.phase, "then the task goes on"); Eq(1, e.R.session, "session 1 of the next task");
            e.Finish(b); Pass(e, 1500); Pass(e, 300);
            Eq("idle", e.R.phase, "nothing left"); Eq("day", IslandModel.From(e).phase, "day done when every task is finished");
        }

        static void OverEstimate()
        {
            var e = New();
            var a = Task(e, "A", 1);
            e.Start(a); Pass(e, 1500); Pass(e, 300);
            Eq("over", IslandModel.From(e).phase, "one prompt past the estimate"); Eq("Session 2 · estimate was 1", IslandModel.From(e).meta, "over meta");
            e.AnswerOver(); Eq("focus", IslandModel.From(e).phase, "answered"); Pass(e, 1500); Pass(e, 300);
            Eq("focus", IslandModel.From(e).phase, "asked once only");
            e.Finish(a); Near(-25, a.SavedMin(), "negative saved time is recorded"); Near(-25, Planner.Balance(e.D, Clock.Today), "and spends time saved");
        }

        static void Away()
        {
            var e = New();
            var a = Task(e, "A", 2);
            e.Start(a); Pass(e, 60); now = now.AddHours(2); e.Tick();
            Eq(true, e.Paused, "sleep pauses the session"); Near(1, a.ActualMin(), "sleep is not focus time");
            e.Toggle(); Pass(e, 1440);
            now = now.AddHours(1); e.Tick();
            Eq("focus", e.R.phase, "back after a long break"); Eq(true, e.Paused, "waits for the user");

            var copy = Store.Parse(Store.ToJson(e.D));
            copy.run.running = true; now = now.AddMinutes(30);
            var again = new Engine(copy, null);
            Eq(true, again.Paused, "a restart pauses the session"); Eq("A", again.Current.title, "and keeps the task");
        }

        static void Days()
        {
            var e = New();
            var a = Task(e, "A", 3); Task(e, "B", 1);
            e.Start(a); Pass(e, 1500); e.EndDay();
            Eq(Status.Carried, a.status, "end of day carries over"); Eq("idle", e.R.phase, "and stops"); Eq("2 tasks were carried over.", IslandModel.From(e).note, "and says so");
            Eq(0, Planner.Inbox(e.D, Clock.Today).Count, "not offered again the same day"); Eq(2, Planner.Inbox(e.D, "2026-12-11").Count, "but there when tomorrow is planned");
            At("2026-12-11T09:00:00");
            Eq(2, Planner.Inbox(e.D, Clock.Today).Count, "offered the next day"); Eq(0, Planner.Tasks(e.D, Clock.Today).Count, "but not rescheduled silently");
            var c = e.Replan(a, null, -1);
            Eq(1, Planner.Inbox(e.D, Clock.Today).Count, "planned again"); Eq(2, c.SessionsHere(), "with the sessions that are left"); Eq(a.taskId, c.taskId, "the same task");
            e.Start(c); Eq(2, e.R.session, "session 2 of 3"); Pass(e, 600); e.Finish(c);
            Near(35, c.ActualMin(), "focus time across both days"); Near(40, c.SavedMin(), "saved against the first estimate");

            var f = New();
            var x = Task(f, "X", 1);
            At("2026-12-11T08:00:00"); f.Tick();
            Eq(Status.Carried, x.status, "midnight carries over too");
        }

        /// <summary>Every pause is recorded, in a session or not, and nothing is asked.</summary>
        static void Pausing()
        {
            var e = New();
            string day = Clock.Today;
            var a = Task(e, "A", 2);
            e.Start(a); Pass(e, 600); e.Toggle();
            var m = IslandModel.From(e);
            Eq("Paused", m.name, "the pill says so"); Eq("0:00", m.trailing, "and counts"); Eq("resume", m.act, "its button resumes");
            Pass(e, 252); m = IslandModel.From(e);
            Eq("4:12", m.trailing, "up"); Eq("15:00", m.time, "while the session waits"); Eq("Paused at 9:10 · session 1 of 2", m.meta, "since when"); Eq("Paused today 4m 1 time", m.stats[0].label + " " + m.stats[0].value + " " + m.stats[0].note, "what it costs so far");
            e.Toggle(); Pass(e, 30); e.Toggle(); Pass(e, 20); e.Toggle();
            Eq(1, Planner.Pauses(e.D, day).Count, "less than a minute is not a pause"); Near(4.2, Planner.Paused(e.D, day), "the time of it");
            Near(10.5, a.ActualMin(), "none of it is focus time"); Eq("A", IslandModel.From(e).name, "then the task again");

            Pass(e, 870); Eq("break", e.R.phase, "a break"); double left = e.R.remaining;
            e.Toggle(); Pass(e, 60); Eq("break", e.R.phase, "is never paused"); Eq(left - 60, e.R.remaining, "nor made longer"); Eq("Pauses when the break ends", IslandModel.From(e).meta, "the pause comes after it");
            Pass(e, 240); Eq("focus", e.R.phase, "the next session"); Eq(true, e.Paused, "begins paused"); Eq(1500.0, e.R.remaining, "and whole"); Eq(false, e.R.hold, "once");
            Pass(e, 120); Eq(2, Planner.Pauses(e.D, day).Count, "recorded too");
            e.Finish(a); Eq(false, e.AnyPause, "finishing ends it");
            e.Toggle(); Pass(e, 180); e.Toggle(); Near(9.2, Planner.Paused(e.D, day), "also after a finished task"); Eq(1, e.D.pauses.Count, "that belongs to no task");

            var f = New();
            var x = Task(f, "X", 1);
            f.Toggle(); m = IslandModel.From(f);
            Eq(true, f.PausedIdle, "a pause between tasks"); Eq("Paused 0:00 resume", m.name + " " + m.trailing + " " + m.act, "looks the same"); Eq("Since 9:00 · next: X", m.meta, "and says what waits");
            Pass(f, 1200); Eq("20:00", IslandModel.From(f).trailing, "counts up"); Near(20, Planner.Paused(f.D, day), "and is recorded");
            var again = Store.Parse(Store.ToJson(f.D)); Eq(true, new Engine(again, null).PausedIdle, "a restart keeps it");
            f.Start(x); Eq(false, f.PausedIdle, "starting a task ends it"); Near(20, Planner.Paused(f.D, day), "with its length");
            Pass(f, 300); f.Toggle(); Pass(f, 600); f.EndDay(); Near(30, Planner.Paused(f.D, day), "the end of the day ends it too"); Eq("30m", IslandModel.From(f).stats.Last().value, "and the total is shown");

            foreach (bool until in new[] { true, false })
            {
                var g = New(); if (until) g.D.ends[day] = 17 * 60;
                var y = Task(g, "Y", 4); g.Start(y); Pass(g, 60); At("2026-12-10T16:30:00"); g.Tick(); if (!g.Paused) g.Toggle();
                y.pauses.Clear(); y.pauses.Add(new TimeSpanRecord { start = "2026-12-10T16:30:00" });
                At("2026-12-11T09:00:00"); g.Tick();
                Near(until ? 30 : 0, Planner.Paused(g.D, day), until ? "a pause that nobody came back from lasts until the finish time" : "or was the end of the work");
                Eq(Status.Carried, y.status, "and the task is carried over");
            }
            var h = New(); Task(h, "H", 1); h.Toggle(); At("2026-12-11T09:00:00"); h.Tick(); Eq(false, h.PausedIdle, "no pause runs through the night");

            var c = New(); Task(c, "C", 1);
            Ok(c, "control_session", "{'action':'pause'}", "Claude can pause"); Eq(true, c.PausedIdle, "between tasks"); Pass(c, 120);
            Eq("paused", ((Dictionary<string, object>)Result(c, "get_plan", "{}")["session"])["state"], "and sees it");
            Ok(c, "control_session", "{'action':'pause'}", "twice is once"); Eq(true, c.PausedIdle, "still paused");
            Ok(c, "control_session", "{'action':'resume'}", "and resume"); Eq(false, c.AnyPause, "resumed");
            No(New(), "control_session", "{'action':'pause'}", "nothing to pause", "an empty day cannot be paused");
        }

        /// <summary>One click ends the day, and nothing is lost.</summary>
        static void Ending()
        {
            var e = New();
            var a = Task(e, "A", 2); var b = Task(e, "B", 1); var c = Task(e, "C", 1);
            var mail = e.Add(new Block { kind = Kind.Reactive, title = "Mail", len = 30, date = Clock.Today }, -1);
            e.D.ends[Clock.Today] = 600;
            Eq(false, IslandModel.From(e).late, "not offered before the finish time");
            e.Start(a); Pass(e, 600);
            At("2026-12-10T10:05:00"); Eq(false, IslandModel.From(e).late, "nor in a session");
            At("2026-12-10T09:10:00"); e.Tick();
            var view = new IslandView(e); view.SetOpen(true, false); view.EndDay();
            var page = view.Current.Root;
            Click(Button(page, "Finished: B")); Click(Button(page, "Abandon: C"));
            Click(Word(view.Current.Foot, "End the day"));
            a = e.Find(a.id);
            Eq("carried finished abandoned lapsed", string.Join(" ", new[] { a, b, c, mail }.Select(x => x.status)), "each task goes where the user said");
            Eq("idle", e.R.phase, "the session stops"); Eq("now", view.PageName, "and the day is done"); Eq("A was carried over.", IslandModel.From(e).note, "which says what is left");
            Eq("Ended the day", e.Undo.says, "it can be undone"); e.TakeBack();
            Eq("active planned planned planned", string.Join(" ", new[] { a, b, c, mail }.Select(x => e.Find(x.id).status)), "all of it"); Eq("focus", e.R.phase, "with its session"); Eq(900.0, e.R.remaining, "where it was"); Near(10, e.Find(a.id).ActualMin(), "and its time");

            var f = New();
            var x1 = Task(f, "X", 1); f.D.ends[Clock.Today] = 1080;
            At("2026-12-10T18:05:00"); Eq(true, IslandModel.From(f).late, "offered after the finish time");
            f.EndDay(); Eq(false, IslandModel.From(f).late, "once");
            var list = new IslandView(f); list.SetOpen(true, false); list.Inbox(1); Eq(true, list.OnTheSide, "the list of unfinished tasks has a way back");
            Click(Button(list.Current.Root, "Add to tomorrow: X")); var plan = Planner.Tasks(f.D, "2026-12-11"); Eq(1, plan.Count, "and plans them"); Eq(x1.taskId, plan[0].taskId, "as the same task"); Eq(0, Planner.Inbox(f.D, "2026-12-11").Count, "once");

            var g = New(); var t1 = Task(g, "T", 1); var t2 = Task(g, "U", 1);
            No(g, "end_day", "{'finished':['nope']}", "no block", "Claude cannot end it with a task that is not there"); Eq(Status.Planned, t1.status, "and nothing changes");
            var r = Result(g, "end_day", "{'finished':['" + t1.id + "']}");
            Eq("U", ((object[])r["carried_over"])[0], "Claude ends the day, and says what is left"); Eq(1, ((object[])Result(g, "get_plan", "{'date':'tomorrow'}")["inbox"]).Length, "which it sees when it plans tomorrow"); Eq(0, ((object[])Result(g, "get_plan", "{}")["inbox"]).Length, "but not today");
            No(g, "end_day", "{}", "unfinished", "once");
        }

        /// <summary>Time on the sites that the user calls a waste of time.</summary>
        static void Wasting()
        {
            Eq("x.com", SiteWatch.Host("https://www.x.com/home?a=b"), "the site in an address"); Eq("x.com", SiteWatch.Host("x.com"), "as it is typed"); Eq("mobile.x.com", SiteWatch.Host(" Mobile.X.com/i "), "with its part");
            foreach (string not in new[] { null, "", "what is x.com", "edge://settings", "localhost:3000", "chrome-extension://abc/x.com" }) Eq(null, SiteWatch.Host(not), "no site: " + not);
            var list = new[] { "x.com", "linkedin.com" };
            Eq("x.com", SiteWatch.Match(list, "x.com"), "a site in the list"); Eq("x.com", SiteWatch.Match(list, "mobile.x.com"), "or a part of it"); Eq(null, SiteWatch.Match(list, "netflix.com"), "not one that only ends like it"); Eq(null, SiteWatch.Match(list, null), "nor none");

            var e = New();
            string day = Clock.Today;
            Action<string, int> on = (site, seconds) => { for (int i = 0; i < seconds; i++) { now = now.AddSeconds(1); e.Waste(site); e.Tick(); } };
            Eq("", IslandModel.From(e).wasted, "without sites, nothing is shown"); e.D.sites.AddRange(list); on(null, 30); Eq("0:00", IslandModel.From(e).wasted, "with sites, it is always in sight");
            on("x.com", 1); Eq("0:00", IslandModel.From(e).wasted, "it counts"); on("x.com", 90); Eq("1:30", IslandModel.From(e).wasted, "up"); Eq(true, IslandModel.From(e).wasting, "in colour");
            on(null, 60); var m = IslandModel.From(e); Eq("1:30", m.wasted, "then the total stays"); Eq(false, m.wasting, "without colour"); Eq("Time wasted 1m", m.stats.Last().label + " " + m.stats.Last().value, "also in the island");
            on("linkedin.com", 181); on("x.com", 31); Near(5, Planner.WastedOn(e.D, day).Values.Sum(), "all sites together"); Near(3, Planner.WastedOn(e.D, day)["linkedin.com"], "and each on its own");
            e.Waste("x.com"); now = now.AddHours(3); e.Waste("x.com"); Near(5, Planner.WastedOn(e.D, day).Values.Sum(), "sleep is not wasted time");
            var again = Store.Parse(Store.ToJson(e.D)); Eq(5.0, Planner.Wasted(again, day), "it is saved");
            At("2026-12-11T09:00:00"); e.Waste(null); Eq("0:00", IslandModel.From(e).wasted, "each day starts at zero");
            Eq("linkedin.com", Planner.WastedInWeek(e.D, Planner.Monday(now))[0].Key, "the week has the worst first");

            Ok(e, "set_time_wasting_sites", "{'sites':['https://www.x.com/','linkedin.com','x.com']}", "Claude saves the sites"); Eq("x.com linkedin.com", string.Join(" ", e.D.sites), "once each");
            No(e, "set_time_wasting_sites", "{'sites':['twitter']}", "not a site", "but only sites"); Eq(2, e.D.sites.Count, "and nothing changes");
            At("2026-12-10T20:00:00"); Eq(5, Convert.ToInt32(((Dictionary<string, object>)((object[])Result(e, "get_plan", "{}")["days"])[0])["wasted_minutes"]), "and reads the time");
            foreach (var s in new[] { "Focus", "Day done" })
            {
                var w = State(s); w.D.sites.Add("x.com"); w.D.wasted[Clock.Today] = new Dictionary<string, double> { { "x.com", 1830 } };
                var pv = new IslandView(w); pv.Stand(700, 48); var wp = pv.Children.OfType<BarPill>().Single(); double quiet = wp.Want;
                w.Waste("x.com"); pv.Refresh(false); Eq(quiet, wp.Want, s + ": the pill keeps its width when the time starts to go up"); Eq(true, quiet <= 392, s + ": and fits beside the start button"); Eq(1.0, wp.Children.OfType<Border>().First().Opacity, s + ": in colour");
            }
            var view = new IslandView(e); view.SetOpen(true, false); view.Sites(); Click(Button(view.Current.Root, "Remove x.com")); Eq("linkedin.com", string.Join(" ", e.D.sites), "a site can be taken off the list");
        }

        static void SavedTime()
        {
            At("2026-12-10T11:59:18");
            var d = Demo.Today();
            Near(5, Planner.Balance(d, Clock.Today), "time saved is net"); Near(70 / 75.0, Planner.DayAccuracy(d, Clock.Today), "with the day's accuracy"); Eq(3, Planner.Done(d, Clock.Today), "done"); Eq(7, Planner.Tasks(d, Clock.Today).Count, "of 7");
            var e = New();
            var a = Task(e, "A", 1);
            e.Finish(a); Eq(false, a.Measured(), "no saved time without recorded focus time");
            var b = Task(e, "B", 1); e.Start(b); Pass(e, 60); e.Resolve(b, Status.Abandoned);
            Eq(false, b.Measured(), "nor for an abandoned task"); Eq("idle", e.R.phase, "abandoning stops the session");
            Near(0, Planner.Balance(e.D, Clock.Today), "so nothing is saved");

            // The user's own example: 75 in 60, 50 in 45, 50 in 65 leaves 5 minutes.
            e = New();
            Action<int, int, double> work = (sessions, minutes, left) =>
            {
                var t = Task(e, "T", sessions); e.Start(t); t.focusSec = minutes * 60; e.Finish(t);
                Near(left, Planner.Balance(e.D, Clock.Today), "after " + minutes + " minutes of work");
            };
            work(3, 60, 15); work(2, 45, 20); work(2, 65, 5);

            // Going over spends it live. An unfinished task earns nothing.
            e = New();
            var won = Task(e, "W", 2); e.Start(won); won.focusSec = 35 * 60; e.Finish(won); Near(15, Planner.Balance(e.D, Clock.Today), "15 saved");
            var long_ = Task(e, "L", 1); e.Start(long_); long_.focusSec = 10 * 60; Near(15, Planner.Balance(e.D, Clock.Today), "under its estimate, a task changes nothing yet");
            long_.focusSec = 35 * 60; Near(5, Planner.Balance(e.D, Clock.Today), "10 over leaves 5"); Eq("+5 min", Won(e), "and the island says so");
            double was = Planner.Balance(e.D, Clock.Today); e.R.phase = "focus"; e.R.mode = "task"; e.R.blockId = long_.id; e.R.running = true; e.R.remaining = 1500; e.R.total = 1500; long_.status = Status.Active;
            Pass(e, 60); Near(was - 1, Planner.Balance(e.D, Clock.Today), "it drops minute by minute");
            e.Toggle(); Pass(e, 120); Near(was - 1, Planner.Balance(e.D, Clock.Today), "but not in a pause");
            long_.focusSec = 45 * 60; Eq("−5 min", Won(e), "and it can go below zero");

            // Carried over: each day pays for its own part.
            e.EndDay(); Near(-5, Planner.Balance(e.D, "2026-12-10"), "an unfinished task over its estimate still spends time");
            At("2026-12-11T09:00:00");
            Near(0, Planner.Balance(e.D, Clock.Today), "a new day starts at zero");
            var rest = e.Replan(long_, null, -1); e.Start(rest); rest.focusSec = 10 * 60; e.Finish(rest);
            Near(-10, Planner.Balance(e.D, Clock.Today), "the same overrun is not taken twice");

            // Under on one day, over on the next: only what is over counts, once.
            e = New();
            var two = Task(e, "Two", 2); e.Start(two); two.focusSec = 40 * 60; e.EndDay(); Near(0, Planner.Balance(e.D, "2026-12-10"), "nothing yet");
            At("2026-12-11T09:00:00"); var more = e.Replan(two, null, -1); e.Start(more); more.focusSec = 25 * 60; e.Finish(more);
            Near(-15, Planner.Balance(e.D, Clock.Today), "15 over in all");
            e = New(); e.D.blocks.Add(Demo.Make(Clock.Today, Kind.Reactive, "Email", null, 600, 30, 0, 0, 0, Status.Finished, 50)); Near(0, Planner.Balance(e.D, Clock.Today), "work without an estimate does not count");
            e.D.blocks.Add(Demo.Make(Clock.Today, Kind.Buffer, "Buffer", null, 1005, 30, 0, 0, 0, Status.Planned, 0));
            e = new Engine(Store.Parse(Store.ToJson(e.D)), null); Eq(2, e.D.blocks.Count, "an older plan with a buffer block still loads"); Near(0, Planner.Balance(e.D, Clock.Today), "and it adds nothing");
        }

        static void Patterns()
        {
            At("2026-12-11T17:30:00");
            var d = Demo.Week();
            var p = Planner.Patterns(d, now);
            Eq(2, p.Count, "two patterns"); Eq("Writing takes 1.5× your estimate", Planner.PatternClaim(p[0]), "writing"); Eq(4, p[0].weeks, "four weeks");
            Eq("Admin takes 30% less time than you estimate", Planner.PatternClaim(p[1]), "admin"); Eq(3, p[1].weeks, "three weeks");
            var r = Planner.WeekRows(d, now);
            Eq("Client deliverable 4 7h 0m 8h 15m 1h 15m over 1.18", Row(r[0]), "row 1"); Eq("Admin 5 2h 5m 1h 28m 37 min 0.70", Row(r[4]), "row 5");
            Near(1.14, r.Sum(x => x.actual) / r.Sum(x => x.est), "overall accuracy");
            d.blocks.RemoveAll(b => string.CompareOrdinal(b.date, "2026-12-07") < 0);
            Eq(0, Planner.Patterns(d, now).Count, "one week is noise");
        }

        static string Row(WeekRow r) { return r.type + " " + r.tasks + " " + Fmt.DurFull(r.est) + " " + Fmt.DurFull(r.actual) + " " + Fmt.Saved(r.Saved) + " " + Fmt.Ratio(r.Accuracy); }

        static void Files()
        {
            string dir = Path.Combine(Path.GetTempPath(), "focus-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var s = new Store(dir);
                Eq(0, s.Load().blocks.Count, "a new plan is empty");
                At("2026-12-10T11:59:18");
                s.Save(Demo.Today()); s.Save(Demo.Today());
                var d = s.Load();
                Eq(8, d.blocks.Count, "saved and loaded"); Eq(942.0, d.run.remaining, "with the session");
                File.WriteAllText(Path.Combine(dir, "plan.json"), "{broken");
                Eq(8, s.Load().blocks.Count, "a damaged file falls back to the backup"); Eq(1, Directory.GetFiles(dir, "plan.unreadable-*").Length, "and is kept");
                // A copy a day.
                string copies = Path.Combine(dir, "backups");
                s.Save(Demo.Today()); Eq(false, Directory.Exists(copies), "one copy a day, and none on the first day");
                At("2026-12-11T09:00:00"); s.Save(new Data()); s.Save(new Data()); Eq(true, File.Exists(Path.Combine(copies, "plan-2026-12-11.json")), "the plan before the first change of a day is kept");
                File.WriteAllText(Path.Combine(dir, "plan.json"), "{broken"); File.WriteAllText(Path.Combine(dir, "plan.json.bak"), "{broken"); Eq(8, new Store(dir).Load().blocks.Count, "and is there when all else fails");
                At("2026-12-12T09:00:00"); new Store(dir).Save(new Data()); Eq(1, Directory.GetFiles(copies).Length, "a damaged plan is not copied");
                for (int i = 0; i < 80; i++) { now = new DateTime(2026, 12, 13, 9, 0, 0).AddDays(i); s.Save(new Data()); }
                var kept = Directory.GetFiles(copies).Select(Path.GetFileName).OrderBy(x => x).ToList();
                Eq("32 plan-2026-12-11.json plan-2027-01-01.json", kept.Count + " " + kept[0] + " " + kept[1], "30 days, and the first of each month before");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        static void Model()
        {
            At("2026-12-10T11:59:18");
            var m = IslandModel.From(new Engine(Demo.Today(), null));
            Eq("Session 2 of 3", m.meta, "focus meta"); Eq("15:42", m.time, "time left"); Eq("Next · 14:00", m.stats[0].label, "next"); Eq("Email and calls", m.stats[0].value, "next task");
            Eq("Time balance", m.stats[1].label, "time balance"); Eq("+5 min", m.stats[1].value, "is net"); Eq("accuracy 0.93", m.stats[1].note, "never without accuracy"); Eq("3 of 7", m.stats[2].value, "done");
            // The method's wording rule: these words never reach the user.
            foreach (var f in Directory.GetFiles(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..\\src"), "*.cs"))
                Eq(false, File.ReadAllText(f).IndexOf("pomo" + "doro", StringComparison.OrdinalIgnoreCase) >= 0, Path.GetFileName(f) + " wording");
        }

        // ---- What Claude can do ----

        static Dictionary<string, object> Ask(Engine e, string method, string args)
        {
            return (Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(Api.Answer(e, "{\"method\":\"" + method + "\",\"args\":" + args.Replace('\'', '"') + "}"));
        }

        static void Ok(Engine e, string method, string args, string what) { var r = Ask(e, method, args); Eq(true, r["ok"], what + (r.ContainsKey("error") ? " -- " + r["error"] : "")); }

        static void No(Engine e, string method, string args, string part, string what)
        {
            string before = Same(e.D);
            var r = Ask(e, method, args);
            Eq(false, r["ok"], what);
            string error = r.ContainsKey("error") ? (string)r["error"] : "(no error)";
            Eq(true, error.Contains(part), what + ": says \"" + part + "\" in: " + error);
            Eq(before, Same(e.D), what + ": changes nothing");
        }

        /// <summary>The plan as text that can be compared: the order in which an object's values are written can vary.</summary>
        static string Same(Data d) { return Sorted(new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(Store.ToJson(d))); }
        static string Sorted(object o)
        {
            var map = o as Dictionary<string, object>; var list = o as object[];
            return map != null ? "{" + string.Join(",", map.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + ":" + Sorted(p.Value))) + "}"
                : list != null ? "[" + string.Join(",", list.Select(Sorted)) + "]" : "'" + Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture) + "'";
        }

        static void Claude()
        {
            var e = New(); e.D.ends["2026-12-10"] = 1080;
            string day = "{'date':'2026-12-10','add':[{'title':'Draft','type':'writing','sessions':3,'note':'From the Acme thread','link':'https://example.com/x'},{'kind':'event','title':'Stand-up','start':'9:30','minutes':30,'event_id':'ev1'},"
                + "{'kind':'reactive','title':'Email','start':'13:00'},{'kind':'rest','start':'12:00'}]}";
            string before = Store.ToJson(e.D);
            var r = (Dictionary<string, object>)Ask(e, "check_plan", day)["result"];
            Eq(before, Store.ToJson(e.D), "checking a plan writes nothing"); Eq(0, ((object[])r["warnings"]).Length, "a sound plan has no warnings");
            Ok(e, "save_plan", day, "save a plan");
            var list = Planner.Day(e.D, Clock.Today);
            Eq("Stand-up 9:30, Draft 10:00, Lunch 12:00, Email 13:00", string.Join(", ", list.Select(b => b.title + " " + Fmt.Time(b.start))), "the plan fits around the calendar");
            Eq("Writing", list[1].type, "type names are matched"); Eq(90, list[1].len, "the app works out the block length");
            Ok(e, "save_plan", "{'add':[{'kind':'event','title':'Stand-up','start':'9:15','minutes':30,'event_id':'ev1'}]}", "an event again");
            Eq(1, Planner.Day(e.D, Clock.Today).Count(b => b.kind == Kind.Event), "updates it");

            No(e, "save_plan", "{'add':[{'title':'Fine','type':'Admin','sessions':1,'start':'15:00'},{'title':'Clash','type':'Admin','sessions':1,'start':'13:10'}]}", "overlaps \"Email\"", "one clash stops the whole plan");
            No(e, "save_plan", "{'add':[{'title':'Huge','type':'Admin','sessions':8}]}", "Split", "a huge task is refused");
            No(e, "save_plan", "{'add':[{'kind':'buffer','start':'17:00'}]}", "no longer plans buffer", "a buffer block is refused");
            No(e, "save_plan", "{'add':[{'title':'Vague','type':'Admin'}]}", "estimate in sessions", "no estimate");
            No(e, "save_plan", "{'add':[{'title':'Odd','type':'Nonsense','sessions':1}]}", "Client deliverable", "an unknown type names the known ones");
            No(e, "save_plan", "{'date':'2026-12-09'}", "in the past", "a past day");
            No(e, "save_plan", "{'add':[{'title':'Bad','type':'Admin','sessions':1,'link':'file:///c:/x.exe'}]}", "not a web address", "only web links");
            No(e, "save_plan", "{'add':'nope'}", "must be a list", "a wrong shape");
            No(e, "save_plan", "{'add':[{'title':'Late','type':'Admin','sessions':1,'start':'8:00'}]}", "in the past", "a past time");
            No(e, "nonsense", "{}", "does not know", "an unknown request");
            Eq(false, ((Dictionary<string, object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(Api.Answer(e, "{broken")))["ok"], "broken JSON is an error, not a crash");

            string a = list[1].id, em = list[3].id;
            Ok(e, "save_plan", "{'move':[{'id':'" + a + "','start':'13:00'},{'id':'" + em + "','start':'10:00'}]}", "two blocks swap places");
            Eq(780, e.Find(a).start, "swapped"); Eq(600, e.Find(em).start, "swapped back");
            Ok(e, "update_task", "{'id':'" + a + "','sessions':4,'title':'Draft two'}", "change an estimate"); Eq(135, e.Find(a).len, "new length"); Eq("Writing", e.Find(a).type, "the type stays");
            No(e, "update_task", "{'id':'" + em + "','minutes':200}", "overlap", "a longer block must fit");
            Ok(e, "save_plan", "{'move':[{'id':'" + a + "','date':'tomorrow'}]}", "move to tomorrow"); Eq("2026-12-11", e.Find(a).date, "moved"); Eq(540, e.Find(a).start, "to the start of that day");
            No(e, "control_session", "{'action':'start','id':'" + a + "'}", "planned for today", "a task of another day cannot start");

            Ok(e, "add_to_inbox", "{'items':[{'title':'Call Sam','note':'asked by email'}]}", "inbox");
            var inbox = Planner.Inbox(e.D, Clock.Today);
            Eq(1, inbox.Count, "one waits"); Eq(false, Planner.Day(e.D, Clock.Today).Contains(inbox[0]), "and is not on the day");
            Ok(e, "save_plan", "{'add':[{'from':'" + inbox[0].id + "','type':'Admin','sessions':1,'start':'11:00'}]}", "plan an inbox item");
            Eq(0, Planner.Inbox(e.D, Clock.Today).Count, "it leaves the inbox"); var call = Planner.Day(e.D, Clock.Today).First(b => b.title == "Call Sam"); Eq("asked by email", call.note, "with its note");

            Ok(e, "control_session", "{'action':'start','id':'" + call.id + "'}", "start"); Eq("focus", e.R.phase, "runs");
            No(e, "update_task", "{'id':'" + call.id + "','sessions':3}", "estimate is fixed", "a started estimate is fixed");
            No(e, "save_plan", "{'remove':['" + call.id + "']}", "has started", "a started task cannot be removed");
            Pass(e, 600); Ok(e, "control_session", "{'action':'pause'}", "pause"); Eq(true, e.Paused, "paused");
            Ok(e, "update_task", "{'id':'" + call.id + "','outcome':'finished'}", "finish"); Eq(Status.Finished, call.status, "finished"); Eq("focus", e.R.phase, "and its session runs on");

            var f = New();
            var x = Task(f, "X", 3); f.Start(x); Pass(f, 1500); f.EndDay();
            At("2026-12-11T09:00:00"); f.Tick();
            Ok(f, "save_plan", "{'add':[{'from':'" + x.id + "','kind':'task'}]}", "plan a carried-over task");
            var again = Planner.Day(f.D, Clock.Today).Single();
            Eq(1, again.doneBefore, "with its history"); Eq(x.taskId, again.taskId, "as the same task"); Eq(0, Planner.Inbox(f.D, Clock.Today).Count, "once");

            At("2026-12-11T17:30:00");
            var w = new Engine(Demo.Week(), null);
            var rev = (Dictionary<string, object>)Ask(w, "get_review", "{}")["result"];
            Eq(2, ((object[])rev["patterns"]).Length, "the review finds both patterns"); Eq(1.14, Convert.ToDouble(((Dictionary<string, object>)rev["all_focus_work"])["accuracy"]), "and the accuracy");
            Ok(w, "get_review", "{'week_of':'2026-12-03'}", "a past week"); No(w, "get_review", "{'week_of':'2026-12-21'}", "not started", "a future week");
            Ok(w, "set_estimate_correction", "{'type':'Writing','factor':1.5}", "correct"); Eq(1.5, w.D.corrections["Writing"], "corrected");
            Ok(w, "save_plan", "{'date':'2026-12-14','add':[{'title':'Essay','type':'Writing','sessions':3,'corrected':true}]}", "a corrected estimate"); Eq(1.5, w.D.blocks.Last().correction, "is marked");
            Ok(w, "set_estimate_correction", "{'type':'Writing'}", "undo"); Eq(false, w.D.corrections.ContainsKey("Writing"), "undone");
            Ok(w, "get_plan", "{'days':7}", "read the plan");
        }

        /// <summary>Second thoughts: undo and reopen.</summary>
        static void Forgiving()
        {
            var e = New();
            var a = Task(e, "A", 3); var b = Task(e, "B", 1);
            e.Start(a); Pass(e, 300); e.Toggle();
            e.Finish(a); Eq(true, e.CanUndo, "finishing can be undone"); Eq("Finished \u201cA\u201d", e.Undo.says, "and says what");
            Pass(e, 3); e.TakeBack();
            a = e.Find(a.id);
            Eq(Status.Active, a.status, "undone: the task runs again"); Eq("task", e.R.mode, "in its session"); Eq(true, e.Paused, "which was paused"); Near(5, a.ActualMin(), "and its time is kept");
            Eq(false, e.CanUndo, "once");
            e.Resolve(a, Status.Carried); Eq("idle", e.R.phase, "carried over"); double left = 1500 - 303;
            e.TakeBack(); Eq("focus", e.R.phase, "undone: the session is back"); Eq(left, e.R.remaining, "where it was");
            e.Remove(b); Eq(1, Planner.Tasks(e.D, Clock.Today).Count, "removed");
            Task(e, "C", 1).start = b.start;
            e.TakeBack(); Eq(3, Planner.Tasks(e.D, Clock.Today).Count, "undone: it is back"); var back = e.Find(b.id); Eq(true, Planner.IsFree(e.D, back.date, back.start, back.len, back.id), "in a free slot");
            e.Remove(back); Pass(e, 9); Eq(false, e.CanUndo, "only for a few seconds"); e.TakeBack(); Eq(null, e.Find(b.id), "then not any more");
            e.Remove(e.D.blocks.Last()); Ok(e, "save_plan", "{'add':[{'title':'Z','type':'Admin','sessions':1}]}", "Claude saves"); Eq(false, e.CanUndo, "what Claude saves is not mixed up with an undo");

            var f = New();
            var x = Task(f, "X", 2); f.Start(x); Pass(f, 60); f.Finish(x); f.Reopen(x);
            Eq(Status.Active, x.status, "reopened in its session"); Eq("task", f.R.mode, "which is its own again");
            f.Finish(x); Pass(f, 1500); f.Reopen(x); Eq(Status.Planned, x.status, "reopened later"); Eq(null, x.endedAt, "not ended"); Eq(60, x.len, "at full length");
        }

        static void Moving()
        {
            var e = New();
            var a = Task(e, "A", 1); At("2026-12-10T13:02:00"); var b = Task(e, "B", 1);
            Eq(785, e.Landing(b, 600), "never lands in the past"); Eq(900, e.Landing(b, 901), "lands on five minutes");
            e.D.blocks.Add(new Block { id = "m", date = Clock.Today, kind = Kind.Event, title = "Call", start = 900, len = 30, status = Status.Planned });
            Eq(870, e.Landing(b, 890), "beside a meeting");

            var v = Open(e, x => x.Go("today"));
            var page = (TodayPage)v.Current;
            page.Lift(b, page.CardOf(b)); page.Drag(page.TopOf(1000)); page.Drop();
            Eq(1000, b.start, "dragging moves a block"); Eq(true, page.CardOf(b) != null, "and it is drawn again");
            page.Lift(b, page.CardOf(b)); page.Drag(page.TopOf(700)); Eq(true, page.Cancel(), "Escape lets go"); Eq(1000, b.start, "and puts it back");
            Eq(false, page.Cancel(), "then there is nothing to let go of");
            page.Lift(b, page.CardOf(b)); page.Drag(-500); page.Drop(); Eq(785, b.start, "dragged to the top it lands at the present");
            Click(page.CardOf(b)); Eq(true, page.Cancel(), "a picked block is let go of first");

            v.Add(null, "Errand", "Admin", null, 960); Eq("add", v.PageName, "add at a time");
            Click(Button(v, "Add to today")); Eq(960, e.D.blocks.Last().start, "it is planned there"); Eq("today", v.PageName, "and the day shows it");
            v.Add(null, "", null, null); Eq(false, v.Current.Draft, "an empty page is not a draft"); Click(Button(v, "Back")); Eq("today", v.PageName, "the cross goes back");

            var l = TodayPage.Lanes(new List<Block> { B("1", 600, 60), B("2", 630, 60), B("3", 690, 30), B("4", 800, 5), B("5", 805, 30) });
            Eq("0/2 1/2 0/1 0/2 1/2", string.Join(" ", new[] { "1", "2", "3", "4", "5" }.Select(k => l[k][0] + "/" + l[k][1])), "overlapping blocks share the width");
        }

        static string Won(Engine e) { return IslandModel.From(e).stats.Single(s => s.label == "Time balance").value; }

        static Data PlannedWeek()
        {
            var d = Demo.Today();
            foreach (var b in d.blocks.Where(b => b.kind == Kind.Reactive && b.status == Status.Planned)) b.title = "Email";
            Action<string, string, string, string, int, int, int, int, string> add = (day, kind, title, type, start, len, n, work, st) => d.blocks.Add(Demo.Make("2026-12-" + day, kind, title, type, start, len, n, work, work == 50 ? 10 : 5, st, st == Status.Finished ? n * work - 5 : 0));
            add("07", Kind.Focus, "Scope the new site", "Client deliverable", 540, 120, 2, 50, Status.Finished); add("07", Kind.Event, "Team catch-up", null, 690, 30, 0, 0, Status.Planned); add("07", Kind.Focus, "Interview notes", "Research", 780, 90, 3, 25, Status.Finished); add("07", Kind.Reactive, "Email", null, 900, 30, 0, 0, Status.Finished);
            add("08", Kind.Focus, "First draft of the proposal", "Writing", 540, 180, 3, 50, Status.Finished); add("08", Kind.Rest, "Lunch", null, 750, 45, 0, 0, Status.Planned); add("08", Kind.Focus, "Invoices", "Admin", 840, 60, 2, 25, Status.Finished); add("08", Kind.Event, "Acme review", null, 960, 60, 0, 0, Status.Planned);
            add("09", Kind.Focus, "Build the booking form", "Building", 570, 180, 3, 50, Status.Finished); add("09", Kind.Reactive, "Email", null, 840, 30, 0, 0, Status.Finished); add("09", Kind.Focus, "Plan the launch", "Planning", 900, 60, 2, 25, Status.Finished);
            add("11", Kind.Focus, "Revise the proposal", "Writing", 540, 120, 2, 50, Status.Planned); add("11", Kind.Event, "Acme call", null, 690, 60, 0, 0, Status.Planned); add("11", Kind.Rest, "Lunch", null, 750, 45, 0, 0, Status.Planned); add("11", Kind.Focus, "Test the booking form", "Building", 840, 90, 3, 25, Status.Planned); add("11", Kind.Reactive, "Email", null, 960, 30, 0, 0, Status.Planned);
            return d;
        }

        /// <summary>The week is for planning; the numbers have their own page.</summary>
        static void Weeks()
        {
            At("2026-12-10T11:59:18");
            var e = new Engine(PlannedWeek(), null);
            var v = new IslandView(e); v.SetOpen(true, false); v.Go("week");
            var page = (WeekPage)v.Current;
            var b = e.D.blocks.Single(x => x.title == "Prototype review");
            page.Lift(b, page.CardOf(b)); var to = page.Place(4, 1020); page.Drag(to.X, to.Y); page.Drop();
            Eq("2026-12-11 17:00", b.date + " " + Fmt.Time(b.start), "a task is dragged to another day");
            page.Lift(b, page.CardOf(b)); to = page.Place(0, 600); page.Drag(to.X, to.Y); page.Drop(); Eq("2026-12-11", b.date, "but not into the past");
            page.Lift(b, page.CardOf(b)); to = page.Place(3, 900); page.Drag(to.X, to.Y); Eq(true, page.Cancel(), "Escape lets go"); Eq("2026-12-11", b.date, "and puts it back");
            var act = e.Current; Eq(-1, e.Landing(act, "2026-12-11", 600), "a task that has started stays on its day");
            page.AddAt(4, 1080 - 240); Eq("add", v.PageName, "a click on a day adds a task"); Click(Button(v, "Back")); Eq("week", v.PageName, "and comes back to the week");
            v.Add(null, "Follow up", "Admin", null, -1); Click(Button(v, "Add to tomorrow")); Eq("2026-12-11", e.D.blocks.Last().date, "it goes to that day"); Eq("week", v.PageName, "and the week shows it");
            Click(((WeekPage)v.Current).CardOf(e.D.blocks.Last())); Eq("today", v.PageName, "a click on a task opens its day"); Eq(1, v.Ahead, "the right one"); Eq(true, Button(v, "Remove") != null, "with the task picked");
            v.Go("week"); Click(Button(v, "Later week")); Eq(4, v.Ahead, "the next week starts on Monday");
            Click(Button(v, "Stats")); Eq("stats", v.PageName, "the numbers have their own page"); Click(Button(v, "Add task")); Click(Button(v, "Back")); Eq("stats", v.PageName, "adding a task from there comes back to it"); Click(Button(v, "Week")); Eq("week", v.PageName, "and the week is one click away"); v.Go("stats");
            At("2026-12-11T17:30:00"); var w = new IslandView(new Engine(Demo.Week(), null)); w.SetOpen(true, false); w.Go("stats");
            Click(Button(w, "Earlier week")); Eq(true, Button(w, "Later week").IsEnabled, "an earlier week can be reviewed");
            // Claude plans several days in one go, or none of them.
            At("2026-12-10T09:00:00"); var c = New0();
            Ok(c, "save_plan", "{'add':[{'title':'A','type':'Admin','sessions':1,'date':'2026-12-14'},{'title':'B','type':'Admin','sessions':2},{'title':'C','type':'Writing','sessions':2,'date':'2026-12-18','start':'10:00'}]}", "a whole week in one plan");
            Eq("2026-12-10 2026-12-14 2026-12-18", string.Join(" ", c.D.blocks.Select(x => x.date).OrderBy(x => x)), "each on its day");
            No(c, "save_plan", "{'add':[{'title':'D','type':'Admin','sessions':1,'date':'2026-12-15'},{'title':'E','type':'Admin','sessions':1,'date':'2026-12-09'}]}", "in the past", "one day in the past stops the whole week");
            At("2026-12-10T09:00:00");
        }

        static Map2 Result(Engine e, string method, string args) { return new Map2((Dictionary<string, object>)Ask(e, method, args)["result"]); }
        class Map2 { readonly Dictionary<string, object> m; public Map2(Dictionary<string, object> m) { this.m = m; } public object this[string k] { get { return m.ContainsKey(k) ? m[k] : null; } } public Map2 At(string k, int i) { return new Map2((Dictionary<string, object>)((object[])m[k])[i]); } public int Count(string k) { return ((object[])m[k]).Length; } public Map2 Of(string k) { return new Map2((Dictionary<string, object>)m[k]); } }

        static void FinishTimes()
        {
            At("2026-12-10T13:58:00"); var e = New0(); string t = Clock.Today;
            Eq(-1, Planner.Finish(e.D, t), "no finish time is assumed"); Eq(-1, Planner.Left(e.D, now), "so nothing counts down");
            var m = IslandModel.From(e); Eq("No tasks planned||add", m.name + "|" + m.trailing + "|" + m.act, "and the day is open");
            At("2026-12-10T22:30:00"); Eq("tomorrow", IslandModel.From(e).act, "until its hours are over"); At("2026-12-10T13:58:00");
            e.SetFinish(t, 900); Eq(62, Planner.Left(e.D, now), "time left is until the finish time"); Eq("1h 2m left", IslandModel.From(e).trailing, "in the taskbar");
            Eq(900, Planner.Finish(e.D, "2026-12-17"), "the same weekday starts from it"); Eq(-1, Planner.Finish(e.D, "2026-12-11"), "other days do not"); Eq(-1, Planner.Finish(e.D, "2026-12-03"), "nor the past");
            e.SetFinish("2026-12-17", 960); Eq(900, Planner.Finish(e.D, t), "a later choice leaves today alone"); Eq(960, Planner.Finish(e.D, "2026-12-24"), "and is the new one");
            e.SetFinish("2026-12-17", 0); Eq(-1, Planner.Finish(e.D, "2026-12-24"), "or none");
            var back = Store.Parse(Store.ToJson(e.D)); Eq(900, Planner.Finish(back, t), "it is saved"); Eq(0, Store.Parse("{\"blocks\":[],\"ends\":null}").ends.Count, "an older plan has none");
            // Where tasks go.
            e = New0(); e.SetFinish(t, 900);
            Eq(840, Task(e, "A", 1).start, "Focus plans from now on"); Eq(540, Planner.NextSlot(e.D, "2026-12-11", 30, now, null), "another day from the usual start");
            for (int i = 1; i <= 3; i++) { var b = Demo.Make("2026-12-0" + i, Kind.Focus, "x", "Writing", 600, 30, 1, 25, 5, Status.Finished, 25); b.startedAt = "2026-12-0" + i + "T10:2" + i + ":00"; e.D.blocks.Add(b); }
            Eq(615, Planner.NextSlot(e.D, "2026-12-11", 30, now, null), "which it learns");
            At("2026-12-10T07:30:00"); Eq(615, Planner.NextSlot(e.D, t, 30, now, null), "nothing is placed in the early morning"); e.Start(e.D.blocks[0]); Eq(480, Planner.NextSlot(e.D, t, 30, now, null), "unless the user has started");
            // Choosing it.
            At("2026-12-10T13:58:00"); e = New0(); var v = new IslandView(e); v.SetOpen(true, false);
            Eq(null, Find(v), "the choice is closed"); Click(Button(v, "Set finish time. Change")); Eq(1440.0, Find(v).Value, "with no time, the slider is at its end"); Find(v).Value = 1020; Eq(1020, Planner.Finish(e.D, t), "the slider chooses");
            Eq(840.0, Find(v).Minimum, "never a time that has passed"); v.Refresh(false); Find(v).Value = 1037; Eq(1035, Planner.Finish(e.D, t), "to the quarter");
            v.Refresh(false); Eq(true, Button(v, "Finish time 17:15. Close") != null, "the button says so"); Eq(true, v.Current.Cancel(), "Escape closes it"); Eq(null, Find(v), "again");
            Task(e, "A", 1); v.Refresh(false); Eq(true, Button(v, "Finish time 17:15. Change") != null, "it is there with a plan too");
            v.Ahead = 1; v.Go("today"); Click(Button((FrameworkElement)v.Current.Head, "Set finish time. Change")); Find((FrameworkElement)v.Current.Head).Value = 900; Eq(900, Planner.Finish(e.D, "2026-12-11"), "and for another day"); Find((FrameworkElement)v.Current.Head).Value = 1440; Eq(-1, Planner.Finish(e.D, "2026-12-11"), "or none");
            At("2026-12-10T18:00:00"); var done = Until18(); var dv = new IslandView(done); dv.SetOpen(true, false); Click(Button(dv, "Work later today")); Find(dv).Value = 1200; dv.Refresh(false); Eq("add", IslandModel.From(done).act, "the evening can be opened again");
            // Too late.
            At("2026-12-10T13:58:00"); e = New0(); e.SetFinish(t, 870); v = new IslandView(e); v.SetOpen(true, false); v.Go("today");
            v.Add(null, "Big", "Writing", null, -1); Eq(true, Button(v, "Add to tomorrow") != null, "past the finish time: another day is offered");
            v.Go("today"); v.Add(null, "Evening", "Writing", null, 1200); Eq(true, Button(v, "Add to tomorrow") == null, "not when the user picked the time");
            Click(Button(v, "Add to today")); Eq(1200, e.D.blocks.Last().start, "it goes there"); Eq(870, Planner.Finish(e.D, t), "and the finish time stays");
            e.D.ends.Clear(); e.D.usualEnds.Clear(); v.Go("today"); v.Add(null, "Any", "Writing", null, -1); Eq(true, Button(v, "Add to tomorrow") == null, "without a finish time nothing is too late");
            // What Claude sees.
            e = New0(); var day = Result(e, "get_plan", "{}").At("days", 0); Eq(true, ((string)day["finish"]).StartsWith("not set"), "Claude is told to ask"); Eq(null, day["free"], "and gets no free time to fill");
            day = Result(e, "set_finish_time", "{'time':'16:00','dates':['today','tomorrow']}").At("days", 1); Eq("16:00 chosen for this day", day["finish"] + " " + day["finish_from"], "it can set it"); Eq("9:00-16:00", string.Join(",", ((object[])day["free"])), "and plans until then");
            Eq("last choice for this weekday", Result(e, "get_plan", "{'date':'2026-12-17'}").At("days", 0)["finish_from"], "next week it is known");
            No(e, "set_finish_time", "{'time':'9:00'}", "already passed", "a finish time in the past"); No(e, "set_finish_time", "{'time':'15:00','dates':['2026-12-01']}", "from today on", "a past day"); No(e, "set_finish_time", "{}", "missing", "no time");
            Func<string, string> warn = args => string.Join(" ", (object[])((Dictionary<string, object>)Ask(e, "check_plan", args)["result"])["warnings"]);
            Eq(true, warn("{'add':[{'title':'E','type':'Admin','sessions':1,'start':'20:00'}]}").Contains("finish time of 16:00"), "an evening is pointed out"); Eq(false, warn("{'add':[{'kind':'event','title':'Dinner','start':'19:00','minutes':60}]}").Contains("finish"), "a calendar event is not");
            Eq(true, warn("{'date':'2026-12-14','add':[{'title':'M','type':'Admin','sessions':1}]}").Contains("no finish time"), "a day without one is");
            Ok(e, "set_finish_time", "{'time':'none'}", "or no set time"); Eq(-1, Planner.Finish(e.D, t), "which clears it"); Eq(true, ((string)Result(e, "get_plan", "{}").At("days", 0)["finish"]).StartsWith("none"), "and is not asked again");
            At("2026-12-10T09:00:00");
        }

        static void TimeBalance()
        {
            Eq("+15 min \u22125 min 0 min +1h 5m", string.Join(" ", new[] { 15, -5, -0.3, 65 }.Select(x => Fmt.Signed(x))), "a balance has its sign");
            // Asking why.
            var e = New0(); At("2026-12-10T09:00:00"); e = New0();
            var a = Task(e, "A", 2); e.Start(a); Eq(540, a.plannedStart, "the planned start is kept"); a.focusSec = 70 * 60; e.Finish(a);
            Eq(a, IslandModel.From(e).why, "far over its estimate: ask why");
            var v = new IslandView(e); v.SetOpen(true, false);
            Click(Button(v, "Interrupted")); Eq("interrupted", a.reason, "one click answers"); v.Refresh(true); Eq(null, IslandModel.From(e).why, "and it is asked once");
            Click(Button(v, "Time balance \u221220 min. Show the tasks")); Eq(true, Button(v, "Time balance \u221220 min. Hide the tasks") != null, "the balance opens to its tasks");
            e.Reopen(a); Eq(null, a.reason, "a reopened task has no reason yet"); e.Finish(a);
            e.Explain(a, ""); Eq(null, IslandModel.From(e).why, "and can be skipped");
            e = New(); var s = Task(e, "S", 2); e.Start(s); s.focusSec = 45 * 60; e.Finish(s); Eq(null, IslandModel.From(e).why, "a small miss is noise");
            e = New(); var one = Task(e, "One", 2); e.Start(one); one.focusSec = 70 * 60; e.Finish(one); var two = Task(e, "Two", 1); e.Start(two); Eq(null, IslandModel.From(e).why, "never during work");
            // Averages do not cancel out.
            e = New(); foreach (int m in new[] { 80, 20 }) { var t = Task(e, "T", 2); t.focusSec = m * 60; t.status = Status.Finished; }
            Near(0, Planner.Balance(e.D, Clock.Today), "one over, one under"); Near(30, Planner.AverageMiss(e.D, Planner.Monday(now)), "but both were off"); Near(-1, Planner.AverageMiss(e.D, Planner.Monday(now).AddDays(-7)), "or none");
            // What the plan would forget.
            e = New(); var c = Task(e, "C", 2); e.Edit(c, Kind.Focus, "C", "Writing", 3, 25, 5, 0, false); e.Edit(c, Kind.Focus, "C2", "Writing", 3, 25, 5, 0, false); e.Move(c, "2026-12-11", 600); e.Remove(c);
            Eq("estimate 50 min>75 min, moved 2026-12-10 9:00>2026-12-11 10:00, removed 2026-12-11 10:00>", string.Join(", ", e.D.log.Select(x => x.what + " " + x.from + ">" + x.to)), "changes are kept");
            e.TakeBack(); Eq(2, e.D.log.Count, "but not one that was taken back");
            // What Claude reads.
            At("2026-12-11T17:30:00"); var w = new Engine(Demo.Week(), null);
            var h = Result(w, "get_history", "{}");
            Eq("2026-11-14 2026-12-11", h["from"] + " " + h["to"], "four weeks of history"); Eq(22, h["finished_tasks"], "every finished task"); Eq("Client deliverable", h.At("by_type", 0)["group"], "by type"); Eq(null, h["caution"], "enough to go on");
            Eq(-30, Convert.ToInt32(h.At("days", h.Count("days") - 5)["balance_minutes"]), "the balance of each day");
            var first = h.At("tasks", 0); Eq("2026-11-19 Writing 100 150 -50", first["date"] + " " + first["type"] + " " + first["estimated_minutes"] + " " + first["actual_minutes"] + " " + first["balance_minutes"], "a task"); Eq(true, first["missed_by_a_lot"], "that missed by a lot");
            Eq("grew", Result(w, "update_task", "{'id':'" + first["id"] + "','reason':'grew'}")["reason"], "Claude can record the reason");
            Eq(1, h.Of("reasons")["grew"] ?? Result(w, "get_history", "{}").Of("reasons")["grew"], "and read it");
            Eq(4, Result(w, "get_history", "{'type':'Admin','from':'2026-12-08'}")["finished_tasks"] is int ? 4 : 0, "for one type");
            No(w, "update_task", "{'id':'" + first["id"] + "','reason':'bored'}", "must be one of", "an unknown reason");
            No(w, "get_history", "{'from':'2026-12-11','to':'2026-12-01'}", "after", "backwards");
            Eq(true, Result(New0(), "get_history", "{}")["caution"] != null, "too little to learn from");
            Ok(w, "save_plan", "{'date':'2026-12-14','add':[{'title':'M','type':'Admin','sessions':1,'start':'10:00'}]}", "plan"); int logged = w.D.log.Count;
            Ok(w, "save_plan", "{'move':[{'id':'" + w.D.blocks.Last().id + "','date':'2026-12-15','start':'11:00'}]}", "move"); Eq(logged + 1, w.D.log.Count, "Claude's changes are kept too");
            Eq(-30, Convert.ToInt32(Result(w, "get_review", "{}").At("days", 0)["balance_minutes"]), "the review has the balance of each day");
            At("2026-12-10T09:00:00");
        }

        static void Themes()
        {
            // Windows turns light or dark while the app is running.
            bool bar = Taskbar.Find().Dark;
            U.Dress(bar);
            var win = new IslandWindow(New0());
            var first = win.View; first.Menu = () => null;
            win.Place();
            Eq(true, win.View == first, "placing the island again keeps it");
            U.Dress(!bar); win.Place();
            Eq(true, win.View != first && C.Dark == bar && win.View.Menu == first.Menu && win.Content == win.View, "the island is made again in the colours of the taskbar, with its menu");
            U.Dress(false);
        }

        /// <summary>Everything that is read stands out from what is behind it.</summary>
        static void Contrast()
        {
            Func<string, double> light = hex => { var c = U.B(hex).Color; Func<byte, double> f = v => { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }; return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B); };
            Func<string, string, double> ratio = (a, b) => { double x = light(a), y = light(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); };
            foreach (bool dark in new[] { false, true })
            {
                C.Use(dark);
                foreach (var p in new[] { new[] { C.Text, C.Page }, new[] { C.Muted, C.Page }, new[] { C.Soft, C.Page }, new[] { C.Soft, C.Sunken }, new[] { C.Soft, C.Card }, new[] { C.Muted, Bar() }, new[] { C.Tertiary, C.DoneSubtle }, new[] { C.Soft, C.DoneSubtle }, new[] { C.AccentText, C.AccentSubtle }, new[] { C.Tertiary, C.AmberBg }, new[] { C.Text, C.Fill } })
                    Eq(true, ratio(p[0], p[1]) >= 4.5, (dark ? "dark " : "light ") + p[0] + " on " + p[1] + " can be read: " + ratio(p[0], p[1]).ToString("0.0"));
                Eq(true, ratio(C.OnSolid, C.Solid) >= 4.3, "a main button can be read: " + ratio(C.OnSolid, C.Solid).ToString("0.0"));
            }
            C.Use(false);
            foreach (bool dark in new[] { false, true })
            {
                C.Use(dark);
                foreach (var phase in new[] { "focus", "break", "over" })
                {
                    Color w = ((SolidColorBrush)BarPill.Wash(phase)).Color, b = U.B(Bar()).Color;
                    Func<byte, byte, string> mix = (f, g) => ((byte)(g + (f - g) * w.A / 255.0)).ToString("x2");
                    string on = "#" + mix(w.R, b.R) + mix(w.G, b.G) + mix(w.B, b.B);
                    foreach (var ink in new[] { C.Text, C.Tertiary }) Eq(true, ratio(ink, on) >= 4.5, (dark ? "dark " : "light ") + phase + " announcement can be read: " + ratio(ink, on).ToString("0.0"));
                }
            }
            C.Use(false);
        }

        static Block B(string id, int start, int len) { return new Block { id = id, start = start, len = len }; }
        static void Click(System.Windows.Controls.Primitives.ButtonBase b) { b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
        static Tap Button(DependencyObject root, string name)
        {
            foreach (var c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (c is Tap && System.Windows.Automation.AutomationProperties.GetName(c) == name) return (Tap)c;
                var found = Button(c, name);
                if (found != null) return found;
            }
            return null;
        }

        static Slider Find(DependencyObject root)
        {
            foreach (var c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                var found = c as Slider ?? Find(c);
                if (found != null) return found;
            }
            return null;
        }

        static Tap Word(DependencyObject root, string text)
        {
            foreach (var c in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (c is Tap && ((Tap)c).Content is TextBlock && ((TextBlock)((Tap)c).Content).Text == text) return (Tap)c;
                var found = Word(c, text);
                if (found != null) return found;
            }
            return null;
        }

        static void Feel()
        {
            Motion.Off = false;
            if (Motion.On)
            {
                double at = 0, peak = 0;
                var s = new Spring(0.05, v => { at = v[0]; peak = Math.Max(peak, at); }, 0);
                s.Go(0.4, 0.8, 100);
                for (int i = 0; i < 30; i++) s.Step(1 / 60.0);
                Eq(true, peak > 100 && peak < 106, "a spring overshoots a little: " + peak);
                s.Go(0.4, 0.8, 0);
                s.Step(1 / 60.0); Eq(true, at > 90, "a new target does not make it jump: " + at);
                int n = 0; while (s.Step(1 / 60.0) && n < 300) n++;
                Eq(true, n < 90, "it comes to rest: " + n); Eq(0.0, at, "exactly there");
                s.Go(0.4, 0.8, 50); s.Step(5); Eq(true, Math.Abs(at - 50) < 1, "a long pause does not blow it up: " + at);
            }
            Motion.Off = true;
            Contrast();
            Themes();
            Weeks();
            TimeBalance();
            FinishTimes();
            foreach (double h in new[] { 36.0, 56, 120, 700 }) { var b = U.Smooth(10, 0, 400, h, 30).Bounds; Near(400, b.Width, "shape width"); Near(h, b.Height, "shape height"); }
            var wave = Chime.Wave(880, 587); int loud = 0;
            for (int i = 44; i + 1 < wave.Length; i += 2) loud = Math.Max(loud, Math.Abs((int)BitConverter.ToInt16(wave, i)));
            Eq(true, loud > 2000 && loud < 12000, "the chime is soft: " + loud); Eq(true, Math.Abs((int)BitConverter.ToInt16(wave, wave.Length - 2)) < 40, "and fades out");
            Eq(true, new Data().sound, "sound is on at first");

            // The corner of the taskbar, and when it is not free.
            var sc = new System.Drawing.Rectangle(0, 0, 1920, 1080); var tb = new System.Drawing.Rectangle(0, 1032, 1920, 48);
            var spot = Taskbar.At(sc, tb, 828, true, 1);
            Eq(1032.0, spot.Top, "the taskbar's top"); Eq(428.0, spot.Free, "room to slide up to the start button");
            Eq(0.0, Taskbar.At(sc, tb, 828, false, 1).Free, "no room: hidden, icons on the left, or the weather");
            Eq(0.0, Taskbar.At(sc, tb, 300, true, 1).Free, "no room: many apps open");
            Eq(0.0, Taskbar.At(sc, new System.Drawing.Rectangle(0, 1078, 1920, 48), 828, true, 1).Free, "no room: slid out of sight");
            Eq(0.0, Taskbar.At(sc, new System.Drawing.Rectangle(0, 0, 1920, 48), 828, true, 1).Free, "no room: taskbar at the top");
            var big = Taskbar.At(new System.Drawing.Rectangle(0, 0, 2880, 1620), new System.Drawing.Rectangle(0, 1548, 2880, 72), 1242, true, 1 / 1.5);
            Near(48, big.Height, "at 150% the taskbar is as tall"); Near(428, big.Free, "and has as much room");
            Eq(false, new Data().top, "the taskbar comes first");
            // In the taskbar.
            At("2026-12-10T12:50:00");
            var none = IslandModel.From(Until18()); Eq("No tasks planned, 5h 10m left, add", none.name + ", " + none.trailing + ", " + none.act, "an empty day says how much is left"); Eq("5h 10m left", none.meta, "in the island too"); Eq(0, none.stats.Count, "with no zeros to look at");
            At("2026-12-10T18:30:00"); none = IslandModel.From(Until18()); Eq("No tasks left today, tomorrow", none.name + none.trailing + ", " + none.act, "in the evening, tomorrow");
            At("2026-12-10T07:00:00"); Eq("11h left", IslandModel.From(Until18()).trailing, "in the early morning, the whole day");
            At("2026-12-10T12:50:00");
            Func<Engine, string> line = x => string.Join(" ", DayStrip.Parts(x.D, Clock.Today, Clock.Now.TimeOfDay.TotalMinutes).Select(p => p.kind + Fmt.Time((int)p.from)));
            Eq("free9:00 free10:00 free11:00 free12:00 free12:50 free13:00 free14:00 free15:00 free16:00 free17:00", line(Until18()), "an empty day is its hours, and the present");
            var strip = Until18(); var first = Task(strip, "A", 2); first.start = 750; var later = Task(strip, "B", 1); later.start = 900; strip.Start(first);
            Eq("free9:00 free10:00 free11:00 free12:00 now12:30 next12:50 free13:30 free14:00 planned15:00 free15:30 free16:00 free17:00", line(strip), "blocks take their place in it");
            strip.Finish(first); Eq(true, line(strip).Contains("done12:30"), "and are done");
            Eq(0, DayStrip.Parts(strip.D, Clock.Today, 800).Zip(DayStrip.Parts(strip.D, Clock.Today, 800).Skip(1), (p, q) => q.from - p.to).Count(x => x != 0), "without holes");

            var bar = Until18(); var low = new IslandView(bar); low.Stand(700, 48);
            Click(Button(low, "No tasks planned, 5h 10m left. Show details")); Eq(true, low.IsOpen, "the pill opens the island"); Eq(null, Button(low, "Collapse"), "which has no grip");
            Click(Button(low, "No tasks planned, 5h 10m left. Hide details")); Eq(false, low.IsOpen, "and closes it again");
            Click(low.Children.OfType<BarPill>().Single().Children.OfType<Tap>().Last()); Eq("add", low.PageName, "its button adds a task"); low.SetOpen(false, false);
            var go = Task(bar, "A", 1); low.Refresh(false);
            Click(Button(low, "Start A")); Eq("focus", bar.R.phase, "starts it"); Eq(false, low.IsOpen, "without opening the island"); low.Refresh(false);
            var pause = low.Children.OfType<BarPill>().Single().Children.OfType<Tap>().Last();
            Click(pause); Eq(true, bar.Paused, "pauses it"); low.Refresh(false); Click(pause); Eq(false, bar.Paused, "and resumes it");
            At("2026-12-10T18:30:00"); var late = new IslandView(Until18()); late.Stand(700, 48); Click(Button(late, "Tomorrow")); Eq("today", late.PageName, "in the evening it opens the calendar"); Eq(1, late.Ahead, "on tomorrow");
            At("2026-12-10T12:50:00"); var mail = New0(); mail.Add(new Block { kind = Kind.Reactive, title = "Mail", len = 30, date = Clock.Today }, 780); var mv = new IslandView(mail); mv.Stand(700, 48); Click(Button(mv, "Finish Mail")); Eq(Status.Finished, mail.D.blocks[0].status, "work without sessions is finished there");
            // An announcement is a state of the pill: the same pill, as high as before, with the same button. Nothing comes up from the taskbar.
            foreach (var s in new[] { "Break", "Focus", "Over estimate", "Day done" })
            {
                var told = new IslandView(State(s)); told.Stand(700, 48);
                var pill = told.Children.OfType<BarPill>().Single();
                double high = pill.Height; var place = pill.Margin;
                told.Alert();
                Eq(true, pill.Visibility == Visibility.Visible && pill.Opacity == 1 && pill.Height == high && pill.Margin == place && high < 48, s + ": announced in the taskbar, not over it");
                Eq(Visibility.Hidden, told.Children.OfType<System.Windows.Shapes.Path>().Single().Visibility, s + ": and nothing else appears");
                Eq(1.0, pill.Children.OfType<Border>().First().Opacity, s + ": in its colour");
                Eq(true, pill.Want <= 300, s + ": no wider than other states");
                told.SetOpen(true, false); Eq(0.0, pill.Children.OfType<Border>().First().Opacity, s + ": until the island is opened");
            }
            var run = State("Focus"); var same = new IslandView(run); same.Stand(700, 48); double wide = same.Children.OfType<BarPill>().Single().Want;
            run.R.phase = "break"; same.Alert(); Eq(wide, same.Children.OfType<BarPill>().Single().Want, "the pill does not change its width for a break");
            At("2026-12-10T12:50:00"); var soon = New0(); soon.Add(new Block { kind = Kind.Reactive, title = "Mail", len = 30, date = Clock.Today }, 900); Eq("at 15:00", IslandModel.From(soon).trailing, "a time of day cannot be read as a clock that counts down");
            Eq("6 of 7", IslandModel.From(State("Day done")).trailing, "the balance is not shown without its accuracy");
            At("2026-12-10T09:00:00");
            // The end time shown does not flicker between two minutes while the timer runs.
            var clock = New(); now = now.AddSeconds(59.4); clock.Tick(); clock.Start(Task(clock, "A", 1));
            var ends = new HashSet<string>();
            for (int i = 0; i < 100; i++) { now = now.AddMilliseconds(370); ends.Add(Fmt.Time(clock.PhaseEnd)); if (i % 3 == 0) clock.Tick(); ends.Add(Fmt.Time(clock.PhaseEnd)); }
            Eq("9:25", string.Join(" ", ends), "the end time holds still");
        }

        // ---- Pictures ----

        static string dir;

        static void Pictures(string to)
        {
            dir = to;
            Directory.CreateDirectory(dir);
            foreach (var old in Directory.GetFiles(dir, "*.png")) File.Delete(old);
            var app = new Application();

            foreach (bool dark in new[] { false, true }) { U.Dress(dark); Pictures(dark ? "dark-" : "", dark); }
            U.Dress(false);
        }

        static string mark = "";

        static void Pictures(string prefix, bool dark)
        {
            mark = prefix;
            At("2026-12-10T11:59:18");
            Shot("today", Open(new Engine(Demo.Today(), null), v => v.Go("today")));
            var withEvent = Demo.Today();
            withEvent.blocks[6].kind = Kind.Event; withEvent.blocks[6].title = "Acme review call"; withEvent.blocks[6].sessions = 0; withEvent.blocks[6].len = 60;
            withEvent.blocks.Add(Demo.Make("2026-12-10", Kind.Focus, "Send invoice", "Admin", 935, 40, 1, 25, 5, Status.Planned, 0));
            Shot("today-event", Open(new Engine(withEvent, null), v => v.Go("today")));
            At("2026-12-10T11:59:18");
            withEvent.blocks[6].date = withEvent.blocks[7].date = "2026-12-11";
            Shot("tomorrow", Open(new Engine(withEvent, null), v => { v.Ahead = 1; v.Go("today"); }));
            Shot("today-empty", Open(new Engine(new Data(), null), v => v.Go("today")));
            At("2026-12-11T09:30:00");
            Shot("add", Open(new Engine(Demo.Week(), null), v => v.Add(null, "Write case study draft", "Writing", null)));
            Shot("add-rest", Open(new Engine(new Data(), null), v => v.Add(null, "", "Rest", null)));
            var big = New();
            Shot("add-split", Open(big, v => v.Add(Task(big, "Write case study draft", 8), null, null, null)));
            At("2026-12-11T17:30:00");
            Shot("stats", Open(new Engine(Demo.Week(), null), v => v.Go("stats")));
            var told = new Engine(Demo.Week(), null); var mix = new[] { 25, -8, 0, -35, 12 }; int nth = 0;
            foreach (var day in told.D.blocks.Where(b => b.Measured() && string.CompareOrdinal(b.date, "2026-12-07") >= 0).GroupBy(b => b.date)) { double net = day.Sum(b => b.SavedMin()); day.First().focusSec += (net - mix[nth++]) * 60; foreach (var b in day.Where(x => Planner.BigMiss(x))) b.reason = b.SavedMin() < 0 ? (nth % 2 == 0 ? "interrupted" : "grew") : "easier"; }
            Shot("stats-mixed", Open(told, v => v.Go("stats")));
            Shot("stats-focus", Open(told, v => { v.Go("stats"); Click(Button(v, "Focus time") ?? Word(v, "Focus time")); }));
            At("2026-12-10T13:58:00"); var open0 = New0(); Shot("now-unset", Open(open0, v => { }));
            var pickF = Open(Until18(), v => { }); Click(Button(pickF, "Finish time 18:00. Change")); Find(pickF).Value = 1020; pickF.Refresh(false); pickF.UpdateLayout(); Shot("now-finish", pickF);
            At("2026-12-10T11:59:18"); var dayF = Open(new Engine(Demo.Today(), null), v => v.Go("today")); Click(Button((FrameworkElement)dayF.Current.Head, "Finish time 18:00. Change")); dayF.UpdateLayout(); Shot("today-finish", dayF);
            At("2026-12-10T11:59:18"); var why = new Engine(Demo.Today(), null); why.Current.focusSec = 100 * 60; why.Finish(why.Current);
            Shot("now-why", Open(why, v => { }));
            var led = Open(new Engine(Demo.Today(), null), v => { }); Click(Button(led, "Time balance +5 min. Show the tasks")); led.UpdateLayout(); Shot("now-ledger", led);
            At("2026-12-11T17:30:00");
            Shot("stats-empty", Open(new Engine(new Data(), null), v => v.Go("stats")));
            At("2026-12-10T11:59:18");
            var full = new Engine(PlannedWeek(), null);
            Shot("week", Open(full, v => v.Go("week")));
            Shot("week-drag", Open(full, v => { v.Go("week"); var wp = (WeekPage)v.Current; var wb = full.D.blocks.Single(x => x.title == "Prototype review"); wp.Lift(wb, wp.CardOf(wb)); var wt = wp.Place(4, 1020); wp.Drag(wt.X - 14, wt.Y + 6); }));
            Shot("week-empty", Open(new Engine(new Data(), null), v => v.Go("week")));
            Shot("week-next", Open(full, v => { v.Ahead = 4; v.Go("week"); }));
            At("2026-12-11T17:30:00");
            // Time wasted.
            Func<string, Engine> wastes = s =>
            {
                var w = s == "Nothing" ? Until18() : State(s);
                w.D.sites.AddRange(new[] { "x.com", "linkedin.com" });
                w.D.wasted[Clock.Today] = new Dictionary<string, double> { { "x.com", 1830 }, { "linkedin.com", 604 } };
                return w;
            };
            var wbars = new StackPanel();
            foreach (var s in new[] { "Focus", "Paused", "Break", "Over estimate", "Day done", "Nothing" })
                foreach (bool live in new[] { false, true })
                {
                    if (s == "Nothing") At("2026-12-10T12:50:00");
                    var w = wastes(s); if (live) w.Waste("x.com");
                    var v = new IslandView(w); v.Stand(48, 48);
                    wbars.Children.Add(new Border { Child = v, Width = 420, Height = 48, ClipToBounds = true, Background = U.B(Bar()), Margin = new Thickness(0, 0, 0, 2) });
                }
            Shot("taskbar-wasted", wbars, 420, 600);
            Shot("now-wasted", Open(wastes("Focus"), v => { }));
            Shot("sites", Open(wastes("Focus"), v => v.Sites()));
            var ended = wastes("Day done"); ended.D.pauses.Add(new TimeSpanRecord { start = "2026-12-10T09:56:00", end = "2026-12-10T10:08:00" }); Shot("day-wasted", Open(ended, v => { }));
            At("2026-12-11T17:30:00");
            var wk = new Engine(Demo.Week(), null); wk.D.sites.Add("x.com"); wk.D.wasted["2026-12-09"] = new Dictionary<string, double> { { "x.com", 5000 }, { "linkedin.com", 2100 } }; wk.D.wasted["2026-12-02"] = new Dictionary<string, double> { { "x.com", 9000 } };
            Shot("stats-wasted", Open(wk, v => v.Go("stats")));
            // Pauses, and the end of the day.
            foreach (string step in new[] { "now-paused", "today-paused", "end", "end-said", "late", "day-done", "inbox", "finish-end", "tomorrow-inbox" })
            {
                At("2026-12-10T11:59:18");
                var pz = new Engine(Demo.Today(), null);
                pz.D.ends["2026-12-10"] = 1080;
                pz.Current.pauses.Add(new TimeSpanRecord { start = "2026-12-10T11:20:00", end = "2026-12-10T11:31:00" });
                pz.D.pauses.Add(new TimeSpanRecord { start = "2026-12-10T09:56:00", end = "2026-12-10T10:08:00" });
                pz.Toggle(); now = now.AddSeconds(252); pz.Tick();
                var pages = Open(pz, v => { if (step == "today-paused") v.Go("today"); else if (step.StartsWith("end")) v.EndDay(); });
                if (step == "end-said") foreach (var b in Planner.Unfinished(pz.D, Clock.Today).Where(x => x.IsFocus()).Take(2)) Click(Button(pages.Current.Root, (b.status == Status.Active ? "Finished: " : "Abandon: ") + b.title));
                if (step == "finish-end") Click(Button(pages, "Finish time 18:00. Change"));
                if (step == "late") { pz.Resolve(pz.Current, Status.Carried); pz.Undo = null; now = now.Date.AddHours(18.2); pages.Refresh(false); }
                if (step == "day-done" || step == "inbox" || step == "tomorrow-inbox") { pz.EndDay(); pz.Undo = null; pages.Go("now"); pages.Refresh(false); }
                if (step == "inbox") pages.Inbox(1);
                if (step == "tomorrow-inbox") { pages.Ahead = 1; pages.Go("today"); }
                pages.UpdateLayout(); Shot(step, pages);
            }
            At("2026-12-11T17:30:00");
            var wkp = new Engine(Demo.Week(), null); int np = 0;
            foreach (var day in wkp.D.blocks.Where(b => b.IsFocus() && string.CompareOrdinal(b.date, "2026-12-07") >= 0).GroupBy(b => b.date)) if (np++ != 2) day.First().pauses.Add(new TimeSpanRecord { start = day.Key + "T10:00:00", end = day.Key + "T10:" + (12 + 9 * np) + ":00" });
            Shot("stats-paused", Open(wkp, v => { v.Go("stats"); Click(Button(v, "Focus time") ?? Word(v, "Focus time")); }));

            // Awkward days.
            At("2026-12-10T10:20:00");
            string t = Clock.Today;
            var odd = new Data();
            odd.blocks.Add(Demo.Make(t, Kind.Event, "Stand-up", null, 540, 15, 0, 0, 0, Status.Planned, 0));
            odd.blocks.Add(Demo.Make(t, Kind.Event, "Quick sync", null, 555, 5, 0, 0, 0, Status.Planned, 0));
            odd.blocks.Add(Demo.Make(t, Kind.Event, "Quarterly planning with the whole product organisation and guests", null, 600, 60, 0, 0, 0, Status.Planned, 0));
            odd.blocks.Add(Demo.Make(t, Kind.Event, "Interview", null, 630, 45, 0, 0, 0, Status.Planned, 0));
            odd.blocks.Add(Demo.Make(t, Kind.Focus, "Write the very long title of a task that nobody could ever read in one go, part two", "Client deliverable", 680, 20, 1, 25, 5, Status.Finished, 12));
            odd.blocks.Add(Demo.Make(t, Kind.Focus, "Write the very long title of a task that nobody could ever read in one go", "Client deliverable", 705, 40, 1, 25, 5, Status.Planned, 0));
            odd.blocks.Add(Demo.Make(t, Kind.Focus, "Twelve sessions", "Building", 750, 490, 12, 25, 5, Status.Planned, 0));
            var oddE = new Engine(odd, null);
            Shot("odd-today", Open(oddE, v => v.Go("today")));
            Shot("odd-now", Open(oddE, v => { }));
            var pickE = new Engine(Demo.Today(), null); At("2026-12-10T11:59:18");
            pickE.D.blocks[6].note = "From the Acme thread: they want the mobile flow first."; pickE.D.blocks[6].link = "https://example.com";
            var pick = Open(pickE, v => v.Go("today"));
            Click(((TodayPage)pick.Current).CardOf(pickE.D.blocks[6]));
            pick.UpdateLayout(); Shot("picked", pick);
            var drag = Open(pickE, v => v.Go("today"));
            var dp = (TodayPage)drag.Current; dp.Lift(pickE.D.blocks[7], dp.CardOf(pickE.D.blocks[7])); dp.Drag(dp.TopOf(975));
            Shot("dragging", drag);
            var undo = Open(pickE, v => v.Go("today")); pickE.Remove(pickE.D.blocks[7]); undo.Refresh(false);
            Shot("undo", undo);
            var alerts = new Canvas();
            int ai = 0;
            foreach (var s in new[] { "Break", "Focus", "Over estimate" }) { var v = new IslandView(State(s)); v.Alert(); U.Put(alerts, v, 20, 20 + 80 * ai++); }
            var lows = new StackPanel();
            foreach (var s in new[] { "Focus", "Break", "Over estimate", "Day done", "Next", "Nothing" })
                foreach (bool says in new[] { false, true })
                {
                    Engine st;
                    if (s == "Next" || s == "Nothing") { At("2026-12-10T12:50:00"); st = Until18(); if (s == "Next") { var nb = Task(st, "Prototype review", 2); nb.start = 900; } }
                    else st = State(s);
                    var v = new IslandView(st); v.Stand(48, 48); if (says) v.Alert();
                    lows.Children.Add(new Border { Child = v, Height = 48, Margin = new Thickness(0, 0, 0, says ? 14 : 2), Background = U.B(Bar()) });
                }
            Shot("announcements", lows, 340, 680, "#b9c6d8");
            var bars = new StackPanel();
            foreach (var s in new[] { "Focus", "Paused", "Break", "Over estimate", "Finished early", "Day done", "Idle", "Reactive", "Empty", "Evening" })
            {
                {
                    Engine st;
                    if (s == "Idle" || s == "Reactive" || s == "Empty" || s == "Evening")
                    {
                        At(s == "Evening" ? "2026-12-10T18:30:00" : "2026-12-10T12:50:00"); st = Until18();
                        if (s == "Idle") Task(st, "Customer interview synthesis", 3);
                        if (s == "Reactive") st.Add(new Block { kind = Kind.Reactive, title = "Email and calls", len = 30, date = Clock.Today }, 900);
                    }
                    else st = State(s);
                    var v = new IslandView(st); v.Stand(48, 48);
                    bars.Children.Add(new Border { Child = v, Width = 340, Height = 48, ClipToBounds = true, Background = U.B(Bar()), Margin = new Thickness(0, 0, 0, 2) });
                }
            }
            Shot("taskbar", bars, 340, 500);
            At("2026-12-10T12:50:00");
            foreach (var pg in new[] { "now", "today", "week", "stats" })
            {
                var v = new IslandView(Until18()); v.Stand(800, 48); v.MaxPanel = 720; v.Go(pg); v.SetOpen(true, false);
                var desk = new Grid { Background = U.B("#b9c6d8") }; desk.Children.Add(new Border { Height = 48, VerticalAlignment = VerticalAlignment.Bottom, Background = U.B(Bar()) }); desk.Children.Add(v);
                Shot("taskbar-" + pg, desk, 720, 800);
            }
            var busy = new IslandView(State("Focus")); busy.Stand(800, 48); busy.SetOpen(true, false);
            var busyDesk = new Grid { Background = U.B("#b9c6d8") }; busyDesk.Children.Add(new Border { Height = 48, VerticalAlignment = VerticalAlignment.Bottom, Background = U.B(Bar()) }); busyDesk.Children.Add(busy);
            Shot("taskbar-focus", busyDesk, 720, 800);
            var moved = new IslandView(State("Focus")); moved.Stand(700, 48); moved.Hang(); moved.SetOpen(true, false); Shot("moved-top", moved);
            var back = new IslandView(State("Focus")); back.Stand(800, 48); back.Hang(); back.Stand(800, 48); back.SetOpen(true, false); Shot("moved-back", new Border { Child = back, Background = U.B("#c8ccd4") }, 720, 800);
            var react = New(); react.Add(new Block { kind = Kind.Reactive, title = "Email and calls", len = 30, date = Clock.Today }, -1); var rv = new IslandView(react); rv.SetOpen(true, false); U.Put(alerts, rv, 20, 280);
            var waits = New(); waits.D.blocks.Add(new Block { id = "i", date = Clock.Today, title = "Call Sam", kind = Kind.Focus, status = Status.Inbox }); var wv = new IslandView(waits); wv.SetOpen(true, false); U.Put(alerts, wv, 20, 560);
            Shot("alerts", alerts, 720, 820);

            var sheet = new Canvas();
            var states = new[] { "Focus", "Paused", "Break", "Over estimate", "Finished early", "Day done", "Idle", "Empty" };
            for (int i = 0; i < states.Length; i++)
                foreach (bool open in new[] { false, true })
                {
                    Engine st;
                    if (i < 6) st = State(states[i]); else { st = New(); if (i == 6) Task(st, "Customer interview synthesis", 3); }
                    var v = new IslandView(st);
                    v.SetOpen(open, false);
                    U.Put(sheet, v, -100 + 440 * (i % 4), 40 + 420 * (i / 4) + (open ? 60 : 0));
                }
            Shot("island-states", sheet, 1780, 860);
        }

        static string Bar() { return C.Dark ? "#202020" : "#eeeeee"; }

        /// <summary>An empty plan, at the time it is.</summary>
        static Engine New0() { return new Engine(new Data(), null); }
        /// <summary>The same, with a finish time.</summary>
        static Engine Until18() { var e = New0(); e.D.ends["2026-12-10"] = 1080; return e; }

        static IslandView Open(Engine e, Action<IslandView> page)
        {
            var v = new IslandView(e);
            page(v);
            v.SetOpen(true, false);
            return v;
        }

        static void Shot(string name, IslandView v) { v.Margin = new Thickness(0, 16, 0, 0); Shot(name, v, 720, 820); }
        static void Shot(string name, UIElement el, double w, double h) { Shot(name, el, w, h, "#e4e4e7"); }

        static Engine State(string s)
        {
            At("2026-12-10T11:59:18");
            var e = new Engine(Demo.Today(), null);
            var b = e.Current;
            if (s == "Paused") { e.Toggle(); now = now.AddSeconds(252); }
            if (s == "Break") { e.R.phase = "break"; e.R.remaining = 192; e.R.total = 300; b.doneSessions = 2; now = now.AddSeconds(0); }
            if (s == "Over estimate") { e.R.session = 4; e.R.remaining = 1100; b.doneSessions = 3; b.focusSec = 75 * 60 + 400; }
            if (s == "Finished early") { b.focusSec = 60 * 60; e.R.remaining = 900; e.Finish(b); }
            if (s == "Day done")
            {
                b.focusSec = 75 * 60; e.Finish(b);
                foreach (var t in Planner.Tasks(e.D, Clock.Today))
                {
                    if (t.title == "Plan tomorrow") t.status = Status.Carried;
                    else if (t.Open()) { t.status = Status.Finished; t.doneSessions = t.sessions; t.focusSec = t.EstimateMin() * 60; }
                }
                e.R.phase = "idle"; e.R.blockId = null;
            }
            return e;
        }

        static void Shot(string name, UIElement el, double w, double h, string bg)
        {
            var host = new Border { Width = w, Height = h, Background = U.B(bg), Child = el };
            host.Measure(new Size(w, h));
            host.Arrange(new Rect(0, 0, w, h));
            host.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(new Action(delegate { }), DispatcherPriority.ApplicationIdle);
            host.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
            bmp.Render(host);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(Path.Combine(dir, mark + name + ".png"))) png.Save(f);
            host.Child = null;
        }
    }
}
