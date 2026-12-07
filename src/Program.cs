using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ContourBar
{
    internal static class Program
    {
        private const string Instance = @"Local\ContourBar.Instance";
        private const string ExitRequest = @"Local\ContourBar.Exit";
        private const string SettingsRequest = @"Local\ContourBar.Settings";
        internal static readonly Icon AppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application;

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 1 && args[0] == "--exit")
            {
                EventWaitHandle request;
                if (EventWaitHandle.TryOpenExisting(ExitRequest, out request))
                {
                    using (request)
                        request.Set();
                }
                return 0;
            }

            bool openSettings = args.Length == 0 || (args.Length == 1 && args[0] == "--welcome");
            bool background = args.Length == 1 && args[0] == "--background";
            string logPath = args.Length == 2 && args[0] == "--log" ? args[1] : null;
            if (!openSettings && !background && logPath == null)
                return 2;

            bool first;
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, SettingsRequest))
            using (var instance = new Mutex(true, Instance, out first))
            {
                if (!first)
                {
                    if (openSettings)
                        show.Set();
                    return 0;
                }

                Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); // Per-monitor DPI aware v2
                AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures", false);
                AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures.2", false);
                AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures.3", false);
                Application.EnableVisualStyles();
                Action<string> log = message => WriteLog(logPath, message);
                using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, ExitRequest))
                {
                    if (openSettings && !ShowWelcome(stop, show))
                        return 0;
                    if (stop.WaitOne(0))
                        return 0;

                    log("ContourBar started");
                    using (var context = new TrayContext(stop, show, log))
                    {
                        if (openSettings)
                            context.ShowSettingsAfterWelcome();
                        Application.Run(context);
                    }
                    log("ContourBar exited");
                }
            }
            return 0;
        }

        internal static bool ShowWelcome(EventWaitHandle stop, EventWaitHandle show, IWin32Window owner = null)
        {
            using (var dialog = new WelcomeForm())
            using (var timer = new System.Windows.Forms.Timer { Interval = 150 })
            {
                dialog.Shown += (sender, args) =>
                {
                    // A hidden startup can suppress the first native ShowWindow call.
                    if (!Native.IsWindowVisible(dialog.Handle))
                        Native.ShowWindow(dialog.Handle, 5); // SW_SHOW
                };
                timer.Tick += (sender, args) =>
                {
                    if (stop.WaitOne(0))
                    {
                        dialog.Close();
                        return;
                    }
                    if (show.WaitOne(0))
                    {
                        if (dialog.WindowState == FormWindowState.Minimized)
                            dialog.WindowState = FormWindowState.Normal;
                        dialog.Activate();
                    }
                };
                timer.Start();
                DialogResult result = dialog.ShowDialog(owner);
                show.WaitOne(0);
                return result == DialogResult.OK && !stop.WaitOne(0);
            }
        }

        private static void WriteLog(string path, string message)
        {
            if (path == null)
                return;
            try
            {
                File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal sealed class TrayContext : ApplicationContext
    {
        private const int FastRefreshMs = 150;
        private const int IdleRefreshMs = 1000;
        private const int EventBurstMs = 1050;
        private readonly EventWaitHandle stop;
        private readonly EventWaitHandle show;
        private readonly AutoResetEvent refresh = new AutoResetEvent(false);
        private readonly System.Windows.Forms.Timer requestTimer;
        private readonly System.Windows.Forms.Timer saveTimer;
        private readonly TrayMenu menu;
        private readonly NotifyIcon icon;
        private readonly Thread worker;
        private readonly Native.WinEventCallback windowChanged;
        private readonly IntPtr foregroundHook, visibilityHook;
        private IntPtr locationHook;
        private readonly Stopwatch shellSignalAge = Stopwatch.StartNew();
        private readonly Action<string> log;
        private volatile bool enabled = true;
        private volatile int radius = UserSettings.LoadRadius();
        private volatile int height = UserSettings.LoadHeight();
        private volatile TaskbarBackdrop backdrop = UserSettings.LoadBackdrop();
        private volatile bool standardShape = UserSettings.LoadStandardShape();
        private volatile bool normalWhenMaximized = UserSettings.LoadNormalWhenMaximized();
        private volatile TextId backdropStatus;
        private TextId displayedBackdropStatus;
        private bool radiusChanged;
        private bool heightChanged;
        private bool backdropChanged;
        private bool shapeChanged;
        private bool maximizedSettingChanged;
        private bool lastWindowWasMaximized;
        private bool startWithWindows;
        private bool showingWelcome;
        private SettingsForm settings;

        internal TrayContext(EventWaitHandle stop, EventWaitHandle show, Action<string> log)
        {
            this.stop = stop;
            this.show = show;
            this.log = log;
            if (!UserSettings.InitializeStartup(Application.ExecutablePath, out startWithWindows))
                log("Could not configure Windows startup.");
            menu = new TrayMenu(ShowSettings, ExitThread, SetEnabled);
            icon = new NotifyIcon
            {
                Icon = Program.AppIcon,
                Text = "ContourBar",
                ContextMenuStrip = menu,
                Visible = true
            };
            icon.MouseClick += (sender, args) =>
            {
                if (args.Button == MouseButtons.Left)
                    ShowSettings();
            };

            saveTimer = new System.Windows.Forms.Timer { Interval = 300 };
            saveTimer.Tick += (sender, args) => SaveSettings();

            worker = new Thread(() => WatchTaskbars(log)) { IsBackground = true, Name = "ContourBar UI Automation" };
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();

            windowChanged = OnWindowChanged;
            foregroundHook = Native.SetWinEventHook(Native.SystemForeground, Native.SystemForeground, IntPtr.Zero,
                windowChanged, 0, 0, Native.WinEventSkipOwnProcess);
            visibilityHook = Native.SetWinEventHook(Native.ObjectShow, Native.ObjectHide, IntPtr.Zero,
                windowChanged, 0, 0, Native.WinEventSkipOwnProcess);
            UpdateLocationHook();

            requestTimer = new System.Windows.Forms.Timer { Interval = 250 };
            requestTimer.Tick += (sender, args) =>
            {
                if (showingWelcome)
                    return;
                if (stop.WaitOne(0))
                    ExitThread();
                else if (show.WaitOne(0))
                    ShowSettings();
                UpdateBackdropStatus();
            };
            requestTimer.Start();
        }

        private void ShowSettings()
        {
            if (showingWelcome)
            {
                show.Set();
                return;
            }
            showingWelcome = true;
            try
            {
                if (Program.ShowWelcome(stop, show, settings))
                    ShowSettingsAfterWelcome();
            }
            finally
            {
                showingWelcome = false;
                refresh.Set();
            }
        }

        internal void ShowSettingsAfterWelcome()
        {
            if (settings == null)
            {
                settings = new SettingsForm(radius, height, backdrop, enabled, standardShape, startWithWindows, normalWhenMaximized,
                    SetRadius, SetHeight, SetBackdrop, SetEnabled, SetStandardShape, SetStartWithWindows, SetNormalWhenMaximized);
                settings.FormClosed += (sender, args) =>
                {
                    SaveSettings();
                    settings = null;
                    refresh.Set();
                };
                settings.Show();
                refresh.Set();
                displayedBackdropStatus = TextId.None;
                UpdateBackdropStatus();
            }
            if (settings.WindowState == FormWindowState.Minimized)
                settings.WindowState = FormWindowState.Normal;
            // A hidden startup can suppress the first ShowWindow call on the settings form.
            if (!Native.IsWindowVisible(settings.Handle))
                Native.ShowWindow(settings.Handle, 5); // SW_SHOW
            settings.BringToFront();
            settings.Activate();
        }

        private void UpdateBackdropStatus()
        {
            TextId current = backdropStatus;
            if (settings == null || current == displayedBackdropStatus)
                return;
            settings.SetBackdropStatus(current);
            displayedBackdropStatus = current;
        }

        private void SetRadius(int value)
        {
            if (radius == value)
                return;
            radius = value;
            radiusChanged = true;
            AppearanceChanged();
        }

        private void SetHeight(int value)
        {
            if (height == value)
                return;
            height = value;
            heightChanged = true;
            AppearanceChanged();
        }

        private void SetBackdrop(TaskbarBackdrop value)
        {
            if (backdrop == value)
                return;
            backdrop = value;
            backdropChanged = true;
            AppearanceChanged();
        }

        private void AppearanceChanged()
        {
            refresh.Set();
            saveTimer.Stop();
            saveTimer.Start();
        }

        private bool SetStartWithWindows(bool value)
        {
            if (!UserSettings.SaveStartup(Application.ExecutablePath, value))
                return false;
            startWithWindows = value;
            return true;
        }

        private void SetStandardShape(bool value)
        {
            if (standardShape == value)
                return;
            standardShape = value;
            shapeChanged = true;
            AppearanceChanged();
        }

        private void SetNormalWhenMaximized(bool value)
        {
            if (normalWhenMaximized == value)
                return;
            normalWhenMaximized = value;
            maximizedSettingChanged = true;
            UpdateLocationHook();
            AppearanceChanged();
        }

        private void UpdateLocationHook()
        {
            if (normalWhenMaximized && locationHook == IntPtr.Zero)
            {
                lastWindowWasMaximized = Native.IsMaximizedWindow(Native.GetForegroundWindow());
                locationHook = Native.SetWinEventHook(Native.ObjectLocationChange, Native.ObjectLocationChange,
                    IntPtr.Zero, windowChanged, 0, 0, Native.WinEventSkipOwnProcess);
            }
            else if (!normalWhenMaximized && locationHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(locationHook);
                locationHook = IntPtr.Zero;
            }
        }

        private void SetEnabled(bool value)
        {
            if (enabled == value)
                return;
            enabled = value;
            menu.SetAppearance(value);
            if (settings != null)
                settings.UpdateSettings(radius, height, backdrop, enabled, standardShape);
            refresh.Set();
        }

        private void SaveSettings()
        {
            saveTimer.Stop();
            if (radiusChanged)
                radiusChanged = !UserSettings.SaveRadius(radius);
            if (heightChanged)
                heightChanged = !UserSettings.SaveHeight(height);
            if (backdropChanged)
                backdropChanged = !UserSettings.SaveBackdrop(backdrop);
            if (shapeChanged)
                shapeChanged = !UserSettings.SaveStandardShape(standardShape);
            if (maximizedSettingChanged)
                maximizedSettingChanged = !UserSettings.SaveNormalWhenMaximized(normalWhenMaximized);
            if (radiusChanged)
                log("Could not save the corner radius.");
            if (heightChanged)
                log("Could not save the taskbar height.");
            if (backdropChanged)
                log("Could not save the taskbar backdrop.");
            if (shapeChanged)
                log("Could not save the taskbar shape.");
            if (maximizedSettingChanged)
                log("Could not save the maximized window setting.");
        }

        private void WatchTaskbars(Action<string> log)
        {
            try
            {
                using (var controller = new TaskbarController(log, message =>
                {
                    backdropStatus = message;
                    if (message != TextId.None)
                        log(UiText.Get(message, UiLanguage.English));
                }))
                {
                    var events = new WaitHandle[] { stop, refresh };
                    var burst = Stopwatch.StartNew();
                    while (!stop.WaitOne(0))
                    {
                        bool active = enabled;
                        var appearance = new TaskbarAppearance(radius, height, backdrop, standardShape, normalWhenMaximized);
                        bool inBurst = burst.ElapsedMilliseconds < EventBurstMs;
                        controller.Refresh(active, appearance, inBurst);
                        bool fast = !appearance.StandardShape && (inBurst || controller.NeedsFollowUp);
                        bool watchTaskbar = active && (!appearance.StandardShape || appearance.Backdrop != TaskbarBackdrop.System);
                        int delay = watchTaskbar ? (fast ? FastRefreshMs : IdleRefreshMs) :
                            controller.NeedsCleanup ? IdleRefreshMs : Timeout.Infinite;
                        if (WaitHandle.WaitAny(events, delay) == 1)
                            burst.Restart();
                    }
                }
            }
            catch (Exception error)
            {
                log(error.ToString());
                stop.Set();
            }
        }

        private void OnWindowChanged(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint threadId, uint time)
        {
            if (!enabled || window == IntPtr.Zero || (standardShape && (!normalWhenMaximized || backdrop == TaskbarBackdrop.System)))
                return;
            if (eventId == Native.ObjectLocationChange)
            {
                if (objectId != 0 || childId != 0 || window != Native.GetForegroundWindow())
                    return;
                bool maximized = Native.IsMaximizedWindow(window);
                if (lastWindowWasMaximized == maximized)
                    return;
                lastWindowWasMaximized = maximized;
            }
            else if (eventId == Native.SystemForeground && normalWhenMaximized)
                lastWindowWasMaximized = Native.IsMaximizedWindow(window);
            if (eventId != Native.SystemForeground &&
                (objectId != 0 || childId != 0 || Native.GetAncestor(window, Native.RootWindow) != window))
                return;
            // The worker samples through brief animations, so repeated events only need one wake-up.
            if (shellSignalAge.ElapsedMilliseconds >= FastRefreshMs)
            {
                shellSignalAge.Restart();
                refresh.Set();
            }
        }

        protected override void ExitThreadCore()
        {
            stop.Set();
            base.ExitThreadCore();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (foregroundHook != IntPtr.Zero)
                    Native.UnhookWinEvent(foregroundHook);
                if (visibilityHook != IntPtr.Zero)
                    Native.UnhookWinEvent(visibilityHook);
                if (locationHook != IntPtr.Zero)
                    Native.UnhookWinEvent(locationHook);
                requestTimer.Dispose();
                if (settings != null)
                    settings.Close();
                SaveSettings();
                saveTimer.Dispose();
                stop.Set();
                if (worker.Join(4000))
                    refresh.Dispose();
                icon.Dispose();
                menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
