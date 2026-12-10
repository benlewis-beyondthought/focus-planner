using System;
using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Win32;

namespace FocusPlanner
{
    /// <summary>The taskbar of the main screen, and the empty space at its left. Windows has no way to put an app inside it, so the island floats above.</summary>
    public struct Taskbar
    {
        public double Left, Top, Height;
        /// <summary>How far the island can slide along the empty space: 0 when there is no room for it.</summary>
        public double Free;
        /// <summary>Windows draws it dark.</summary>
        public bool Dark;

        /// <summary>The widest pill, with room around it.</summary>
        const double Need = 360;

        public static IntPtr Handle { get { return FindWindow("Shell_TrayWnd", null); } }
        static Taskbar last;

        public static Taskbar Find()
        {
            var h = Handle;
            Box r, start;
            // Windows Explorer is starting again: the taskbar will soon be back.
            if (h == IntPtr.Zero || !GetWindowRect(h, out r)) return last;
            var screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            double k = SystemParameters.PrimaryScreenHeight / screen.Height;
            var all = new AppBar { size = Marshal.SizeOf(typeof(AppBar)) };
            bool hides = ((int)SHAppBarMessage(4, ref all) & 1) != 0;
            // The start button's window is there, unseen, and as wide as the real button.
            var button = FindWindowEx(h, IntPtr.Zero, "Start", null);
            int edge = button != IntPtr.Zero && GetWindowRect(button, out start) ? start.left : screen.Left;
            bool corner = !hides && Setting("TaskbarAl", 1) == 1 && Setting("TaskbarDa", 1) == 0;
            last = At(screen, System.Drawing.Rectangle.FromLTRB(r.left, r.top, r.right, r.bottom), edge, corner, k);
            var light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 1);
            last.Dark = light is int && (int)light == 0;
            return last;
        }

        /// <param name="start">Where the start button begins.</param>
        /// <param name="corner">The taskbar is always in sight, its icons are centred, and the weather is off. (The weather is on unless it was turned off.)</param>
        public static Taskbar At(System.Drawing.Rectangle screen, System.Drawing.Rectangle bar, int start, bool corner, double scale)
        {
            var t = new Taskbar { Left = screen.Left * scale, Top = bar.Top * scale, Height = bar.Height * scale };
            double room = (start - screen.Left) * scale - Need;
            if (corner && room > 0 && bar.Left == screen.Left && bar.Bottom == screen.Bottom && t.Height >= 40 && t.Height <= 80) t.Free = room;
            return t;
        }

        public bool Same(Taskbar o) { return Left == o.Left && Top == o.Top && Height == o.Height && Free == o.Free && Dark == o.Dark; }

        static int Setting(string name, int otherwise)
        {
            var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", name, null);
            return v is int ? (int)v : otherwise;
        }

        struct Box { public int left, top, right, bottom; }
        struct AppBar { public int size; public IntPtr h; public uint msg, edge; public Box box; public IntPtr l; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box r);
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(int msg, ref AppBar data);
    }
}
