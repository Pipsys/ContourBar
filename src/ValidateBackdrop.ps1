[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount') {
    throw 'Run this validation only inside Windows Sandbox.'
}
$machine = Get-CimInstance -ClassName Win32_ComputerSystem
if ($machine.Manufacturer -ne 'Microsoft Corporation' -or $machine.Model -ne 'Virtual Machine') {
    throw 'Expected the Windows Sandbox virtual machine.'
}

$exe = (Resolve-Path -LiteralPath $ExePath).Path
$output = (New-Item -Path $OutputDirectory -ItemType Directory -Force).FullName
$reportPath = Join-Path $output 'backdrop-validation.json'
$windows = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$report = [ordered]@{
    Passed = $false
    Windows = @{ Version = $windows.DisplayVersion; Build = "$($windows.CurrentBuildNumber).$($windows.UBR)" }
    ExecutableSha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    Tests = [ordered]@{
        SystemInitiallySelected = $false
        ModesPreserveNativeWindowStyle = $false
        OpaqueIsBlack = $false
        TransparentRevealsBackground = $false
        TranslucencyApplies = $false
        BackgroundVisiblyBlurs = $false
        AcrylicApplies = $false
        StandardShapeSupportsNewModes = $false
        StartIconColorsPreserved = $false
        ReturningToSystemRestoresBackground = $false
        ExitRestoresTaskbarAndStopsHelper = $false
        SelectionPersists = $false
    }
    Samples = [ordered]@{}
    WaitFailure = $null
    Errors = @()
}

enum BackdropChoice {
    Normal
    Opaque
    Transparent
    Translucent
    Blur
    Acrylic
}

$process = $null
$originalCursor = $null
$preferences = foreach ($name in 'radius.txt', 'height.txt', 'backdrop.txt', 'standard-shape.txt') {
    @{
        Path = Join-Path (Join-Path $env:LOCALAPPDATA 'ContourBar') $name
        OriginalBytes = $null
        Prepared = $false
    }
}

function Wait-State([scriptblock]$Read, [scriptblock]$Accept, [string]$Failure) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $attempts = 0
    do {
        [Windows.Forms.Application]::DoEvents()
        $attempts++
        $sample = & $Read
        if (& $Accept $sample) { return $sample }
        Start-Sleep -Milliseconds 100
    } while ($timer.ElapsedMilliseconds -lt 8000)

    $report.WaitFailure = [ordered]@{
        Check = $Failure
        Attempts = $attempts
        ElapsedMilliseconds = $timer.ElapsedMilliseconds
        LastSample = $(if ($sample -is [IntPtr]) { $sample.ToInt64() } else { $sample })
        ForegroundWindowClass = [ContourBackdropValidation.Native]::ForegroundWindowClass()
        ContourBarProcessId = $process.Id
        ContourBarExited = $process.HasExited
        ContourBarExitCode = $(if ($process.HasExited) { $process.ExitCode })
        HelperProcessIds = @(Get-BackdropHelpers | ForEach-Object Id)
    }
    try { $report.WaitFailure.Taskbar = [ContourBackdropValidation.Native]::Read() }
    catch { $report.WaitFailure.TaskbarReadError = $_.Exception.Message }
    throw $Failure
}

function Stop-ContourBar($Process) {
    if ($null -eq $Process -or $Process.HasExited) { return }
    $exitRequest = Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -PassThru
    try {
        if (-not $exitRequest.WaitForExit(5000) -or $exitRequest.ExitCode -ne 0 -or -not $Process.WaitForExit(6000)) {
            throw 'ContourBar did not exit gracefully in the guest.'
        }
    } finally { $exitRequest.Dispose() }
}

function Test-NativeStyle($Current, $Initial) {
    $Current.AcrylicHandle -eq 0 -and $Current.Style -eq $Initial.Style -and
        $Current.ExtendedStyle -eq $Initial.ExtendedStyle -and $Current.Layered -eq $Initial.Layered -and
        $Current.LayerAttributesKnown -eq $Initial.LayerAttributesKnown -and
        $Current.Alpha -eq $Initial.Alpha -and $Current.LayerFlags -eq $Initial.LayerFlags -and
        $Current.ColorKey -eq $Initial.ColorKey
}

function Get-BackdropHelpers {
    @(Get-Process -Name TranslucentTB -ErrorAction SilentlyContinue)
}

