using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Automation;

namespace ContourBar
{
    internal static class TaskbarLayout
    {
        private static readonly CacheRequest Properties = CreateCacheRequest();

        private static CacheRequest CreateCacheRequest()
        {
            var request = new CacheRequest
            {
                AutomationElementMode = AutomationElementMode.None,
                TreeFilter = Automation.RawViewCondition
            };
            request.Add(AutomationElement.AutomationIdProperty);
            request.Add(AutomationElement.ClassNameProperty);
            request.Add(AutomationElement.IsOffscreenProperty);
            request.Add(AutomationElement.BoundingRectangleProperty);
            return request;
        }

        internal static Rectangle[] Measure(IntPtr window, Rectangle bounds, int dpi, bool primary)
        {
            AutomationElement root = AutomationElement.FromHandle(window);
            AutomationElementCollection controls;
            using (Properties.Activate())
                controls = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);

            Rectangle applications = Rectangle.Empty;
            Rectangle notifications = Rectangle.Empty;
            Rectangle widgets = Rectangle.Empty;
            bool foundStart = false;
            bool foundFrame = false;

            foreach (AutomationElement control in controls)
            {
                var item = control.Cached;
                string id = item.AutomationId ?? "";
                foundFrame |= id == "TaskbarFrame";
                if (item.IsOffscreen)
                    continue;
                Rectangle button = Clip(item.BoundingRectangle, bounds);
                if (button.IsEmpty || button.Width > bounds.Width * 0.85)
                    continue;

                string type = item.ClassName ?? "";
                if (id == "WidgetsButton" || id == "WidgetButton" ||
                    type.IndexOf("WidgetsButton", StringComparison.Ordinal) >= 0)
                {
                    widgets = Union(widgets, button);
                }
                else if (type.StartsWith("SystemTray.", StringComparison.Ordinal) || id == "SystemTrayIcon")
                {
                    notifications = Union(notifications, button);
                }
                else if (id == "StartButton" || id == "SearchButton" || id == "TaskViewButton" ||
                         id == "CopilotButton" || id == "OverflowButton" || id == "TaskbarOverflowButton" ||
                         id.StartsWith("Appid:", StringComparison.Ordinal) ||
                         type.IndexOf("TaskListButton", StringComparison.Ordinal) >= 0)
                {
                    foundStart |= id == "StartButton";
                    applications = Union(applications, button);
                }
            }

            IntPtr tray = Native.FindWindowEx(window, IntPtr.Zero, "TrayNotifyWnd", null);
            Native.Rect nativeTray;
            if (tray != IntPtr.Zero && Native.IsWindowVisible(tray) && Native.GetWindowRect(tray, out nativeTray))
            {
                Rectangle trayBounds = Rectangle.Intersect(bounds, nativeTray.ToRectangle());
                if (trayBounds.Width > 0 && trayBounds.Width < bounds.Width * 0.75 &&
                    trayBounds.Height >= bounds.Height / 2 &&
                    (notifications.IsEmpty || trayBounds.IntersectsWith(notifications)))
                    notifications = trayBounds;
            }

            if (!foundFrame || applications.IsEmpty || (primary && (!foundStart || notifications.IsEmpty)))
                return null;

            var segments = new List<Rectangle>(3);
            int padding = Scale(8, dpi);
            foreach (Rectangle group in new[] { applications, notifications, widgets })
            {
                if (group.IsEmpty)
                    continue;

                segments.Add(Rectangle.FromLTRB(
                    Math.Max(0, group.Left - bounds.Left - padding),
                    0,
                    Math.Min(bounds.Width, group.Right - bounds.Left + padding),
                    bounds.Height));
            }

            return MergeSegments(segments, Scale(3, dpi));
        }

        internal static Rectangle[] MergeSegments(List<Rectangle> segments, int gap)
        {
            segments.Sort((left, right) => left.Left.CompareTo(right.Left));
            for (int i = 1; i < segments.Count;)
            {
                if (segments[i].Left <= segments[i - 1].Right + gap)
                {
                    segments[i - 1] = Rectangle.Union(segments[i - 1], segments[i]);
                    segments.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }
            return segments.ToArray();
        }

        internal static int Scale(int pixels, int dpi)
        {
            return Math.Max(1, (int)Math.Round(pixels * dpi / 96.0));
        }

        private static Rectangle Clip(System.Windows.Rect element, Rectangle bounds)
        {
            if (element.IsEmpty || element.Width <= 0 || element.Height <= 0 ||
                double.IsNaN(element.Left) || double.IsNaN(element.Top) ||
                element.Right <= bounds.Left || element.Left >= bounds.Right ||
                element.Bottom <= bounds.Top || element.Top >= bounds.Bottom)
                return Rectangle.Empty;

            return Rectangle.FromLTRB(
                (int)Math.Floor(Math.Max(element.Left, bounds.Left)),
                (int)Math.Floor(Math.Max(element.Top, bounds.Top)),
                (int)Math.Ceiling(Math.Min(element.Right, bounds.Right)),
                (int)Math.Ceiling(Math.Min(element.Bottom, bounds.Bottom)));
        }

        private static Rectangle Union(Rectangle first, Rectangle second)
        {
            return first.IsEmpty ? second : Rectangle.Union(first, second);
        }
    }
}
