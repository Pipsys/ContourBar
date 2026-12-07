[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
New-Item -Path $OutputDirectory -ItemType Directory -Force | Out-Null
$logPath = Join-Path $OutputDirectory 'validation.log'
$reportPath = Join-Path $OutputDirectory 'validation.json'

function Write-TestLog([string]$Message) {
    ('{0:HH:mm:ss.fff} {1}' -f (Get-Date), $Message) | Add-Content -LiteralPath $logPath -Encoding UTF8
}

$report = [ordered]@{
    Passed = $false
    Windows = $null
    Tests = [ordered]@{
        RoundedAndCompact = $false
        ExpandsForNewWindow = $false
        ShrinksAfterClosingWindow = $false
        RestoresOnExit = $false
    }
    Samples = [ordered]@{}
    Screenshots = @()
    Errors = @()
}

$native = @'
using System;
using System.Runtime.InteropServices;

namespace ContourValidation
{
    public sealed class Sample
    {
        public bool Found { get; set; }
        public int TaskbarWidth { get; set; }
        public int TaskbarHeight { get; set; }
        public int RegionKind { get; set; }
        public int DockLeft { get; set; }
        public int DockWidth { get; set; }
        public int VisibleRuns { get; set; }
        public bool Rounded { get; set; }
    }

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [DllImport("user32.dll")]
        private static extern int GetWindowRgn(IntPtr window, IntPtr region);

        [DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

        [DllImport("gdi32.dll")]
        private static extern bool PtInRegion(IntPtr region, int x, int y);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);

        [DllImport("user32.dll")]
        public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        public static Sample Read()
        {
            Sample sample = new Sample();
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            Rect rect;
            if (taskbar == IntPtr.Zero || !GetWindowRect(taskbar, out rect))
                return sample;

            sample.TaskbarWidth = rect.Right - rect.Left;
            sample.TaskbarHeight = rect.Bottom - rect.Top;
            sample.Found = sample.TaskbarWidth > 0 && sample.TaskbarHeight > 0;
            if (!sample.Found)
                return sample;

            IntPtr region = CreateRectRgn(0, 0, 0, 0);
            if (region == IntPtr.Zero)
                throw new InvalidOperationException("CreateRectRgn failed.");

            try
            {
                sample.RegionKind = GetWindowRgn(taskbar, region);
                if (sample.RegionKind == 0)
                {
                    sample.DockWidth = sample.TaskbarWidth;
                    sample.VisibleRuns = 1;
                    return sample;
                }

                int midX = sample.TaskbarWidth / 2;
                int midY = sample.TaskbarHeight / 2;
                int bestDistance = Int32.MaxValue;
                int next = 0;
                while (next < sample.TaskbarWidth)
                {
                    if (!PtInRegion(region, next, midY))
                    {
                        next++;
                        continue;
                    }

                    int left = next;
                    do { next++; }
                    while (next < sample.TaskbarWidth && PtInRegion(region, next, midY));

                    sample.VisibleRuns++;
                    int distance = Math.Max(0, Math.Max(left - midX, midX - (next - 1)));
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        sample.DockLeft = left;
                        sample.DockWidth = next - left;
                    }
                }

                if (sample.DockWidth > 2)
                {
                    int dockCenter = sample.DockLeft + sample.DockWidth / 2;
                    int top = midY;
                    int bottom = midY;
                    while (top > 0 && PtInRegion(region, dockCenter, top - 1))
                        top--;
                    while (bottom < sample.TaskbarHeight - 1 && PtInRegion(region, dockCenter, bottom + 1))
                        bottom++;

                    int right = sample.DockLeft + sample.DockWidth - 1;
                    sample.Rounded = bottom - top > 4
                        && !PtInRegion(region, sample.DockLeft, top)
                        && !PtInRegion(region, right, top)
                        && !PtInRegion(region, sample.DockLeft, bottom)
                        && !PtInRegion(region, right, bottom);
                }
                return sample;
            }
            finally
            {
                DeleteObject(region);
            }
        }

        public static void ResetDefaultRegion()
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            if (taskbar != IntPtr.Zero)
                SetWindowRgn(taskbar, IntPtr.Zero, true);
        }
    }
}
'@

$testWindowSource = @'
using System;
using System.Drawing;
using System.Windows.Forms;

internal static class TestWindow
{
    [STAThread]
    private static void Main()
    {
        using (Form window = new Form())
        {
            window.Text = "ContourBar validation";
            window.StartPosition = FormStartPosition.Manual;
            window.Location = new Point(32, 64);
            window.ClientSize = new Size(280, 75);
            Application.Run(window);
        }
    }
}
'@

function Wait-Sample([scriptblock]$Condition, [string]$Description) {
    $deadline = (Get-Date).AddSeconds(15)
    $last = $null
    while ((Get-Date) -lt $deadline) {
        $sample = [ContourValidation.Native]::Read()
        if ($sample.Found -and (& $Condition $sample)) {
            if ($null -ne $last -and $last.DockWidth -eq $sample.DockWidth -and
                    $last.DockLeft -eq $sample.DockLeft -and $last.RegionKind -eq $sample.RegionKind) {
                return $sample
            }
            $last = $sample
        } else {
            $last = $null
        }
        Start-Sleep -Milliseconds 350
    }
    $sampleDetail = [ContourValidation.Native]::Read() | ConvertTo-Json -Compress
    throw "Timed out waiting for $Description. Last measurement $sampleDetail"
}

