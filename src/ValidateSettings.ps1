[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount') {
    throw 'Run this interactive validation only inside Windows Sandbox.'
}
$machine = Get-CimInstance -ClassName Win32_ComputerSystem
if ($machine.Manufacturer -ne 'Microsoft Corporation' -or $machine.Model -ne 'Virtual Machine') {
    throw 'Expected the Windows Sandbox virtual machine.'
}

$exe = (Resolve-Path -LiteralPath $ExePath).Path
New-Item -Path $OutputDirectory -ItemType Directory -Force | Out-Null
$reportPath = Join-Path $OutputDirectory 'settings-validation.json'
$windows = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$report = [ordered]@{
    Passed = $false
    Windows = @{ Version = $windows.DisplayVersion; Build = "$($windows.CurrentBuildNumber).$($windows.UBR)" }
    ExecutableSha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    Tests = [ordered]@{
        SettingsWindowOpens = $false
        DefaultRadius = $false
        DefaultHeight = $false
        HeightMinimumChangesShape = $false
        HeightMaximumChangesShape = $false
        RadiusZeroChangesShape = $false
        RadiusMaximumChangesShape = $false
        ToggleRestoresAndReapplies = $false
        CloseLeavesAppRunning = $false
        RelaunchReopensSettings = $false
        HiddenLaunchCanOpenSettings = $false
        RadiusPersists = $false
        HeightPersists = $false
        ResetRestoresDefaults = $false
        ExitRestoresTaskbar = $false
    }
    Samples = [ordered]@{}
    Screenshot = $null
    Errors = @()
}

$tokens = $null
$parseErrors = $null
$functionalTest = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $PSScriptRoot 'Validate.ps1'), [ref]$tokens, [ref]$parseErrors)
$regionSource = $functionalTest.Find({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left -is [Management.Automation.Language.VariableExpressionAst] -and
        $node.Left.VariablePath.UserPath -eq 'native'
}, $true)
if ($parseErrors.Count -or $null -eq $regionSource) {
    throw 'The existing taskbar sampler could not be loaded.'
}
Add-Type -TypeDefinition $regionSource.Right.Expression.Value -Language CSharp
Add-Type -AssemblyName WindowsBase, UIAutomationTypes, UIAutomationClient, System.Drawing, System.Windows.Forms

Add-Type -Language CSharp -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

namespace ContourSettingsValidation
{
    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        public struct Segment
        {
            public int CornerCut, VisibleHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string className, string windowName);
        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")]
        public static extern bool PrintWindow(IntPtr window, IntPtr deviceContext, uint flags);
        [DllImport("user32.dll")]
        private static extern int GetWindowRgn(IntPtr window, IntPtr region);
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr parameter, IntPtr data);
        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")]
        private static extern bool PtInRegion(IntPtr region, int x, int y);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr handle);

        public static void Press(IntPtr window, int key)
        {
            SendMessage(window, 0x100, (IntPtr)key, (IntPtr)1); // WM_KEYDOWN
            SendMessage(window, 0x101, (IntPtr)key, (IntPtr)unchecked((int)0xC0000001)); // WM_KEYUP
        }

        public static int TaskbarDpi()
        {
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            uint dpi = taskbar == IntPtr.Zero ? 0 : GetDpiForWindow(taskbar);
            return dpi == 0 ? 96 : (int)dpi;
        }

        public static Segment ReadSegment(int dockLeft, int dockWidth, int taskbarHeight)
        {
            Segment segment = new Segment { CornerCut = -1 };
            IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
            IntPtr region = CreateRectRgn(0, 0, 0, 0);
            if (region == IntPtr.Zero)
                throw new InvalidOperationException("Could not create the measurement region.");
            try
            {
                if (taskbar == IntPtr.Zero || GetWindowRgn(taskbar, region) == 0 || dockWidth < 3)
                    return segment;

                int centerX = dockLeft + dockWidth / 2;
                int top = taskbarHeight / 2;
                if (!PtInRegion(region, centerX, top))
                    return segment;

                int bottom = top;
                while (top > 0 && PtInRegion(region, centerX, top - 1))
                    top--;
                while (bottom < taskbarHeight - 1 && PtInRegion(region, centerX, bottom + 1))
                    bottom++;

                int cut = 0;
                while (dockLeft + cut < centerX && !PtInRegion(region, dockLeft + cut, top))
                    cut++;
                segment.CornerCut = cut;
                segment.VisibleHeight = bottom - top + 1;
                return segment;
            }
            finally { DeleteObject(region); }
        }
    }
}
'@

