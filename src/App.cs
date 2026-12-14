using System;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Focus Planner")]
[assembly: AssemblyProduct("Focus Planner")]
[assembly: AssemblyDescription("Time blocks with focus sessions")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace FocusPlanner
{
    public class App : Application
    {
        public static bool Quitting;
        /// <summary>A test copy: it stays off the screen, so that it never lies over the real island.</summary>
        public static bool Aside;
        Store store;
        Engine engine;
        IslandWindow island;
        PipeServer pipe;
        Forms.NotifyIcon tray;

        [STAThread]
        public static void Main(string[] args)
        {
            string dir = PipeName.DefaultData;
            Aside = Array.IndexOf(args, "--aside") >= 0;
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "--data") dir = System.IO.Path.GetFullPath(args[i + 1]);

            // One running copy per data folder: starting it again opens the island.
            bool first;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, PipeName.For(dir) + "-open", out first))
            {
                if (!first) { signal.Set(); return; }
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown, store = new Store(dir) };
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs a) { app.store.Log("error: " + a.Exception); a.Handled = true; };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs a) { app.store.Log("fatal: " + a.ExceptionObject); };
                app.Startup += delegate { app.Begin(signal, dir); };
                app.Run();
            }
        }

        void Begin(EventWaitHandle signal, string dir)
        {
            U.Dress(Taskbar.Find().Dark);
            engine = new Engine(store.Load(), store);
            island = new IslandWindow(engine);
            island.View.Menu = Menu;
            if (engine.D.island) island.Show();
            if (!Aside) Tray();

            engine.Changed += delegate
            {
                island.View.Refresh(true);
                if (tray != null) tray.Text = TrayText();
            };
            engine.PhaseEnded += delegate
            {
                if (engine.D.sound && !Aside) Chime.Play(engine.R.phase == "break");
                if (engine.D.island) island.View.Alert();
            };
            // A test copy leaves the user's browser alone.
            var watch = new SiteWatch(() => engine.D.sites);
            if (!Aside) watch.Start();
            var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += delegate
            {
                engine.Waste(watch.Site);
                engine.Tick();
                island.MakeRoom();
                // The next tick comes just as the clock turns, so that every second looks equally long.
                double left = engine.R.remaining;
                timer.Interval = TimeSpan.FromMilliseconds(engine.R.phase == "idle" || engine.Paused ? 500 : Math.Max(60, (left - Math.Floor(left)) * 1000 + 8));
            };
            timer.Start();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { Dispatcher.BeginInvoke(new Action(island.Place)); };
            ThreadPool.RegisterWaitForSingleObject(signal, delegate { Dispatcher.BeginInvoke(new Action(delegate { Open("now"); })); }, null, Timeout.Infinite, false);
            SessionEnding += delegate { engine.Save(); };

            // Claude plans through this: a pipe that only this Windows user can open.
            pipe = new PipeServer(PipeName.For(dir), line => (string)Dispatcher.Invoke(new Func<string>(() => Api.Answer(engine, line))), store.Log);
            pipe.Start();
        }

        void Open(string page)
        {
            if (!engine.D.island) { engine.D.island = true; engine.Save(); }
            island.Open(page);
        }

        ContextMenu Menu()
        {
            var m = new ContextMenu();
            bool left = Planner.Unfinished(engine.D, Clock.Today).Count > 0, resting = engine.R.phase == "break";
            if (left || engine.R.phase != "idle" || engine.AnyPause)
                m.Items.Add(U.Item(resting ? engine.R.hold ? "Don't pause after the break" : "Pause after the break" : engine.AnyPause ? "Resume" : "Pause", engine.Toggle));
            if (left) m.Items.Add(U.Item("End the day…", EndDay));
            if (m.Items.Count > 0) m.Items.Add(new Separator());
            m.Items.Add(U.Item("Time wasted…", Sites));
            m.Items.Add(U.Item(engine.D.sound ? "Turn sound off" : "Turn sound on", ToggleSound));
            if (!engine.D.top) m.Items.Add(U.Item("Move to the top of the screen", Move));
            else if (IslandWindow.Room) m.Items.Add(U.Item("Move to the taskbar", Move));
            m.Items.Add(U.Item(engine.D.island ? "Hide Focus" : "Show Focus", ToggleIsland));
            m.Items.Add(U.Item("Quit Focus", Quit));
            return m;
        }

        void Tray()
        {
            System.Drawing.Icon icon;
            try { icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); }
            catch { icon = System.Drawing.SystemIcons.Application; }
            tray = new Forms.NotifyIcon { Icon = icon, Text = TrayText(), Visible = true };
            tray.MouseUp += delegate(object s, Forms.MouseEventArgs b)
            {
                if (b.Button == Forms.MouseButtons.Left)
                {
                    // The click itself has just closed an open island: that is all it should do.
                    if (island.View.IsOpen || (DateTime.UtcNow - island.View.ClosedAt).TotalMilliseconds < 400) island.View.SetOpen(false, true);
                    else Open("now");
                }
                else if (b.Button == Forms.MouseButtons.Right) TrayMenu();
            };
        }

        /// <summary>The same menu as on the island. It takes the focus, so that a click elsewhere closes it.</summary>
        void TrayMenu()
        {
            var m = Menu();
            m.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            m.Opened += delegate
            {
                var src = PresentationSource.FromVisual(m) as System.Windows.Interop.HwndSource;
                if (src != null) SetForegroundWindow(src.Handle);
            };
            m.IsOpen = true;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

        string TrayText()
        {
            var r = engine.R; var b = engine.Current;
            string t = engine.AnyPause ? "Focus: paused for " + Fmt.Timer(engine.PausedFor) : r.phase == "break" ? "Focus: break, " + Fmt.Clock(r.remaining) + " left" : r.phase == "focus" && b != null ? b.title + ", " + Fmt.Clock(r.remaining) + " left" : "Focus";
            return t.Length > 63 ? t.Substring(0, 60) + "..." : t;
        }

        void ToggleSound() { engine.D.sound = !engine.D.sound; engine.Bump(); }

        void Move()
        {
            island.View.SetOpen(false, false);
            engine.D.top = !engine.D.top;
            engine.Save();
            island.Place();
        }

        void ToggleIsland()
        {
            engine.D.island = !engine.D.island;
            engine.Save();
            if (engine.D.island) { island.Show(); island.Place(); } else island.Hide();
        }

        void Sites()
        {
            island.Activate();
            island.View.Sites();
            island.View.SetOpen(true, true);
        }

        void EndDay()
        {
            island.Activate();
            island.View.EndDay();
            island.View.SetOpen(true, true);
        }

        void Quit()
        {
            Quitting = true;
            engine.Save();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            Shutdown();
        }
    }
}
