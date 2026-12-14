using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

namespace FocusPlanner
{
    /// <summary>Knows whether the browser tab in front is one of the sites that the user calls a waste of time.
    /// It reads the address in the browser's address bar, compares it with the list, and forgets it. Nothing else is read, and no address is ever saved.</summary>
    public class SiteWatch
    {
        /// <summary>The site in front, as it is in the list, or null.</summary>
        public volatile string Site;

        /// <summary>Without a touch of the mouse or the keyboard for this long, nobody is there.</summary>
        const int AwaySeconds = 120;
        static readonly string[] Browsers = { "msedge", "chrome", "firefox", "brave", "opera", "vivaldi", "zen", "librewolf" };

        readonly Func<List<string>> sites;
        IntPtr window;
        AutomationElement box;      // the address bar of that window
        string host, titled;
        bool browser;
        DateTime search;            // when to look for the address bar again

        public SiteWatch(Func<List<string>> sites) { this.sites = sites; }

        public void Start()
        {
            var t = new Thread(delegate()
            {
                while (true)
                {
                    try { Site = Look(); }
                    catch { Site = null; box = null; }
                    Thread.Sleep(1000);
                }
            }) { IsBackground = true, Name = "Sites" };
            t.Start();
        }

        string Look()
        {
            var list = sites();
            if (list.Count == 0 || Away() > AwaySeconds) return null;
            var front = GetForegroundWindow();
            if (front == IntPtr.Zero) return null;
            if (front != window)
            {
                window = front; box = null; host = titled = null; search = DateTime.MinValue;
                uint pid;
                GetWindowThreadProcessId(front, out pid);
                using (var p = Process.GetProcessById((int)pid)) browser = Browsers.Contains(p.ProcessName.ToLowerInvariant());
            }
            if (!browser) return null;
            var title = new StringBuilder(512);
            GetWindowText(front, title, title.Capacity);
            string now = title.ToString(), address = Address(front);
            if (address != null) { host = Host(address); titled = now; }
            else if (now != titled) host = null;   // Not to be read, such as in full screen: it is the same page for as long as its title is the same.
            return Match(list, host);
        }

        /// <summary>What the address bar says, or null when it is hidden or being typed in.</summary>
        string Address(IntPtr front)
        {
            try
            {
                if (box == null)
                {
                    if (DateTime.UtcNow < search) return null;
                    search = DateTime.UtcNow.AddSeconds(5);
                    box = Bar(front);
                    if (box == null) return null;
                }
                return Read(box);
            }
            catch (ElementNotAvailableException) { box = null; return null; }
        }

        static string Read(AutomationElement bar)
        {
            if (bar.Current.HasKeyboardFocus) return null;
            return bar.GetCurrentPropertyValue(ValuePattern.ValueProperty) as string;
        }

        /// <summary>The address bar of a browser window: its first text field. The page itself is left alone.</summary>
        public static AutomationElement Bar(IntPtr window)
        {
            var walk = TreeWalker.ControlViewWalker;
            var todo = new Queue<AutomationElement>();
            todo.Enqueue(AutomationElement.FromHandle(window));
            for (int n = 0; todo.Count > 0 && n < 400; n++)
            {
                var el = todo.Dequeue();
                var type = el.Current.ControlType;
                if (type == ControlType.Document) continue;
                if (type == ControlType.Edit && (bool)el.GetCurrentPropertyValue(AutomationElement.IsValuePatternAvailableProperty)) return el;
                for (var c = walk.GetFirstChild(el); c != null; c = walk.GetNextSibling(c)) todo.Enqueue(c);
            }
            return null;
        }

        /// <summary>The site in an address: "x.com" in "https://www.x.com/home". Null when there is none.</summary>
        public static string Host(string address)
        {
            if (address == null) return null;
            var m = Regex.Match(address.Trim().ToLowerInvariant(), @"^(?:https?://)?(?:www\.)?([\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+)(?::\d+)?(?:[/?#].*)?$");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>The site in the list that a host belongs to: "mobile.x.com" belongs to "x.com", and "netflix.com" does not.</summary>
        public static string Match(IEnumerable<string> list, string host)
        {
            return host == null ? null : list.FirstOrDefault(s => host == s || host.EndsWith("." + s, StringComparison.Ordinal));
        }

        static double Away()
        {
            var i = new LastInput { size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.time) / 1000.0 : 0;
        }

        struct LastInput { public uint size, time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
    }
}