[void][ContourValidation.Native]::SetThreadDpiAwarenessContext([IntPtr](-4))
$titles = 'Настройки ContourBar', 'ContourBar Settings'

function Wait-State([scriptblock]$Read, [scriptblock]$Accept, [string]$Failure) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $sample = & $Read
        if (& $Accept $sample) { return $sample }
        Start-Sleep -Milliseconds 125
    } while ($timer.ElapsedMilliseconds -lt 8000)
    throw $Failure
}

function Get-SettingsWindow([int]$ProcessId) {
    $welcomeCondition = [Windows.Automation.AndCondition]::new([Windows.Automation.Condition[]]@(
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $ProcessId),
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'ContourBar')))
    $welcome = [Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [Windows.Automation.TreeScope]::Children, $welcomeCondition)
    if ($welcome -and -not $welcome.Current.IsOffscreen) {
        Click-Control (Get-Control $welcome 'BUTTON' @('Продолжить', 'Continue'))
        return
    }
    $owner = Get-Process -Id $ProcessId -ErrorAction SilentlyContinue
    if ($owner -and $owner.MainWindowHandle -ne [IntPtr]::Zero -and $owner.MainWindowTitle -in $titles) {
        [Windows.Automation.AutomationElement]::FromHandle($owner.MainWindowHandle)
    }
}

function Get-Control($Window, [string]$ClassName, [string[]]$Text = @()) {
    $controls = $Window.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition)
    $control = $controls | Where-Object {
        $_.Current.NativeWindowHandle -ne 0 -and $_.Current.ClassName -like "WindowsForms10.$ClassName.*" -and
            (-not $Text -or $_.Current.Name -in $Text)
    } | Select-Object -First 1
    if ($null -eq $control) { throw "Could not find settings control $ClassName $Text." }
    [IntPtr]$control.Current.NativeWindowHandle
}

function Read-TrackBar([IntPtr]$Control, [uint32]$Message) {
    [ContourSettingsValidation.Native]::SendMessage($Control, $Message, [IntPtr]::Zero, [IntPtr]::Zero).ToInt32()
}

function Get-TrackBar($Window, [int]$Minimum, [int]$Maximum) {
    $controls = $Window.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition)
    foreach ($control in $controls) {
        $handle = [IntPtr]$control.Current.NativeWindowHandle
        if ($handle -ne [IntPtr]::Zero -and $control.Current.ClassName -like 'WindowsForms10.msctls_trackbar32.*' -and
            (Read-TrackBar $handle 0x401) -eq $Minimum -and (Read-TrackBar $handle 0x402) -eq $Maximum) {
            return $handle
        }
    }
    throw "Could not find a settings slider with range $Minimum–$Maximum."
}

function Click-Control([IntPtr]$Control) {
    # BM_CLICK reaches the WinForms button even when the test process is in the background.
    [void][ContourSettingsValidation.Native]::SendMessage($Control, 0xF5, [IntPtr]::Zero, [IntPtr]::Zero)
}

