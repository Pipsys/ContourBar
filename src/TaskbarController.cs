using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace ContourBar
{
    internal struct TaskbarAppearance
    {
        internal readonly int CornerRadius;
        internal readonly int Height;
        internal readonly TaskbarBackdrop Backdrop;
        internal readonly bool StandardShape;
        internal readonly bool NormalWhenMaximized;

        internal TaskbarAppearance(int cornerRadius, int height, TaskbarBackdrop backdrop, bool standardShape, bool normalWhenMaximized)
        {
            CornerRadius = cornerRadius;
            Height = height;
            Backdrop = backdrop;
            StandardShape = standardShape;
            NormalWhenMaximized = normalWhenMaximized;
        }
    }

    internal sealed class TaskbarController : IDisposable
    {
        private readonly Dictionary<IntPtr, TaskbarRegion> taskbars = new Dictionary<IntPtr, TaskbarRegion>();
        private readonly HashSet<IntPtr> seen = new HashSet<IntPtr>();
        private readonly List<IntPtr> vanished = new List<IntPtr>();
        private readonly Action<string> log;
        private readonly TaskbarLayout taskbarLayout = new TaskbarLayout();
        private readonly TaskbarBackdropEffect backdrop;
        private uint foregroundProcessId;
        private bool foregroundIsFlyout;
        private bool maximizedOverride;
        private Point previousPointer;

        internal TaskbarController(Action<string> log, Action<TextId> backdropStatus)
        {
            this.log = log;
            backdrop = new TaskbarBackdropEffect(backdropStatus);
        }

        internal bool NeedsFollowUp { get { return taskbars.Values.Any(region => region.NeedsFollowUp); } }
        internal bool NeedsCleanup { get { return backdrop.NeedsCleanup || taskbars.Values.Any(region => region.IsApplied); } }

        private bool IsShellFlyout()
        {
            uint processId = Native.ForegroundProcessId();
            if (processId != foregroundProcessId)
            {
                foregroundProcessId = processId;
                foregroundIsFlyout = Native.IsStartOrSearchProcess(processId);
            }
            return foregroundIsFlyout;
        }

        internal void Refresh(bool active, TaskbarAppearance appearance, bool inBurst)
        {
            bool needsLayoutOrEffect = !appearance.StandardShape || appearance.Backdrop != TaskbarBackdrop.System;
            bool autoHide = active && needsLayoutOrEffect && Native.AutoHideEnabled();
            bool watchMaximized = active && !autoHide && needsLayoutOrEffect && appearance.NormalWhenMaximized;
            bool shellFlyout = active && !autoHide && (!appearance.StandardShape || watchMaximized) && IsShellFlyout();
            if (!watchMaximized)
                maximizedOverride = false;
            else if (!shellFlyout)
            {
                IntPtr foreground = Native.GetForegroundWindow();
                if (foreground != IntPtr.Zero)
                    maximizedOverride = Native.IsMaximizedWindow(foreground);
            }

            if (!active || autoHide || maximizedOverride || appearance.StandardShape)
            {
                backdrop.Update(active && !autoHide && !maximizedOverride ? appearance.Backdrop : TaskbarBackdrop.System,
                    keepRunner: maximizedOverride);
                string reason = !active ? "paused" : autoHide ? "system auto-hide" :
                    maximizedOverride ? "maximized window" : "standard shape";
                foreach (TaskbarRegion region in taskbars.Values)
                    region.Restore(reason);
                return;
            }

            Point pointer;
            bool pointerMoved = Native.GetCursorPos(out pointer) && pointer != previousPointer;
            if (pointerMoved)
                previousPointer = pointer;

            seen.Clear();
            IntPtr primary = Native.FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null);
            RefreshWindow(primary, true, shellFlyout, appearance, inBurst, pointerMoved, pointer);
            for (IntPtr window = IntPtr.Zero; ;)
            {
                window = Native.FindWindowEx(IntPtr.Zero, window, "Shell_SecondaryTrayWnd", null);
                if (window == IntPtr.Zero || seen.Contains(window))
                    break;
                RefreshWindow(window, false, shellFlyout, appearance, inBurst, pointerMoved, pointer);
            }

            vanished.Clear();
            foreach (IntPtr window in taskbars.Keys)
                if (!seen.Contains(window))
                    vanished.Add(window);
            foreach (IntPtr window in vanished)
            {
                TaskbarRegion region = taskbars[window];
                var name = new StringBuilder(64);
                Native.GetClassName(window, name, name.Capacity);
                uint process;
                Native.GetWindowThreadProcessId(window, out process);
                string windowClass = name.ToString();
                if (region.ProcessId == process &&
                    (windowClass == "Shell_TrayWnd" || windowClass == "Shell_SecondaryTrayWnd"))
                {
                    if (!Native.IsHungAppWindow(window))
                        Update(window, windowClass == "Shell_TrayWnd", shellFlyout, region, appearance, inBurst, pointerMoved, pointer);
                }
                else
                {
                    region.Dispose();
                    taskbars.Remove(window);
                }
            }
            if (taskbars.Count != 0)
                backdrop.Update(appearance.Backdrop, taskbars.Values.Any(region => region.IncludesTopEdge));
        }

        private void RefreshWindow(IntPtr window, bool primary, bool shellFlyout, TaskbarAppearance appearance,
            bool inBurst, bool pointerMoved, Point pointer)
        {
            if (window == IntPtr.Zero)
                return;

            seen.Add(window);
            uint process;
            Native.GetWindowThreadProcessId(window, out process);
            if (process == 0)
                return;

            TaskbarRegion region;
            if (!taskbars.TryGetValue(window, out region) || region.ProcessId != process)
            {
                if (region != null)
                    region.Dispose();
                region = new TaskbarRegion(window, process, log);
                taskbars[window] = region;
            }

            if (!Native.IsHungAppWindow(window))
                Update(window, primary, shellFlyout, region, appearance, inBurst, pointerMoved, pointer);
        }

        private void Update(IntPtr window, bool primary, bool shellFlyout, TaskbarRegion region, TaskbarAppearance appearance,
            bool inBurst, bool pointerMoved, Point pointer)
        {
            Native.Rect nativeBounds;
            if (!Native.GetWindowRect(window, out nativeBounds))
            {
                region.Restore("window unavailable");
                return;
            }

            Rectangle bounds = nativeBounds.ToRectangle();
            int dpi = (int)Native.GetDpiForWindow(window);
            if (dpi == 0 || bounds.Width < bounds.Height * 3 || bounds.Height < TaskbarLayout.Scale(20, dpi))
            {
                region.Restore("unsupported taskbar geometry");
                return;
            }

            // When a shell flyout opens its UIA provider can stop answering on the taskbar.
            if (shellFlyout || !Native.IsWindowVisible(window))
            {
                region.MeasurementUnavailable(bounds, dpi, shellFlyout, appearance);
                return;
            }

            if (!inBurst && !(pointerMoved && bounds.Contains(pointer)) && region.TryUseCachedLayout(bounds, dpi, appearance))
                return;

            Rectangle[] layout;
            try
            {
                layout = taskbarLayout.Measure(window, bounds, dpi, primary);
            }
            catch (COMException)
            {
                layout = null;
            }

            // UI Automation may report the old coordinates while Explorer moves or resizes the bar.
            Native.Rect measuredBounds;
            if (!Native.GetWindowRect(window, out measuredBounds) || measuredBounds.ToRectangle() != bounds ||
                Native.GetDpiForWindow(window) != dpi)
            {
                region.Restore("display geometry changed during measurement");
                return;
            }

            if (layout == null)
                region.MeasurementUnavailable(bounds, dpi, IsShellFlyout(), appearance);
            else
                region.Update(layout, bounds, dpi, appearance);
        }

        public void Dispose()
        {
            foreach (TaskbarRegion region in taskbars.Values)
                region.Dispose();
            taskbars.Clear();
            taskbarLayout.Dispose();
            backdrop.Dispose();
        }
    }

    internal sealed class TaskbarRegion : IDisposable
    {
        private const int MeasurementGraceMs = 12000;
        private const int FastMeasurementRetryMs = 650;
        private const int BackgroundMeasurementMs = 6000;
        private const int RegionCheckMs = 900;
        private const int ShrinkDelayMs = 360;
        private readonly IntPtr window;
        private readonly Action<string> log;
        private readonly Stopwatch missingMeasurement = new Stopwatch();
        private readonly Stopwatch shrinkDelay = new Stopwatch();
        private readonly Stopwatch regionCheck = new Stopwatch();
        private readonly Stopwatch measured = new Stopwatch();
        private IntPtr original;
        private Rectangle[] displayed, previous, pending;
        private Rectangle previousBounds;
        private Size originalSize;
        private int previousDpi;
        private int appliedRadius, appliedHeight;
        private bool shellFlyoutInterruptedMeasurement;

        internal uint ProcessId { get; private set; }
        internal bool IncludesTopEdge { get; private set; }
        internal bool IsApplied { get { return displayed != null; } }
        internal bool NeedsFollowUp
        {
            get { return pending != null || (missingMeasurement.IsRunning && !shellFlyoutInterruptedMeasurement &&
                missingMeasurement.ElapsedMilliseconds < FastMeasurementRetryMs); }
        }

        internal TaskbarRegion(IntPtr window, uint process, Action<string> log)
        {
            this.window = window;
            this.log = log;
            ProcessId = process;
        }

        internal void Update(Rectangle[] layout, Rectangle bounds, int dpi, TaskbarAppearance appearance)
        {
            if (displayed != null && !SameGeometry(bounds, dpi))
            {
                Restore("display geometry changed");
                if (displayed != null)
                    return;
            }

            if (missingMeasurement.IsRunning)
            {
                missingMeasurement.Reset();
                pending = null;
                shellFlyoutInterruptedMeasurement = false;
                log(string.Format("Taskbar {0:X}: measurement resumed", window.ToInt64()));
            }

            if (previous != null && !previous.SequenceEqual(layout) && ShrinksAnySegment(layout))
            {
                // Keep the old bounds through Explorer's icon slide. Use both sets if an edge also grows.
                if (pending == null || !pending.SequenceEqual(layout))
                {
                    pending = layout;
                    shrinkDelay.Restart();
                }
                if (shrinkDelay.ElapsedMilliseconds < ShrinkDelayMs)
                {
                    Rectangle[] transition = TaskbarLayout.MergeSegments(previous.Concat(layout).ToList(), 0);
                    Apply(transition, bounds, dpi, appearance);
                    return;
                }
            }

            pending = null;
            if (Apply(layout, bounds, dpi, appearance))
            {
                if (previous == null || !previous.SequenceEqual(layout))
                    log(string.Format("Taskbar {0:X}: {1}", window.ToInt64(), string.Join(" + ", layout)));
                previous = layout;
                previousBounds = bounds;
                previousDpi = dpi;
                measured.Restart();
            }
        }

        internal bool TryUseCachedLayout(Rectangle bounds, int dpi, TaskbarAppearance appearance)
        {
            if (previous == null || pending != null || missingMeasurement.IsRunning ||
                measured.ElapsedMilliseconds >= BackgroundMeasurementMs || !SameGeometry(bounds, dpi))
                return false;

            return Apply(previous, bounds, dpi, appearance);
        }

        internal void MeasurementUnavailable(Rectangle bounds, int dpi, bool shellFlyout, TaskbarAppearance appearance)
        {
            if (displayed == null)
                return;

            if (!SameGeometry(bounds, dpi))
            {
                Restore("display geometry changed");
                return;
            }

            if (!missingMeasurement.IsRunning)
            {
                missingMeasurement.Start();
                log(string.Format("Taskbar {0:X}: measurement unavailable, holding shape", window.ToInt64()));
            }

            shellFlyoutInterruptedMeasurement |= shellFlyout;
            // Search can leave the taskbar UIA tree unavailable until the pointer leaves its controls.
            if (shellFlyout || (shellFlyoutInterruptedMeasurement && Native.IsPointerInside(bounds)))
                missingMeasurement.Restart();
            if (missingMeasurement.ElapsedMilliseconds < MeasurementGraceMs)
                Apply(displayed, bounds, dpi, appearance);
            else
                Restore("measurement timeout");
        }

        private bool SameGeometry(Rectangle bounds, int dpi)
        {
            return previousBounds == bounds && previousDpi == dpi;
        }

        private bool ShrinksAnySegment(Rectangle[] layout)
        {
            return previous.Any(old => !layout.Any(current => current.Contains(old)));
        }

        private bool Apply(Rectangle[] layout, Rectangle bounds, int dpi, TaskbarAppearance appearance)
        {
            // Explorer can replace the region. Recheck periodically even if the geometry is unchanged.
            if (displayed != null && SameGeometry(bounds, dpi) && appliedRadius == appearance.CornerRadius &&
                appliedHeight == appearance.Height && regionCheck.ElapsedMilliseconds < RegionCheckMs && displayed.SequenceEqual(layout))
                return true;

            IntPtr desired = Native.CreateRectRgn(0, 0, 0, 0);
            if (desired == IntPtr.Zero)
                return false;

            IntPtr current = IntPtr.Zero;
            try
            {
                int visibleHeight = Math.Min(TaskbarLayout.Scale(appearance.Height, dpi), bounds.Height);
                int top = (bounds.Height - visibleHeight) / 2;
                int bottom = top + visibleHeight;
                int scaledDiameter = TaskbarLayout.Scale(2 * appearance.CornerRadius, dpi);
                foreach (Rectangle segment in layout)
                {
                    int diameter = Math.Min(scaledDiameter, Math.Min(segment.Width, visibleHeight));
                    // GDI's rounded region ends one pixel sooner than its rectangular region.
                    IntPtr part = appearance.CornerRadius == 0
                        ? Native.CreateRectRgn(segment.Left, top, segment.Right, bottom)
                        : Native.CreateRoundRectRgn(segment.Left, top, segment.Right, bottom + 1, diameter, diameter);
                    if (part == IntPtr.Zero)
                        return false;
                    int result = Native.CombineRgn(desired, desired, part, Native.RegionUnion);
                    Native.DeleteObject(part);
                    if (result == Native.RegionError)
                        return false;
                }

                current = Native.CreateRectRgn(0, 0, 0, 0);
                if (current == IntPtr.Zero)
                    return false;

                bool hasRegion = Native.GetWindowRgn(window, current) != Native.RegionError;
                if (displayed != null && hasRegion && Native.EqualRgn(current, desired))
                {
                    RememberRegion(layout, appearance, top, dpi);
                    return true;
                }

                if (Native.SetWindowRgn(window, desired, true) == Native.RegionError)
                    return false;

                desired = IntPtr.Zero; // Windows owns a successfully installed region.
                if (displayed == null && hasRegion)
                {
                    original = current;
                    originalSize = bounds.Size;
                    current = IntPtr.Zero;
                }
                RememberRegion(layout, appearance, top, dpi);
                return true;
            }
            finally
            {
                if (desired != IntPtr.Zero)
                    Native.DeleteObject(desired);
                if (current != IntPtr.Zero)
                    Native.DeleteObject(current);
            }
        }

        private void RememberRegion(Rectangle[] layout, TaskbarAppearance appearance, int top, int dpi)
        {
            displayed = layout;
            appliedRadius = appearance.CornerRadius;
            appliedHeight = appearance.Height;
            IncludesTopEdge = top < TaskbarLayout.Scale(1, dpi);
            regionCheck.Restart();
        }

        internal void Restore(string reason)
        {
            if (displayed == null)
                return;

            uint process;
            Native.GetWindowThreadProcessId(window, out process);
            if (ProcessId == process)
            {
                Native.Rect bounds;
                bool sameSize = Native.GetWindowRect(window, out bounds) && bounds.ToRectangle().Size == originalSize;
                IntPtr region = sameSize ? original : IntPtr.Zero;
                if (Native.IsHungAppWindow(window) || Native.SetWindowRgn(window, region, true) == Native.RegionError)
                    return;
                if (sameSize)
                    original = IntPtr.Zero;
                log(string.Format("Taskbar {0:X}: restored ({1})", window.ToInt64(), reason));
            }

            if (original != IntPtr.Zero)
                Native.DeleteObject(original);
            original = IntPtr.Zero;
            displayed = null;
            IncludesTopEdge = false;
            previous = null;
            pending = null;
            missingMeasurement.Reset();
            shellFlyoutInterruptedMeasurement = false;
        }

        public void Dispose()
        {
            Restore("controller stopped");
            if (original != IntPtr.Zero)
                Native.DeleteObject(original);
            original = IntPtr.Zero;
        }
    }
}