function Get-StartIconPoint {
    $taskbar = [ContourBackdropValidation.Native]::Taskbar()
    $root = [Windows.Automation.AutomationElement]::FromHandle($taskbar)
    $condition = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::AutomationIdProperty, 'StartButton')
    $button = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
    if ($null -eq $button) { throw 'The native Start button could not be located for pixel validation.' }
    $bounds = $button.Current.BoundingRectangle
    $taskbarBounds = [ContourBackdropValidation.Native]::Bounds($taskbar)
    if ($bounds.IsEmpty -or $button.Current.IsOffscreen -or
        $bounds.Left -lt $taskbarBounds.Left -or $bounds.Right -gt $taskbarBounds.Right -or
        $bounds.Top -lt $taskbarBounds.Top -or $bounds.Bottom -gt $taskbarBounds.Bottom) {
        throw 'The native Start button has no usable bounds inside the taskbar.'
    }
    [Drawing.Point]::new(
        [int]($bounds.Left + $bounds.Width / 2 - $taskbarBounds.Left),
        [int]($bounds.Top + $bounds.Height / 2 - $taskbarBounds.Top))
}

function Measure-Background([int]$StripeWidth, [string]$Name, [bool]$Compact = $true) {
    # Keep the contrast window out of startup, state transitions and cleanup.
    $pattern = [ContourBackdropValidation.Native]::OpenStripeWindow()
    try {
        [ContourBackdropValidation.Native]::MeasureStripes($pattern, $StripeWidth, (Join-Path $output ($Name + '.png')), $Compact)
    } finally { $pattern.Dispose() }
}