function Save-Snapshot([string]$Label, $Sample) {
    $report.Samples[$Label] = $Sample
    $sampleDetail = $Sample | ConvertTo-Json -Compress
    Write-TestLog "$Label $sampleDetail"

    $name = "$Label.png"
    try {
        $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $bitmap = New-Object System.Drawing.Bitmap($bounds.Width, $bounds.Height)
        try {
            $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
            try {
                $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
            } finally {
                $graphics.Dispose()
            }
            $bitmap.Save((Join-Path $OutputDirectory $name), [System.Drawing.Imaging.ImageFormat]::Png)
            $report.Screenshots += $name
        } finally {
            $bitmap.Dispose()
        }
    } catch {
        Write-TestLog "Screenshot $name unavailable. $($_.Exception.Message)"
    }
}

function Stop-TestWindow($Process) {
    if ($null -eq $Process -or $Process.HasExited) {
        return
    }
    if ((-not $Process.CloseMainWindow()) -or (-not $Process.WaitForExit(5000))) {
        $Process.Kill()
        $Process.WaitForExit()
    }
}

$baseline = $null
$dockProcess = $null
$testWindow = $null
$testWindowExe = Join-Path $env:TEMP ('ContourBar.Validation.' + [guid]::NewGuid().ToString('N') + '.exe')

try {
    Set-Content -LiteralPath $logPath -Value '' -Encoding UTF8
    $windows = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $report.Windows = [ordered]@{
        Edition = $windows.EditionID
        Version = $windows.DisplayVersion
        Build = '{0}.{1}' -f $windows.CurrentBuildNumber, $windows.UBR
    }
    $windowsDetail = $report.Windows | ConvertTo-Json -Compress
    Write-TestLog "Windows $windowsDetail"

    Add-Type -TypeDefinition $native -Language CSharp
    [void][ContourValidation.Native]::SetThreadDpiAwarenessContext([IntPtr](-4))
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    $compiler = @{
        TypeDefinition = $testWindowSource
        Language = 'CSharp'
        OutputAssembly = $testWindowExe
        OutputType = 'WindowsApplication'
        ReferencedAssemblies = 'System.Windows.Forms.dll', 'System.Drawing.dll'
    }
    Add-Type @compiler

    $exe = (Resolve-Path -LiteralPath $ExePath).Path
    $baseline = Wait-Sample { param($sample) $sample.TaskbarWidth -gt $sample.TaskbarHeight } 'a horizontal taskbar'
    Save-Snapshot '01-before' $baseline

    $dockProcess = Start-Process -FilePath $exe -ArgumentList '--background' -PassThru
    $compact = Wait-Sample {
        param($sample)
        $sample.Rounded -and $sample.DockWidth -gt 40 -and $sample.DockWidth -lt ($sample.TaskbarWidth - 24)
    } 'a rounded, compact dock'
    $report.Tests.RoundedAndCompact = $true
    Save-Snapshot '02-dock' $compact

    $testWindow = Start-Process -FilePath $testWindowExe -PassThru
    $expanded = Wait-Sample {
        param($sample)
        $sample.Rounded -and $sample.DockWidth -ge ($compact.DockWidth + 8)
    } 'dock expansion for a new app button'
    $report.Tests.ExpandsForNewWindow = $true
    Save-Snapshot '03-expanded' $expanded

    Stop-TestWindow $testWindow
    $shrunk = Wait-Sample {
        param($sample)
        $sample.Rounded -and [Math]::Abs($sample.DockWidth - $compact.DockWidth) -le 3
    } 'the dock to return to its initial width'
    $report.Tests.ShrinksAfterClosingWindow = $true
    Save-Snapshot '04-shrunk' $shrunk
} catch {
    $report.Errors += $_.Exception.Message
    Write-TestLog $_.Exception.Message
} finally {
    try {
        Stop-TestWindow $testWindow
    } catch {
        $report.Errors += $_.Exception.Message
        Write-TestLog $_.Exception.Message
    }

    if ($null -ne $dockProcess) {
        try {
            if (-not $dockProcess.HasExited) {
                $exitProcess = Start-Process -FilePath $exe -ArgumentList '--exit' -PassThru
                if ((-not $exitProcess.WaitForExit(5000)) -or $exitProcess.ExitCode -ne 0) {
                    throw 'ContourBar --exit failed.'
                }
                if (-not $dockProcess.WaitForExit(5000)) {
                    throw 'ContourBar did not exit.'
                }
            }
            $restored = Wait-Sample {
                param($sample)
                ($sample.RegionKind -eq $baseline.RegionKind -and $sample.DockLeft -eq $baseline.DockLeft -and
                    $sample.DockWidth -eq $baseline.DockWidth -and $sample.VisibleRuns -eq $baseline.VisibleRuns -and
                    $sample.Rounded -eq $baseline.Rounded)
            } 'the original taskbar geometry'
            $report.Tests.RestoresOnExit = $true
            Save-Snapshot '05-restored' $restored
        } catch {
            $report.Errors += $_.Exception.Message
            Write-TestLog $_.Exception.Message
            if (-not $dockProcess.HasExited) {
                $dockProcess.Kill()
                [void]$dockProcess.WaitForExit(5000)
            }
            if ($null -ne $baseline -and $baseline.RegionKind -eq 0) {
                [ContourValidation.Native]::ResetDefaultRegion()
            }
        }
    }

    if (Test-Path -LiteralPath $testWindowExe) {
        Remove-Item -LiteralPath $testWindowExe -Force
    }
    $report.Passed = ($report.Errors.Count -eq 0) -and ($report.Tests.Values -notcontains $false)
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $reportPath -Encoding UTF8
}

if (-not $report.Passed) {
    throw "ContourBar validation failed. See $reportPath."
}
