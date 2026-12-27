using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HeyPC
{
    /// <summary>The windows of other programs.</summary>
    static class Desktop
    {
        delegate bool Each(IntPtr window, IntPtr extra);
        [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr extra);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr window, ref Placement placement);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr window, ref Placement placement);

        [StructLayout(LayoutKind.Sequential)]
        struct Placement
        {
            public int Length, Flags, Show;
            public int MinX, MinY, MaxX, MaxY, Left, Top, Right, Bottom;
        }
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, uint data, UIntPtr extra);

        /// <summary>
        /// Not with ShowWindow: programs that animate minimizing hook it inside our process, and one of them
        /// crashed there with a window that is not ours. This leaves the work to the program that owns it.
        /// </summary>
        static void Show(IntPtr window, int how)
        {
            var p = new Placement { Length = Marshal.SizeOf(typeof(Placement)) };
            if (!GetWindowPlacement(window, ref p)) return;
            bool maximized = (p.Flags & 2) != 0;
            p.Show = how == 9 && maximized ? 3 : how;
            p.Flags |= 4; // do not wait for the other program
            SetWindowPlacement(window, ref p);
            for (int i = 0; i < 20 && IsIconic(window) != (how == 7); i++) Thread.Sleep(25);
        }

        public static IntPtr Front { get { return GetForegroundWindow(); } }

        public static string Title(IntPtr window)
        {
            var text = new StringBuilder(500);
            GetWindowText(window, text, text.Capacity);
            return text.ToString();
        }

        /// <summary>Name of the program a window belongs to, or "".</summary>
        public static string ProcessOf(IntPtr window)
        {
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName; }
            catch (ArgumentException) { return ""; }
        }

        /// <summary>The first window of a program whose title fits, minimized ones included, or zero.</summary>
        public static IntPtr Find(string process, Func<string, bool> title)
        {
            var ids = new HashSet<uint>();
            foreach (Process p in Process.GetProcessesByName(process)) using (p) ids.Add((uint)p.Id);
            IntPtr found = IntPtr.Zero;
            if (ids.Count > 0) EnumWindows((window, extra) =>
            {
                uint pid;
                GetWindowThreadProcessId(window, out pid);
                if (!ids.Contains(pid) || !IsWindowVisible(window) || !title(Title(window))) return true;
                found = window;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>A minimized window draws nothing, so its buttons do not work. This shows it without taking the focus.</summary>
        public static bool ShowQuietly(IntPtr window)
        {
            if (!IsIconic(window)) return false;
            Show(window, 4);
            return true;
        }

        public static void MinimizeQuietly(IntPtr window)
        {
            Show(window, 7);
        }

        public static bool BringToFront(IntPtr window)
        {
            if (IsIconic(window)) Show(window, 9);
            for (int i = 0; i < 10 && Front != window; i++)
            {
                // Windows allows this only to the program with the last input. A mouse move by nothing counts.
                mouse_event(1, 0, 0, 0, UIntPtr.Zero);
                SetForegroundWindow(window);
                Thread.Sleep(100);
            }
            return Front == window;
        }
    }
}