try {
    if (Get-Process -Name ContourBar -ErrorAction SilentlyContinue) {
        throw 'Exit the ContourBar preview in the guest before running this test.'
    }
    if ((Get-BackdropHelpers).Count -ne 0) {
        throw 'An independent TranslucentTB is running in the guest. Use a clean Windows Sandbox for this test.'
    }
    foreach ($preference in $preferences) {
        if (Test-Path -LiteralPath $preference.Path -PathType Leaf) {
            $preference.OriginalBytes = [IO.File]::ReadAllBytes($preference.Path)
            Remove-Item -LiteralPath $preference.Path -Force
        }
        $preference.Prepared = $true
    }

    Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes, WindowsBase
    Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ContourBackdropValidation
{
    public static class Native
    {
        private const int LayeredStyle = 0x80000;
        private const int ComboCurrentSelection = 0x147;
        private const int ComboItemText = 0x148;
        private const int ComboItemTextLength = 0x149;
        private const int ComboSetSelection = 0x14E;
        private const int Command = 0x111;
        private const int SelectionChanged = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        public sealed class State
        {
            public bool Layered, LayerAttributesKnown, Compact;
            public int Style, ExtendedStyle, RegionType;
            public byte Alpha;
            public uint LayerFlags, ColorKey;
            public long AcrylicHandle;
        }

        public sealed class IconComparison
        {
            public int Pixels;
            public int MedianRedDifference, MedianGreenDifference, MedianBlueDifference;
        }

        private delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string name, string title);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")]
        private static extern bool GetLayeredWindowAttributes(IntPtr window, out uint color, out byte alpha, out uint flags);
        [DllImport("user32.dll")]
        private static extern int GetWindowRgn(IntPtr window, IntPtr region);
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")]
        private static extern bool EnumChildWindows(IntPtr parent, WindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr window);
        [DllImport("user32.dll")]
        private static extern int GetDlgCtrlID(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr param, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")]
        private static extern IntPtr SendMessageText(IntPtr window, uint message, IntPtr param, StringBuilder text);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);
        [DllImport("gdi32.dll")]
        private static extern bool PtInRegion(IntPtr region, int x, int y);

        public static void EnablePhysicalCoordinates() { SetThreadDpiAwarenessContext((IntPtr)(-4)); }

        public static IntPtr Taskbar() { return FindWindow("Shell_TrayWnd", null); }

        public static string ForegroundWindowClass()
        {
            var name = new StringBuilder(128);
            GetClassName(GetForegroundWindow(), name, name.Capacity);
            return name.ToString();
        }

        public static Rectangle Bounds(IntPtr taskbar)
        {
            Rect rect = TaskbarRect(taskbar);
            return Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }

        private static Rect TaskbarRect(IntPtr taskbar)
        {
            Rect rect;
            if (taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
                throw new InvalidOperationException("Could not locate the native taskbar.");
            return rect;
        }

        public static IntPtr FindSettingsCombo(int processId)
        {
            uint owner;
            IntPtr welcome = FindWindow(null, "ContourBar");
            if (welcome != IntPtr.Zero && IsWindowVisible(welcome) && GetWindowThreadProcessId(welcome, out owner) != 0 && owner == processId)
            {
                EnumChildWindows(welcome, (window, parameter) =>
                {
                    var caption = new StringBuilder(128);
                    SendMessageText(window, 0x000D, (IntPtr)caption.Capacity, caption);
                    if (caption.ToString() != "Продолжить" && caption.ToString() != "Continue")
                        return true;
                    SendMessage(window, 0x00F5, IntPtr.Zero, IntPtr.Zero);
                    return false;
                }, IntPtr.Zero);
                return IntPtr.Zero;
            }
            IntPtr settings = FindWindow(null, "Настройки ContourBar");
            if (settings == IntPtr.Zero)
                settings = FindWindow(null, "ContourBar Settings");
            if (settings == IntPtr.Zero || !IsWindowVisible(settings) || GetWindowThreadProcessId(settings, out owner) == 0 || owner != processId)
                return IntPtr.Zero;
            IntPtr result = IntPtr.Zero;
            EnumChildWindows(settings, (window, parameter) =>
            {
                var name = new StringBuilder(128);
                GetClassName(window, name, name.Capacity);
                if (name.ToString().IndexOf("COMBOBOX", StringComparison.OrdinalIgnoreCase) < 0)
                    return true;
                if (!MatchesChoices(window, new[] { "Обычный", "Непрозрачный", "Прозрачный", "Полупрозрачный", "Размытый", "Акриловый" }) &&
                    !MatchesChoices(window, new[] { "Normal", "Opaque", "Transparent", "Translucent", "Blur", "Acrylic" }))
                    return true;
                result = window;
                return false;
            }, IntPtr.Zero);
            return result;
        }

        private static bool MatchesChoices(IntPtr combo, string[] choices)
        {
            for (int i = 0; i < choices.Length; i++)
                if (ComboText(combo, i) != choices[i]) return false;
            return ComboText(combo, choices.Length) == null;
        }

        private static string ComboText(IntPtr combo, int index)
        {
            int length = SendMessage(combo, ComboItemTextLength, (IntPtr)index, IntPtr.Zero).ToInt32();
            if (length < 0) return null;
            var buffer = new StringBuilder(length + 1);
            SendMessageText(combo, ComboItemText, (IntPtr)index, buffer);
            return buffer.ToString();
        }

        public static int Selection(IntPtr combo)
        {
            return SendMessage(combo, ComboCurrentSelection, IntPtr.Zero, IntPtr.Zero).ToInt32();
        }

        public static void Select(IntPtr combo, int index)
        {
            if (SendMessage(combo, ComboSetSelection, (IntPtr)index, IntPtr.Zero).ToInt32() != index)
                throw new InvalidOperationException("Could not change the backdrop selector.");
            long notification = (SelectionChanged << 16) | (GetDlgCtrlID(combo) & 0xFFFF);
            SendMessage(GetParent(combo), Command, (IntPtr)notification, combo);
        }

        public static bool ToggleStandardShape(IntPtr combo)
        {
            IntPtr settings = combo, parent;
            while ((parent = GetParent(settings)) != IntPtr.Zero) settings = parent;
            IntPtr toggle = IntPtr.Zero;
            EnumChildWindows(settings, (window, parameter) =>
            {
                var text = new StringBuilder(128);
                SendMessageText(window, 0x000D, (IntPtr)text.Capacity, text);
                if (text.ToString() != "Стандартная форма панели" && text.ToString() != "Standard taskbar shape")
                    return true;
                toggle = window;
                return false;
            }, IntPtr.Zero);
            if (toggle == IntPtr.Zero) return false;
            SendMessage(toggle, 0x00F5, IntPtr.Zero, IntPtr.Zero);
            return true;
        }

        public static State Read()
        {
            IntPtr taskbar = Taskbar();
            TaskbarRect(taskbar);
            var state = new State
            {
                Style = GetWindowLong(taskbar, -16),
                ExtendedStyle = GetWindowLong(taskbar, -20),
                AcrylicHandle = FindWindow(null, "ContourBar Acrylic").ToInt64()
            };
            state.Layered = (state.ExtendedStyle & LayeredStyle) != 0;
            if (state.Layered)
                state.LayerAttributesKnown = GetLayeredWindowAttributes(taskbar, out state.ColorKey, out state.Alpha, out state.LayerFlags);
            IntPtr taskbarRegion = CreateRectRgn(0, 0, 0, 0);
            if (taskbarRegion == IntPtr.Zero)
                throw new InvalidOperationException("Could not allocate a measurement region.");
            try
            {
                state.RegionType = GetWindowRgn(taskbar, taskbarRegion);
                state.Compact = state.RegionType == 3;
                return state;
            }
            finally { DeleteObject(taskbarRegion); }
        }

        private sealed class StripeWindow : Form
        {
            public int StripeWidth { get; set; }

            public StripeWindow()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                StripeWidth = 12;
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var parameters = base.CreateParams;
                    parameters.ExStyle |= 0x08000080;
                    return parameters;
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                for (int x = 0; x < ClientSize.Width; x += StripeWidth)
                    e.Graphics.FillRectangle((x / StripeWidth) % 2 == 0 ? Brushes.OrangeRed : Brushes.MidnightBlue,
                        x, 0, StripeWidth, ClientSize.Height);
            }
        }

        public static Form OpenStripeWindow()
        {
            IntPtr taskbar = Taskbar();
            Rect rect = TaskbarRect(taskbar);
            var pattern = new StripeWindow();
            pattern.Bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            pattern.Show();
            return pattern;
        }

        public static double MeasureStripes(Form pattern, int stripeWidth, string imagePath, bool compact)
        {
            IntPtr taskbar = Taskbar();
            Rect rect = TaskbarRect(taskbar);
            int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
            ((StripeWindow)pattern).StripeWidth = stripeWidth;
            pattern.Invalidate();
            // Keep the pattern in the ordinary z-order band below the shell's topmost taskbar.
            if (!SetWindowPos(pattern.Handle, (IntPtr)(-2), rect.Left, rect.Top, width, height, 0x210))
                throw new InvalidOperationException("Could not place the contrast pattern behind the taskbar.");
            for (int frame = 0; frame < 6; frame++)
            {
                Application.DoEvents();
                Thread.Sleep(100);
            }
            IntPtr region = CreateRectRgn(0, 0, 0, 0);
            try
            {
                if (region == IntPtr.Zero || (compact && GetWindowRgn(taskbar, region) != 3))
                    throw new InvalidOperationException("The requested taskbar region was unavailable for pixel sampling.");
                using (var bitmap = new Bitmap(width, height))
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(rect.Left, rect.Top, 0, 0, bitmap.Size);
                    bitmap.Save(imagePath, ImageFormat.Png);
                    var sums = new long[2];
                    var counts = new int[2];
                    for (int x = 4; x < width; x++)
                    {
                        int phase = x % stripeWidth;
                        if (phase < stripeWidth / 4 || phase >= 3 * stripeWidth / 4) continue;
                        int top = 0, bottom = height - 1;
                        if (compact)
                        {
                            top = height / 2;
                            bottom = top;
                            if (!PtInRegion(region, x, top)) continue;
                            while (top > 0 && PtInRegion(region, x, top - 1)) top--;
                            while (bottom + 1 < height && PtInRegion(region, x, bottom + 1)) bottom++;
                            if (bottom - top < height / 2) continue;
                        }
                        int stripe = (x / stripeWidth) % 2;
                        Color upper = bitmap.GetPixel(x, top + 2);
                        Color lower = bitmap.GetPixel(x, bottom - 2);
                        sums[stripe] += upper.R - upper.B + lower.R - lower.B;
                        counts[stripe] += 2;
                    }
                    if (counts[0] < 20 || counts[1] < 20)
                        throw new InvalidOperationException("Not enough taskbar pixels were available for contrast sampling.");
                    return Math.Round(Math.Abs((double)sums[0] / counts[0] - (double)sums[1] / counts[1]), 2);
                }
            }
            finally { if (region != IntPtr.Zero) DeleteObject(region); }
        }

        public static IconComparison CompareStartIcon(string baselinePath, Point baselineCenter, string samplePath, Point sampleCenter)
        {
            const int halfSize = 8;
            using (var baseline = new Bitmap(baselinePath))
            using (var sample = new Bitmap(samplePath))
            {
                var red = new List<int>();
                var green = new List<int>();
                var blue = new List<int>();
                for (int y = -halfSize; y < halfSize; y++)
                {
                    for (int x = -halfSize; x < halfSize; x++)
                    {
                        int baselineX = baselineCenter.X + x, baselineY = baselineCenter.Y + y;
                        Color original = baseline.GetPixel(baselineX, baselineY);
                        if (original.R > 35 || original.G < 65 || original.B < 140 || original.B - original.G < 30)
                            continue;
                        // Exclude antialiased edges and pick the opaque blue interior of the Start glyph.
                        if (!Near(original, baseline.GetPixel(baselineX - 1, baselineY)) ||
                            !Near(original, baseline.GetPixel(baselineX + 1, baselineY)) ||
                            !Near(original, baseline.GetPixel(baselineX, baselineY - 1)) ||
                            !Near(original, baseline.GetPixel(baselineX, baselineY + 1)))
                            continue;
                        Color current = sample.GetPixel(sampleCenter.X + x, sampleCenter.Y + y);
                        red.Add(Math.Abs(original.R - current.R));
                        green.Add(Math.Abs(original.G - current.G));
                        blue.Add(Math.Abs(original.B - current.B));
                    }
                }
                if (red.Count < 12)
                    throw new InvalidOperationException("The native Start icon had too few opaque blue pixels to compare.");
                return new IconComparison
                {
                    Pixels = red.Count,
                    MedianRedDifference = Median(red),
                    MedianGreenDifference = Median(green),
                    MedianBlueDifference = Median(blue)
                };
            }
        }

        public static double BlackFraction(string path, bool compact)
        {
            IntPtr region = CreateRectRgn(0, 0, 0, 0);
            try
            {
                if (region == IntPtr.Zero || (compact && GetWindowRgn(Taskbar(), region) != 3))
                    throw new InvalidOperationException("The taskbar region was unavailable for black pixel sampling.");
                int black = 0, total = 0;
                using (var bitmap = new Bitmap(path))
                {
                    for (int x = 4; x < bitmap.Width - 4; x += 2)
                    {
                        for (int y = 4; y < bitmap.Height - 4; y += 2)
                        {
                            if (compact && (!PtInRegion(region, x - 3, y) || !PtInRegion(region, x + 3, y) ||
                                !PtInRegion(region, x, y - 3) || !PtInRegion(region, x, y + 3))) continue;
                            Color pixel = bitmap.GetPixel(x, y);
                            if (pixel.R <= 3 && pixel.G <= 3 && pixel.B <= 3) black++;
                            total++;
                        }
                    }
                }
                return total == 0 ? 0 : (double)black / total;
            }
            finally { if (region != IntPtr.Zero) DeleteObject(region); }
        }

        private static bool Near(Color first, Color second)
        {
            const int tolerance = 12;
            return Math.Abs(first.R - second.R) <= tolerance && Math.Abs(first.G - second.G) <= tolerance &&
                Math.Abs(first.B - second.B) <= tolerance;
        }

        private static int Median(List<int> differences)
        {
            differences.Sort();
            return differences[differences.Count / 2];
        }
    }
}
'@

    [ContourBackdropValidation.Native]::EnablePhysicalCoordinates()
    $report.Samples.InitialStyle = [ContourBackdropValidation.Native]::Read()
    if ($report.Samples.InitialStyle.Compact -or $report.Samples.InitialStyle.AcrylicHandle -ne 0) {
        throw 'The guest did not start with the stock taskbar.'
    }
    $originalCursor = [Windows.Forms.Cursor]::Position
    $screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    [Windows.Forms.Cursor]::Position = [Drawing.Point]::new($screen.Left + 20, $screen.Top + 20)
    $report.Samples.StockStripeContrast = Measure-Background 12 'stock-background' $false
    $report.Samples.StockWideStripeContrast = Measure-Background 120 'stock-background-wide' $false
    if ($report.Samples.StockStripeContrast -ge 320) {
        throw 'The contrast pattern was in front of the native taskbar.'
    }
    $process = Start-Process -FilePath $exe -PassThru
    $selector = Wait-State { [ContourBackdropValidation.Native]::FindSettingsCombo($process.Id) } {
        param($handle) $handle -ne [IntPtr]::Zero
    } 'The settings window did not expose the expected backdrop choices.'

    $report.Samples.SystemStyle = Wait-State { [ContourBackdropValidation.Native]::Read() } {
        param($state) $state.Compact -and (Test-NativeStyle $state $report.Samples.InitialStyle)
    } 'System mode did not retain the stock taskbar window styles and alpha in the compact layout.'
    if ([ContourBackdropValidation.Native]::Selection($selector) -ne 0) { throw 'The default backdrop is not System.' }
    $report.Tests.SystemInitiallySelected = $true
    $systemStart = Get-StartIconPoint
    $report.Samples.SystemStripeContrast = Measure-Background 12 'system-background'
    $report.Samples.SystemWideStripeContrast = Measure-Background 120 'system-background-wide'

    [ContourBackdropValidation.Native]::Select($selector, [BackdropChoice]::Translucent)
    $report.Samples.TranslucentHelperPid = Wait-State { (Get-BackdropHelpers).Id } {
        param($ids) @($ids).Count -eq 1 -and $null -ne $ids
    } 'Translucency did not start one TranslucentTB helper in the guest.'
    $report.Samples.TranslucentStripeContrast = Wait-State {
        $report.Samples.TranslucentStripeContrast = Measure-Background 12 'translucent-background'
        $report.Samples.TranslucentStripeContrast
    } { param($contrast) $contrast -gt $report.Samples.SystemStripeContrast + 12 } `
        'The narrow stripes did not become visibly stronger through the translucent background.'
    $translucentStart = Get-StartIconPoint
    $report.Samples.TranslucentStyle = [ContourBackdropValidation.Native]::Read()
    if (-not ($report.Samples.TranslucentStyle.Compact -and (Test-NativeStyle $report.Samples.TranslucentStyle $report.Samples.InitialStyle))) {
        throw 'Translucency changed the native taskbar window styles or alpha, or created a separate acrylic window.'
    }
    $report.Tests.TranslucencyApplies = $true

    [ContourBackdropValidation.Native]::Select($selector, [BackdropChoice]::Blur)
    $report.Samples.BlurStripeContrast = Wait-State {
        $report.Samples.BlurStripeContrast = Measure-Background 12 'blurred-background'
        $report.Samples.BlurStripeContrast
    } { param($contrast) $contrast -lt $report.Samples.TranslucentStripeContrast * 0.65 } `
        'Blur did not substantially reduce the contrast of the narrow stripes compared with translucency.'
    $blurStart = Get-StartIconPoint
    $report.Samples.BlurWideStripeContrast = Measure-Background 120 'blurred-background-wide'
    if ($report.Samples.BlurWideStripeContrast -le [Math]::Max(8, $report.Samples.SystemWideStripeContrast + 6) -or
        $report.Samples.BlurWideStripeContrast -le $report.Samples.BlurStripeContrast + 6) {
        throw 'Blur hid the narrow stripes but did not preserve visible contrast from the wider stripes.'
    }
    $report.Tests.BackgroundVisiblyBlurs = $true
    $report.Samples.BlurStyle = [ContourBackdropValidation.Native]::Read()
    if (-not ($report.Samples.BlurStyle.Compact -and (Test-NativeStyle $report.Samples.BlurStyle $report.Samples.InitialStyle))) {
        throw 'Blur changed the native taskbar window styles or alpha, or created a separate acrylic window.'
    }
    $report.Tests.ModesPreserveNativeWindowStyle = $true

    [ContourBackdropValidation.Native]::Select($selector, [BackdropChoice]::Opaque)
    $report.Samples.OpaqueBackground = Wait-State {
        $contrast = Measure-Background 120 'opaque-background'
        [pscustomobject]@{
            Contrast = $contrast
            BlackFraction = [ContourBackdropValidation.Native]::BlackFraction((Join-Path $output 'opaque-background.png'), $true)
        }
    } { param($sample) $sample.BlackFraction -gt 0.5 -and $sample.Contrast -lt 15 } 'Opaque did not render a black taskbar background.'
    $opaqueStart = Get-StartIconPoint
    $report.Tests.OpaqueIsBlack = $true

    [ContourBackdropValidation.Native]::Select($selector, [BackdropChoice]::Transparent)
    $report.Samples.TransparentStripeContrast = Wait-State { Measure-Background 12 'transparent-background' } {
        param($contrast) $contrast -gt ($report.Samples.TranslucentStripeContrast + 12) -and $contrast -gt 320
    } 'Transparent did not reveal the sharp background without a tint.'
    $transparentStart = Get-StartIconPoint
    $report.Tests.TransparentRevealsBackground = $true

    [ContourBackdropValidation.Native]::Select($selector, [BackdropChoice]::Acrylic)
    $report.Samples.AcrylicStripeContrast = Wait-State { Measure-Background 12 'acrylic-background' } {
        param($contrast) $contrast -lt ($report.Samples.TransparentStripeContrast * 0.65)
    } 'Acrylic did not soften the narrow stripes.'
    $acrylicStart = Get-StartIconPoint
    $report.Samples.AcrylicWideStripeContrast = Measure-Background 120 'acrylic-background-wide'
    if ($report.Samples.AcrylicWideStripeContrast -le ($report.Samples.AcrylicStripeContrast + 6)) {
        throw 'Acrylic did not preserve the wider backdrop pattern.'
    }
    $report.Tests.AcrylicApplies = $true

    $systemImage = Join-Path $output 'system-background.png'
    $report.Samples.TranslucentStartIcon = [ContourBackdropValidation.Native]::CompareStartIcon(
        $systemImage, $systemStart, (Join-Path $output 'translucent-background.png'), $translucentStart)
    $report.Samples.BlurStartIcon = [ContourBackdropValidation.Native]::CompareStartIcon(
        $systemImage, $systemStart, (Join-Path $output 'blurred-background.png'), $blurStart)
    $report.Samples.OpaqueStartIcon = [ContourBackdropValidation.Native]::CompareStartIcon(
        $systemImage, $systemStart, (Join-Path $output 'opaque-background.png'), $opaqueStart)
    $report.Samples.TransparentStartIcon = [ContourBackdropValidation.Native]::CompareStartIcon(
        $systemImage, $systemStart, (Join-Path $output 'transparent-background.png'), $transparentStart)
    $report.Samples.AcrylicStartIcon = [ContourBackdropValidation.Native]::CompareStartIcon(
        $systemImage, $systemStart, (Join-Path $output 'acrylic-background.png'), $acrylicStart)
    foreach ($comparison in $report.Samples.TranslucentStartIcon, $report.Samples.BlurStartIcon,
            $report.Samples.OpaqueStartIcon, $report.Samples.TransparentStartIcon, $report.Samples.AcrylicStartIcon) {
        if ($comparison.MedianRedDifference -gt 2 -or $comparison.MedianGreenDifference -gt 2 -or $comparison.MedianBlueDifference -gt 2) {
            throw 'Backdrop modes changed the RGB values of the opaque interior of the native Start icon.'
        }
    }
    $report.Tests.StartIconColorsPreserved = $true

    if (-not [ContourBackdropValidation.Native]::ToggleStandardShape($selector)) { throw 'The standard shape control was unavailable.' }
    $null = Wait-State { [ContourBackdropValidation.Native]::Read() } { param($state) -not $state.Compact } `
        'The standard shape was not restored.'
    foreach ($option in [BackdropChoice]::Opaque, [BackdropChoice]::Transparent, [BackdropChoice]::Acrylic) {
        [ContourBackdropValidation.Native]::Select($selector, $option)
        $report.Samples['Standard' + $option] = Wait-State {
            $contrast = Measure-Background 12 "standard-$option" $false
            [pscustomobject]@{
                Contrast = $contrast
                BlackFraction = [ContourBackdropValidation.Native]::BlackFraction((Join-Path $output "standard-$option.png"), $false)
            }
        } {
            param($sample)
            switch ($option) {
                Opaque { $sample.BlackFraction -gt 0.75 }
                Transparent { $sample.Contrast -gt 320 }
                Acrylic { $sample.Contrast -lt 100 -and $sample.BlackFraction -lt 0.2 }
            }
        } "$option did not apply in the standard shape."
    }
    if (-not [ContourBackdropValidation.Native]::ToggleStandardShape($selector)) { throw 'The compact shape control was unavailable.' }
    $null = Wait-State { [ContourBackdropValidation.Native]::Read() } { param($state) $state.Compact } `
        'The compact taskbar was not restored.'
    $report.Tests.StandardShapeSupportsNewModes = $true

    [ContourBackdropValidation.Native]::Select($selector, [BackdropChoice]::Normal)
    $report.Samples.RestoredSystemWideStripeContrast = Wait-State {
        $report.Samples.RestoredSystemWideStripeContrast = Measure-Background 120 'restored-system-background-wide'
        $report.Samples.RestoredSystemWideStripeContrast
    } { param($contrast) [Math]::Abs($contrast - $report.Samples.SystemWideStripeContrast) -le 5 } `
        'Returning to System did not restore the original background in the compact layout.'
    $report.Samples.RestoredSystemStyle = [ContourBackdropValidation.Native]::Read()
    if (-not ($report.Samples.RestoredSystemStyle.Compact -and (Test-NativeStyle $report.Samples.RestoredSystemStyle $report.Samples.InitialStyle))) {
        throw 'Returning to System left modified taskbar styles, alpha, or a separate acrylic window.'
    }
    $report.Tests.ReturningToSystemRestoresBackground = $true

    [ContourBackdropValidation.Native]::Select($selector, [BackdropChoice]::Blur)
    $report.Samples.ReappliedBlurWideStripeContrast = Wait-State { Measure-Background 120 'reapplied-blur-background-wide' } {
        param($contrast) [Math]::Abs($contrast - $report.Samples.BlurWideStripeContrast) -le 5 -and (Get-BackdropHelpers).Count -eq 1
    } 'Blur did not reapply before the exit test.'
    $backdropPreference = Join-Path (Join-Path $env:LOCALAPPDATA 'ContourBar') 'backdrop.txt'
    if ((Get-Content -LiteralPath $backdropPreference -Raw).Trim() -ne '2') {
        throw 'The selected blur mode was not saved in backdrop.txt.'
    }
    Stop-ContourBar $process
    $report.Samples.ExitedStyle = Wait-State { [ContourBackdropValidation.Native]::Read() } {
        param($state) (Test-NativeStyle $state $report.Samples.InitialStyle) -and -not $state.Compact -and (Get-BackdropHelpers).Count -eq 0
    } 'ContourBar exit left the helper running or the stock taskbar modified.'
    $report.Samples.ExitedStockStripeContrast = Measure-Background 12 'restored-stock-background' $false
    $report.Samples.ExitedStockWideStripeContrast = Measure-Background 120 'restored-stock-background-wide' $false
    if ([Math]::Abs($report.Samples.ExitedStockStripeContrast - $report.Samples.StockStripeContrast) -gt 5 -or
        [Math]::Abs($report.Samples.ExitedStockWideStripeContrast - $report.Samples.StockWideStripeContrast) -gt 5) {
        throw 'ContourBar exit left the stock taskbar background visually changed.'
    }
    $report.Tests.ExitRestoresTaskbarAndStopsHelper = $true

    $process.Dispose()
    $process = Start-Process -FilePath $exe -PassThru
    $selector = Wait-State { [ContourBackdropValidation.Native]::FindSettingsCombo($process.Id) } {
        param($handle) $handle -ne [IntPtr]::Zero
    } 'Settings did not reopen after restarting ContourBar.'
    if ([ContourBackdropValidation.Native]::Selection($selector) -ne [int][BackdropChoice]::Blur) { throw 'Restart did not retain the chosen blur mode.' }
    $null = Wait-State { [ContourBackdropValidation.Native]::Read() } {
        param($state) $state.Compact -and (Test-NativeStyle $state $report.Samples.InitialStyle) -and (Get-BackdropHelpers).Count -eq 1
    } 'Restart did not restore the compact taskbar and its background helper.'
    $report.Samples.RestartedBlurWideStripeContrast = Wait-State { Measure-Background 120 'restarted-blur-background-wide' } {
        param($contrast) [Math]::Abs($contrast - $report.Samples.BlurWideStripeContrast) -le 5
    } 'Restart retained the selection but did not reapply the blurred background.'
    $report.Tests.SelectionPersists = $true
} catch {
    $report.Errors += ($_ | Out-String).Trim()
} finally {
    try { Stop-ContourBar $process } catch { $report.Errors += $_.Exception.Message }
    if ($null -ne $process) { $process.Dispose() }
    if ($null -ne $originalCursor) { [Windows.Forms.Cursor]::Position = $originalCursor }
    foreach ($preference in $preferences) {
        try {
            if (-not $preference.Prepared) { continue }
            if ($null -ne $preference.OriginalBytes) {
                [IO.File]::WriteAllBytes($preference.Path, $preference.OriginalBytes)
            } elseif (Test-Path -LiteralPath $preference.Path -PathType Leaf) {
                Remove-Item -LiteralPath $preference.Path -Force
            }
        } catch { $report.Errors += $_.Exception.Message }
    }
    $report.Passed = $report.Errors.Count -eq 0 -and ($report.Tests.Values -notcontains $false)
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $reportPath -Encoding UTF8
}
if (-not $report.Passed) { exit 1 }
