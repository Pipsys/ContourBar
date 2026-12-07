using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace ContourBar
{
    internal static class Native
    {
        internal const int RegionError = 0;
        internal const int RegionUnion = 2;
        internal const uint AppBarGetState = 4;
        internal const int AppBarAutoHide = 1;
        internal const uint SystemForeground = 0x0003;
        internal const uint ObjectShow = 0x8002;
        internal const uint ObjectHide = 0x8003;
        internal const uint ObjectLocationChange = 0x800B;
        internal const uint WinEventSkipOwnProcess = 2;
        internal const uint RootWindow = 2;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            public int Left, Top, Right, Bottom;

            internal Rectangle ToRectangle()
            {
                return Rectangle.FromLTRB(Left, Top, Right, Bottom);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct AppBarData
        {
            public int Size;
            public IntPtr Window;
            public uint CallbackMessage, Edge;
            public Rect Bounds;
            public IntPtr Parameter;
        }

        internal delegate void WinEventCallback(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId,
            uint threadId, uint time);

        [DllImport("user32.dll")]
        internal static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventCallback callback,
            uint processId, uint threadId, uint flags);

        [DllImport("user32.dll")]
        internal static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll")]
        internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        internal static extern bool IsHungAppWindow(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern bool GetCursorPos(out Point point);

        [DllImport("user32.dll")]
        internal static extern bool GetWindowRect(IntPtr window, out Rect bounds);

        [DllImport("user32.dll")]
        internal static extern uint GetDpiForWindow(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);

        [DllImport("user32.dll")]
        internal static extern int GetWindowRgn(IntPtr window, IntPtr region);

        [DllImport("user32.dll")]
        internal static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);

        [DllImport("gdi32.dll")]
        internal static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

        [DllImport("gdi32.dll")]
        internal static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

        [DllImport("gdi32.dll")]
        internal static extern int CombineRgn(IntPtr target, IntPtr first, IntPtr second, int operation);

        [DllImport("gdi32.dll")]
        internal static extern bool EqualRgn(IntPtr first, IntPtr second);

        [DllImport("gdi32.dll")]
        internal static extern bool DeleteObject(IntPtr handle);

        [DllImport("shell32.dll")]
        internal static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);

        internal static bool AutoHideEnabled()
        {
            var data = new AppBarData { Size = Marshal.SizeOf(typeof(AppBarData)) };
            return (SHAppBarMessage(AppBarGetState, ref data).ToUInt64() & AppBarAutoHide) != 0;
        }

        internal static bool IsMaximizedWindow(IntPtr window)
        {
            return IsZoomed(window) && !IsIconic(window);
        }

        internal static uint ForegroundProcessId()
        {
            uint processId;
            GetWindowThreadProcessId(GetForegroundWindow(), out processId);
            return processId;
        }

        internal static bool IsStartOrSearchProcess(uint processId)
        {
            if (processId == 0)
                return false;

            try
            {
                using (Process process = Process.GetProcessById((int)processId))
                {
                    string name = process.ProcessName;
                    return string.Equals(name, "SearchHost", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        internal static bool IsPointerInside(Rectangle bounds)
        {
            Point point;
            return GetCursorPos(out point) && bounds.Contains(point);
        }
    }
}