function Read-Shape {
    $sample = [ContourValidation.Native]::Read()
    $segment = [ContourSettingsValidation.Native]::ReadSegment(
        $sample.DockLeft, $sample.DockWidth, $sample.TaskbarHeight)
    [pscustomobject]@{
        Compact = $sample.Found -and $sample.DockWidth -gt 40 -and $sample.DockWidth -lt ($sample.TaskbarWidth - 24)
        Found = $sample.Found
        DockWidth = $sample.DockWidth
        TaskbarWidth = $sample.TaskbarWidth
        TaskbarHeight = $sample.TaskbarHeight
        TaskbarDpi = [ContourSettingsValidation.Native]::TaskbarDpi()
        RegionKind = $sample.RegionKind
        Rounded = $sample.Rounded
        CornerCut = $segment.CornerCut
        VisibleHeight = $segment.VisibleHeight
    }
}

function Get-ExpectedHeight([int]$LogicalHeight, $Sample) {
    [Math]::Min($Sample.TaskbarHeight, [int][Math]::Round($LogicalHeight * $Sample.TaskbarDpi / 96.0))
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

function Save-WindowScreenshot($window) {
    $rect = New-Object 'ContourSettingsValidation.Native+Rect'
    $handle = [IntPtr]$window.Current.NativeWindowHandle
    if (-not [ContourSettingsValidation.Native]::GetWindowRect($handle, [ref]$rect)) {
        throw 'Could not find the settings window bounds for the screenshot.'
    }
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $image = New-Object System.Drawing.Bitmap($width, $height)
    $graphics = [Drawing.Graphics]::FromImage($image)
    try {
        $deviceContext = $graphics.GetHdc()
        try {
            if (-not [ContourSettingsValidation.Native]::PrintWindow($handle, $deviceContext, 2)) {
                throw 'Could not capture the settings window.'
            }
        } finally { $graphics.ReleaseHdc($deviceContext) }
        $image.Save((Join-Path $OutputDirectory 'settings.png'), [Drawing.Imaging.ImageFormat]::Png)
    } finally {
        $graphics.Dispose()
        $image.Dispose()
    }
}

$process = $null
$otherInvocation = $null
$preferences = foreach ($name in 'radius.txt', 'height.txt') {
    @{
        Path = Join-Path (Join-Path $env:LOCALAPPDATA 'ContourBar') $name
        OriginalBytes = $null
        Prepared = $false
    }
}

try {
    if (Get-Process -Name ContourBar -ErrorAction SilentlyContinue) {
        throw 'Exit the ContourBar preview in the guest before running this test.'
    }
    foreach ($preference in $preferences) {
        if (Test-Path -LiteralPath $preference.Path -PathType Leaf) {
            $preference.OriginalBytes = [IO.File]::ReadAllBytes($preference.Path)
            Remove-Item -LiteralPath $preference.Path -Force
        }
        $preference.Prepared = $true
    }

    $process = Start-Process -FilePath $exe -PassThru
    $window = Wait-State { Get-SettingsWindow $process.Id } { param($w) $null -ne $w } 'The executable did not open its settings window.'
    $report.Tests.SettingsWindowOpens = $true
    $slider = Get-TrackBar $window 0 20
    $heightSlider = Get-TrackBar $window 36 48
    $toggle = Get-Control $window 'BUTTON' @('Включить оформление', 'Enable taskbar styling')
    if ((Read-TrackBar $slider 0x400) -ne 14) { throw 'The default radius in the settings window differs from 14.' }
    if ((Read-TrackBar $heightSlider 0x400) -ne 40) { throw 'The default height in the settings window differs from 40.' }
    $report.Samples.Default = Wait-State { Read-Shape } {
        param($s)
        $s.Compact -and $s.Rounded -and $s.CornerCut -gt 0 -and
            $s.VisibleHeight -eq (Get-ExpectedHeight 40 $s)
    } 'The default compact rounded layout did not appear at the expected height.'
    $report.Tests.DefaultRadius = $true
    $report.Tests.DefaultHeight = $true

    Save-WindowScreenshot $window
    $report.Screenshot = 'settings.png'

    [ContourSettingsValidation.Native]::Press($heightSlider, 0x24) # Home
    $report.Samples.HeightMinimum = Wait-State { Read-Shape } {
        param($s)
        (Read-TrackBar $heightSlider 0x400) -eq 36 -and $s.Compact -and $s.Rounded -and
            $s.VisibleHeight -eq (Get-ExpectedHeight 36 $s) -and
            $s.DockWidth -eq $report.Samples.Default.DockWidth -and
            $s.CornerCut -eq $report.Samples.Default.CornerCut
    } 'Height 36 did not change the visible height while preserving the rounded dock.'
    $report.Tests.HeightMinimumChangesShape = $true

    [ContourSettingsValidation.Native]::Press($heightSlider, 0x23) # End
    $report.Samples.HeightMaximum = Wait-State { Read-Shape } {
        param($s)
        (Read-TrackBar $heightSlider 0x400) -eq 48 -and $s.Compact -and $s.Rounded -and
            $s.VisibleHeight -eq (Get-ExpectedHeight 48 $s) -and
            $s.DockWidth -eq $report.Samples.Default.DockWidth -and
            $s.CornerCut -eq $report.Samples.Default.CornerCut
    } 'Height 48 did not change the visible height while preserving the rounded dock.'
    if ((Read-TrackBar $slider 0x400) -ne 14) { throw 'Changing the height changed the radius slider value.' }
    $report.Tests.HeightMaximumChangesShape = $true

    [ContourSettingsValidation.Native]::Press($slider, 0x24) # Home
    $report.Samples.Zero = Wait-State { Read-Shape } {
        param($s) $s.Compact -and -not $s.Rounded -and $s.CornerCut -eq 0
    } 'Radius 0 did not make the corners square while preserving compact mode.'
    $report.Tests.RadiusZeroChangesShape = $true

    [ContourSettingsValidation.Native]::Press($slider, 0x23) # End
    $report.Samples.Maximum = Wait-State { Read-Shape } {
        param($s) $s.Compact -and $s.Rounded -and $s.CornerCut -gt $report.Samples.HeightMaximum.CornerCut
    } 'Radius 20 did not increase the visible corner cut.'
    if ((Read-TrackBar $slider 0x400) -ne 20) { throw 'The slider did not reach 20.' }
    $report.Tests.RadiusMaximumChangesShape = $true

    Click-Control $toggle
    $report.Samples.Disabled = Wait-State { Read-Shape } {
        param($s) $s.Found -and -not $s.Compact
    } 'The settings checkbox did not restore the standard taskbar.'
    Click-Control $toggle
    $report.Samples.Reenabled = Wait-State { Read-Shape } {
        param($s) $s.Compact -and $s.Rounded -and $s.CornerCut -eq $report.Samples.Maximum.CornerCut
    } 'The settings checkbox did not reapply the selected rounding.'
    $report.Tests.ToggleRestoresAndReapplies = $true

    [void][ContourSettingsValidation.Native]::SendMessage(
        [IntPtr]$window.Current.NativeWindowHandle, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) # WM_CLOSE
    $null = Wait-State { Get-SettingsWindow $process.Id } { param($w) $null -eq $w } 'Closing settings left the window visible.'
    if ($process.HasExited) { throw 'Closing settings also exited ContourBar.' }
    $report.Tests.CloseLeavesAppRunning = $true

    $otherInvocation = Start-Process -FilePath $exe -PassThru
    $window = Wait-State { Get-SettingsWindow $process.Id } { param($w) $null -ne $w } 'The second invocation did not reopen settings in the original process.'
    if (-not $otherInvocation.WaitForExit(4000) -or $otherInvocation.ExitCode -ne 0) {
        throw 'The second invocation did not exit after reopening settings.'
    }
    $report.Tests.RelaunchReopensSettings = $true

    Stop-ContourBar $process
    $report.Samples.Exited = Wait-State { Read-Shape } {
        param($s) $s.Found -and -not $s.Compact
    } 'Exiting through the ContourBar command did not restore the taskbar.'
    $report.Tests.ExitRestoresTaskbar = $true
    $process.Dispose()
    $process = Start-Process -FilePath $exe -PassThru
    $window = Wait-State { Get-SettingsWindow $process.Id } { param($w) $null -ne $w } 'Settings did not open after restarting ContourBar.'
    $slider = Get-TrackBar $window 0 20
    $heightSlider = Get-TrackBar $window 36 48
    if ((Read-TrackBar $slider 0x400) -ne 20) { throw 'The selected radius was not retained after restarting ContourBar.' }
    if ((Read-TrackBar $heightSlider 0x400) -ne 48) { throw 'The selected height was not retained after restarting ContourBar.' }
    $report.Tests.RadiusPersists = $true
    $report.Samples.Restarted = Wait-State { Read-Shape } {
        param($s) $s.Compact -and $s.Rounded -and $s.VisibleHeight -eq (Get-ExpectedHeight 48 $s)
    } 'The restored height was not applied to the dock after restarting ContourBar.'
    $report.Tests.HeightPersists = $true

    Stop-ContourBar $process
    $process.Dispose()
    $process = Start-Process -FilePath $exe -ArgumentList '--background' -WindowStyle Hidden -PassThru
    $null = Wait-State { Read-Shape } { param($s) $s.Compact } 'Background launch did not apply the selected layout.'
    if ($null -ne (Get-SettingsWindow $process.Id)) { throw 'Background launch opened settings.' }
    $otherInvocation.Dispose()
    $otherInvocation = Start-Process -FilePath $exe -PassThru
    $window = Wait-State { Get-SettingsWindow $process.Id } { param($w) $null -ne $w } 'Settings stayed hidden after opening from a background instance.'
    if (-not $otherInvocation.WaitForExit(4000) -or $otherInvocation.ExitCode -ne 0) {
        throw 'The activation helper did not exit.'
    }
    $report.Tests.HiddenLaunchCanOpenSettings = $true

    $slider = Get-TrackBar $window 0 20
    $heightSlider = Get-TrackBar $window 36 48
    $reset = Get-Control $window 'BUTTON' @('По умолчанию', 'Reset to defaults')
    Click-Control $reset
    $report.Samples.Reset = Wait-State { Read-Shape } {
        param($s)
        (Read-TrackBar $slider 0x400) -eq 14 -and (Read-TrackBar $heightSlider 0x400) -eq 40 -and
            $s.Compact -and $s.Rounded -and $s.CornerCut -eq $report.Samples.Default.CornerCut -and
            $s.VisibleHeight -eq (Get-ExpectedHeight 40 $s)
    } 'Reset did not return both sliders and the visible taskbar to their defaults.'
    $report.Tests.ResetRestoresDefaults = $true
} catch {
    $report.Errors += ($_ | Out-String).Trim()
} finally {
    try {
        Stop-ContourBar $process
        Stop-ContourBar $otherInvocation
    } catch { $report.Errors += ($_.Exception.Message) }
    if ($null -ne $process) { $process.Dispose() }
    if ($null -ne $otherInvocation) { $otherInvocation.Dispose() }

    foreach ($preference in $preferences) {
        try {
            if ($preference.Prepared) {
                if ($null -ne $preference.OriginalBytes) {
                    [IO.File]::WriteAllBytes($preference.Path, $preference.OriginalBytes)
                } elseif (Test-Path -LiteralPath $preference.Path -PathType Leaf) {
                    Remove-Item -LiteralPath $preference.Path -Force
                }
            }
        } catch { $report.Errors += ($_.Exception.Message) }
    }

    $report.Passed = $report.Errors.Count -eq 0 -and ($report.Tests.Values -notcontains $false)
    $report | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $reportPath -Encoding UTF8
}
if (-not $report.Passed) { exit 1 }
