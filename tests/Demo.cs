using System;
using System.Linq;

namespace FocusPlanner
{
    /// <summary>The design's sample day and week, so the views can be compared with the artboards.</summary>
    public static class Demo
    {
        static int n;

        public static Block Make(string date, string kind, string title, string type, int start, int len, int sessions, int work, int rest, string status, double actualMin)
        {
            var b = new Block { id = "d" + n++, date = date, kind = kind, title = title, type = type, start = start, len = len, sessions = sessions, work = work, rest = rest, status = status, focusSec = actualMin * 60 };
            b.taskId = b.id;
            if (status == Status.Finished) b.doneSessions = sessions;
            if (status == Status.Finished || status == Status.Active) b.startedAt = date + "T09:00:00";
            return b;
        }

        public static Data Today()
        {
            string t = "2026-12-10";
            var d = new Data();
            d.ends[t] = 18 * 60;
            d.blocks.Add(Make(t, Kind.Reactive, "Inbox and messages", null, 540, 30, 0, 0, 0, Status.Finished, 0));
            d.blocks.Add(Make(t, Kind.Focus, "Weekly plan check", "Planning", 570, 30, 1, 25, 5, Status.Finished, 30));
            d.blocks.Add(Make(t, Kind.Focus, "Write proposal draft", "Writing", 600, 60, 2, 25, 5, Status.Finished, 40));
            var now = Make(t, Kind.Focus, "Customer interview synthesis", "Research", 660, 90, 3, 25, 5, Status.Active, 25 + 9.3);
            now.doneSessions = 1;
            d.blocks.Add(now);
            d.blocks.Add(Make(t, Kind.Rest, "Lunch", null, 750, 55, 0, 0, 0, Status.Planned, 0));
            d.blocks.Add(Make(t, Kind.Reactive, "Email and calls", null, 840, 30, 0, 0, 0, Status.Planned, 0));
            d.blocks.Add(Make(t, Kind.Focus, "Prototype review", "Building", 870, 120, 2, 50, 10, Status.Planned, 0));
            d.blocks.Add(Make(t, Kind.Focus, "Plan tomorrow", "Planning", 990, 30, 1, 25, 5, Status.Planned, 0));
            d.run = new Run { phase = "focus", mode = "task", blockId = now.id, running = true, remaining = 942, total = 1500, session = 2, work = 25, rest = 5 };
            return d;
        }

        static void Done(Data d, string date, string type, int est, int act)
        {
            d.blocks.Add(Make(date, Kind.Focus, type, type, 540 + 60 * (d.blocks.Count % 8), 30, est / 5, 5, 1, Status.Finished, act));
        }

        public static Data Week()
        {
            var d = new Data();
            string m = "2026-12-07", u = "2026-12-08", w = "2026-12-09", h = "2026-12-10", f = "2026-12-11";
            Done(d, m, "Client deliverable", 120, 140); Done(d, m, "Research", 100, 110); Done(d, m, "Writing", 20, 20);
            Done(d, u, "Building", 100, 100); Done(d, u, "Admin", 25, 13); Done(d, u, "Admin", 25, 13); Done(d, u, "Admin", 25, 14); Done(d, u, "Research", 35, 45);
            Done(d, w, "Writing", 130, 190); Done(d, w, "Research", 90, 95); Done(d, w, "Admin", 20, 15);
            Done(d, h, "Client deliverable", 100, 120); Done(d, h, "Writing", 50, 90); Done(d, h, "Admin", 30, 33); Done(d, h, "Client deliverable", 60, 45);
            Done(d, f, "Building", 100, 100); Done(d, f, "Client deliverable", 140, 190);
            foreach (var x in new[] { "2026-12-03", "2026-11-26", "2026-11-19" }) Done(d, x, "Writing", 100, 150);
            foreach (var x in new[] { "2026-12-02", "2026-11-25" }) Done(d, x, "Admin", 100, 70);
            d.blocks.Add(Make(w, Kind.Reactive, "Calls", null, 1005, 30, 0, 0, 0, Status.Carried, 0));
            d.blocks.Add(Make(h, Kind.Reactive, "Calls", null, 1005, 30, 0, 0, 0, Status.Carried, 0));
            d.blocks.Add(Make(h, Kind.Reactive, "Calls", null, 1005, 30, 0, 0, 0, Status.Abandoned, 0));
            for (int i = 0; i < 4; i++) d.blocks.Add(Make("2026-12-03", Kind.Reactive, "Calls", null, 1005, 30, 0, 0, 0, Status.Carried, 0));
            return d;
        }
    }
}
