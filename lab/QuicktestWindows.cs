using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HskLab
{
    public static class QuicktestWindows
    {
        private const uint DefaultToPrimary = 1;
        private const int ExtendedFrameBounds = 9;
        private const uint PositionFlags = 0x0004 | 0x0010 | 0x0200 | 0x4000; // No Z order, activation, or owner change. Queue the move asynchronously.

        [StructLayout(LayoutKind.Sequential)]
        private struct Point
        {
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Bounds
        {
            public int Left, Top, Right, Bottom;

            public Bounds(int left, int top, int right, int bottom)
            {
                Left = left;
                Top = top;
                Right = right;
                Bottom = bottom;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public Bounds Monitor, WorkArea;
            public uint Flags;
        }

        private delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        public sealed class ProcessIdentity
        {
            public int Id { get; private set; }
            public long StartTicks { get; private set; }

            internal ProcessIdentity(int id, long startTicks)
            {
                Id = id;
                StartTicks = startTicks;
            }
        }

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int length);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(Point point, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Bounds bounds, int size);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        public static ProcessIdentity ReadIdentity(string record, string token)
        {
            if (string.IsNullOrEmpty(record) || string.IsNullOrEmpty(token))
                return null;

            string[] fields = record.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            int id;
            long startTicks;
            if (fields.Length != 3 || !string.Equals(fields[0], token, StringComparison.Ordinal) ||
                !int.TryParse(fields[1], out id) || id <= 0 ||
                !long.TryParse(fields[2], out startTicks) || startTicks <= 0)
                return null;
            return new ProcessIdentity(id, startTicks);
        }

        public static Bounds Half(Bounds workArea, bool rightHalf)
        {
            int divider = workArea.Left + (workArea.Right - workArea.Left) / 2;
            return rightHalf
                ? new Bounds(divider, workArea.Top, workArea.Right, workArea.Bottom)
                : new Bounds(workArea.Left, workArea.Top, divider, workArea.Bottom);
        }

        public static Bounds WithResizeBorders(Bounds desired, Bounds window, Bounds visible)
        {
            return new Bounds(
                desired.Left - Math.Max(0, visible.Left - window.Left),
                desired.Top - Math.Max(0, visible.Top - window.Top),
                desired.Right + Math.Max(0, window.Right - visible.Right),
                desired.Bottom + Math.Max(0, window.Bottom - visible.Bottom));
        }

        // Report success once the window reaches the requested position, including after a DPI or style change.
        public static bool Position(uint processId, bool rightHalf)
        {
            IntPtr window = FindGameWindow(processId);
            if (window == IntPtr.Zero)
                return false;

            IntPtr previousDpi = IntPtr.Zero;
            try
            {
                previousDpi = SetThreadDpiAwarenessContext(new IntPtr(-4)); // Per-monitor DPI aware v2.
            }
            catch (EntryPointNotFoundException)
            {
                // Older Windows uses the launcher's DPI context for all User32 coordinates.
            }

            try
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                var primary = MonitorFromPoint(new Point(), DefaultToPrimary);
                Bounds outer;
                if (!GetMonitorInfo(primary, ref info) || !GetWindowRect(window, out outer))
                    return false;

                Bounds expected = Half(info.WorkArea, rightHalf);
                Bounds visible;
                if (previousDpi != IntPtr.Zero &&
                    DwmGetWindowAttribute(window, ExtendedFrameBounds, out visible, Marshal.SizeOf(typeof(Bounds))) == 0 &&
                    visible.Right > visible.Left && visible.Bottom > visible.Top)
                {
                    expected = WithResizeBorders(expected, outer, visible);
                }

                if (outer.Left == expected.Left && outer.Top == expected.Top &&
                    outer.Right == expected.Right && outer.Bottom == expected.Bottom)
                    return true;

                SetWindowPos(window, IntPtr.Zero, expected.Left, expected.Top,
                    expected.Right - expected.Left, expected.Bottom - expected.Top, PositionFlags);
                return false;
            }
            finally
            {
                if (previousDpi != IntPtr.Zero)
                    SetThreadDpiAwarenessContext(previousDpi);
            }
        }

        private static IntPtr FindGameWindow(uint processId)
        {
            IntPtr gameWindow = IntPtr.Zero;
            EnumWindows((window, ignored) =>
            {
                uint owner;
                GetWindowThreadProcessId(window, out owner);
                if (owner != processId || !IsWindowVisible(window) || IsIconic(window))
                    return true;

                var name = new StringBuilder(64);
                GetClassName(window, name, name.Capacity);
                if (!string.Equals(name.ToString(), "UnityWndClass", StringComparison.Ordinal))
                    return true;

                gameWindow = window;
                return false;
            }, IntPtr.Zero);
            return gameWindow;
        }
    }
}
