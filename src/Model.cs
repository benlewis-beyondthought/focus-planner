using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace FocusPlanner
{
    /// <summary>The only source of "now", so tests can set the time.</summary>
    public static class Clock
    {
        public static Func<DateTime> Source = () => DateTime.Now;
        public static DateTime Now { get { return Source(); } }
        public static string Today { get { return Day(Now); } }
        public static string Day(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        public static string Stamp(DateTime d) { return d.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture); }
        public static DateTime Parse(string s) { return DateTime.Parse(s, CultureInfo.InvariantCulture); }
    }

    /// <summary>Buffer blocks are no longer planned: the kind stays for older plans.</summary>
    public static class Kind { public const string Focus = "focus", Reactive = "reactive", Rest = "rest", Buffer = "buffer", Event = "event"; }

    public static class Status
    {
        public const string Planned = "planned", Active = "active", Finished = "finished",
            Carried = "carried", Abandoned = "abandoned", Lapsed = "lapsed", Inbox = "inbox";
    }

    public class TimeSpanRecord { public string start; public string end; }

    /// <summary>A time block: calendar time reserved for one task or one type of work.</summary>
    public class Block
    {
        public string id, taskId, date, title, type, kind, status;
        public int start, len;                 // minutes from midnight, minutes
        public int sessions, work, rest;       // the estimate, and the interval used
        public int doneBefore;                 // sessions done on earlier days (carried-over task)
        public int doneSessions;               // sessions done in this block
        public double focusSec, priorSec;      // focused time here, and on earlier days
        public double correction;              // correction factor the estimate already includes
        public bool lowConfidence, placed;     // placed: a carried-over task that is planned again
        public string estimatedAt, startedAt, endedAt;
        public string note, link;              // what Claude noted about the task, and where it came from
        public string reason;                  // why it took much more or less time than estimated: null is not asked yet, "" is not answered
        public int? plannedStart;              // when it was planned to start, if it started at another time
        public string source;                  // the id of the calendar event an event block shows
        public List<TimeSpanRecord> pauses = new List<TimeSpanRecord>();
        public List<TimeSpanRecord> breaks = new List<TimeSpanRecord>();

        public int End() { return start + len; }
        public bool IsTask() { return kind == Kind.Focus || kind == Kind.Reactive; }
        public bool IsFocus() { return kind == Kind.Focus; }
        public bool Open() { return status == Status.Planned || status == Status.Active; }
        public bool Hidden() { return status == Status.Carried || status == Status.Abandoned || status == Status.Inbox; }
        public int SessionsHere() { return Math.Max(1, sessions - doneBefore); }
        public double EstimateMin() { return sessions * work; }
        public double ActualMin() { return (focusSec + priorSec) / 60.0; }
        /// <summary>Saved time and accuracy exist only for finished, estimated tasks with recorded focus time.</summary>
        public bool Measured() { return IsFocus() && status == Status.Finished && sessions > 0 && ActualMin() >= 0.5; }
        public double SavedMin() { return EstimateMin() - ActualMin(); }
        public double Accuracy() { return ActualMin() / EstimateMin(); }
    }

    /// <summary>Why a task missed its estimate. The user says it in one click, or tells Claude.</summary>
    public static class Why
    {
        public static readonly string[] Over = { "harder", "grew", "interrupted", "distracted" }, Under = { "easier", "smaller", "padded" };

        /// <summary>On a button, and in a list.</summary>
        public static string Label(string r)
        {
            switch (r)
            {
                case "harder": return "Harder"; case "grew": return "It grew"; case "interrupted": return "Interrupted"; case "distracted": return "Distracted";
                case "easier": return "Easier"; case "smaller": return "Less to do"; case "padded": return "Extra time added";
            }
            return r;
        }
    }

    /// <summary>A change to the plan that the plan itself no longer shows: "estimate", "moved", "removed" or "reopened".</summary>
    public class Change { public string at, what, id, title, from, to; }

    /// <summary>What is running right now.</summary>
    public class Run
    {
        public string phase = "idle";          // idle, focus, break
        public string mode = "task";           // task, finished, review
        public string blockId;
        public bool running, pulled;
        public double remaining, total;        // seconds in the current session or break
        public int session, work, rest, streak;
        public bool hold;                      // the user wants a pause when this break ends
        public string overAck;                 // block whose over-estimate prompt was answered
        public string savedAt;
    }

    public class Data
    {
        public int version = 1;
        public List<Block> blocks = new List<Block>();
        public List<Change> log = new List<Change>();
        public List<TimeSpanRecord> pauses = new List<TimeSpanRecord>();   // pauses that belong to no task: between tasks, or after one is finished
        public Run run = new Run();
        public Dictionary<string, double> corrections = new Dictionary<string, double>();
        public Dictionary<string, int> ends = new Dictionary<string, int>();       // when the user wants to stop, by date, in minutes; 0: no set time
        public Dictionary<string, int> usualEnds = new Dictionary<string, int>();  // the last choice for each weekday
        public List<string> sites = new List<string>();                    // the sites that the user calls a waste of time
        public Dictionary<string, Dictionary<string, double>> wasted = new Dictionary<string, Dictionary<string, double>>();   // the seconds on each, by date
        public bool sound = true, island = true;
        public bool top;                       // the user wants the island at the top of the screen, not in the taskbar
        public double barX;                    // how far along the taskbar it sits
        public double islandX;                 // how far the island sits from the centre of the screen
    }

    public class Store
    {
        readonly string dir, file;
        public Store(string dir) { this.dir = dir; file = Path.Combine(dir, "plan.json"); }
        public string Dir { get { return dir; } }

        public Data Load()
        {
            if (!File.Exists(file)) return new Data();
            try { return Parse(File.ReadAllText(file, Encoding.UTF8)); }
            catch (Exception ex)
            {
                // Never overwrite a file that could not be read: set it aside, then try the last good copy.
                Log("plan.json could not be read: " + ex.Message);
                File.Copy(file, Path.Combine(dir, "plan.unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json"), true);
                var copies = new List<string>();
                if (File.Exists(file + ".bak")) copies.Add(file + ".bak");
                copies.AddRange(Backups());
                foreach (string copy in copies)
                {
                    try { return Parse(File.ReadAllText(copy, Encoding.UTF8)); }
                    catch (Exception e2) { Log(Path.GetFileName(copy) + " could not be read: " + e2.Message); }
                }
                return new Data();
            }
        }

        public static Data Parse(string json)
        {
            var d = Json().Deserialize<Data>(json);
            if (d == null || d.blocks == null) throw new InvalidDataException("not a plan file");
            if (d.log == null) d.log = new List<Change>();
            if (d.pauses == null) d.pauses = new List<TimeSpanRecord>();
            if (d.sites == null) d.sites = new List<string>();
            if (d.wasted == null) d.wasted = new Dictionary<string, Dictionary<string, double>>();
            if (d.run == null) d.run = new Run();
            if (d.ends == null) d.ends = new Dictionary<string, int>();
            if (d.usualEnds == null) d.usualEnds = new Dictionary<string, int>();
            if (d.corrections == null) d.corrections = new Dictionary<string, double>();
            return d;
        }

        public static string ToJson(Data d) { return Json().Serialize(d); }

        const int KeepDays = 30;
        string backedUp;

        /// <summary>The daily copies, newest first.</summary>
        List<string> Backups()
        {
            string to = Path.Combine(dir, "backups");
            var all = Directory.Exists(to) ? new List<string>(Directory.GetFiles(to, "plan-*.json")) : new List<string>();
            all.Sort(StringComparer.OrdinalIgnoreCase);
            all.Reverse();
            return all;
        }

        /// <summary>Before the first change of a day, a copy of the plan as it was. The last 30 copies stay, and the first of every month.</summary>
        void Backup()
        {
            string day = Clock.Today;
            if (day == backedUp) return;
            backedUp = day;
            try
            {
                string to = Path.Combine(dir, "backups", "plan-" + day + ".json");
                if (!File.Exists(file) || File.Exists(to)) return;
                Parse(File.ReadAllText(file, Encoding.UTF8));      // A damaged plan is not worth a copy.
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(file, to);
                var all = Backups();
                for (int i = KeepDays; i < all.Count; i++)
                {
                    bool oldest = i == all.Count - 1 || Month(all[i + 1]) != Month(all[i]);
                    if (!oldest) File.Delete(all[i]);
                }
            }
            catch (Exception ex) { Log("daily copy failed: " + ex.Message); }
        }

        static string Month(string path) { string n = Path.GetFileName(path); return n.Length >= 12 ? n.Substring(5, 7) : n; }

        public void Save(Data d)
        {
            Backup();
            try
            {
                Directory.CreateDirectory(dir);
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, ToJson(d), new UTF8Encoding(false));
                if (File.Exists(file)) File.Replace(tmp, file, file + ".bak"); else File.Move(tmp, file);
            }
            catch (Exception ex) { Log("save failed: " + ex.Message); }
        }

        public void Log(string line)
        {
            try { Directory.CreateDirectory(dir); File.AppendAllText(Path.Combine(dir, "focus.log"), Clock.Stamp(DateTime.Now) + "  " + line + Environment.NewLine); }
            catch { }
        }

        public static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
    }
}
