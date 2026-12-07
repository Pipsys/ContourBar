[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [ValidateRange(1, 20)][int]$Iterations = 6,
    [ValidateRange(1, 120)][int]$IdleSeconds = 5
)

$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount') {
    throw 'Run this interactive validation only inside Windows Sandbox.'
}
$machine = Get-CimInstance -ClassName Win32_ComputerSystem
if ($machine.Manufacturer -ne 'Microsoft Corporation' -or $machine.Model -ne 'Virtual Machine') {
    throw 'Expected the Windows Sandbox virtual machine.'
}

New-Item -Path $OutputDirectory -ItemType Directory -Force | Out-Null
$reportPath = Join-Path $OutputDirectory 'stability.json'
$windows = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$report = [ordered]@{
    Passed = $false
    Windows = @{ Version = $windows.DisplayVersion; Build = "$($windows.CurrentBuildNumber).$($windows.UBR)" }
    ExecutableSha256 = $null
    Tests = [ordered]@{ SearchOpened = $false; StartOpened = $false; StableRegion = $false; RestoredOnExit = $false }
    Baseline = $null
    Restored = $null
    Phases = New-Object 'System.Collections.Generic.List[object]'
    Samples = New-Object 'System.Collections.Generic.List[object]'
    Errors = New-Object 'System.Collections.Generic.List[string]'
}

# Use the same rounded-region measurement as the existing functional test.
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
    throw 'The functional test region sampler could not be loaded.'
}
Add-Type -TypeDefinition $regionSource.Right.Expression.Value -Language CSharp
Add-Type -AssemblyName WindowsBase, UIAutomationTypes, UIAutomationClient
Add-Type -TypeDefinition @"
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace ContourStability
{
    public static class Input
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extraInfo);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extraInfo);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        public static string Foreground()
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            if (pid == 0)
                return "";
            try
            {
                using (var process = Process.GetProcessById((int)pid))
                    return process.ProcessName;
            }
            catch (InvalidOperationException)
            {
                return "";
            }
            catch (ArgumentException)
            {
                return "";
            }
        }

        public static void Tap(byte key)
        {
            keybd_event(key, 0, 0, UIntPtr.Zero);
            keybd_event(key, 0, 2, UIntPtr.Zero);
        }

        public static void OpenSearch()
        {
            keybd_event(0x5B, 0, 0, UIntPtr.Zero);
            Tap(0x53);
            keybd_event(0x5B, 0, 2, UIntPtr.Zero);
        }

        public static void Click(int x, int y)
        {
            if (!SetCursorPos(x, y))
                throw new InvalidOperationException("Cannot position the mouse inside the guest desktop.");
            Thread.Sleep(100);
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero);
        }

        public static void ClickOutsideFlyouts()
        {
            Click(15, (int)(GetSystemMetrics(1) * 0.8));
        }
    }
}
"@ -Language CSharp
[void][ContourValidation.Native]::SetThreadDpiAwarenessContext([IntPtr](-4))

function Test-Compact($Geometry) {
    $Geometry.Found -and $Geometry.Rounded -and $Geometry.DockWidth -gt 40 -and
        $Geometry.DockWidth -lt ($Geometry.TaskbarWidth - 24)
}

function Invoke-TaskbarClick([string]$Id) {
    $taskbar = [ContourStability.Input]::FindWindow('Shell_TrayWnd', $null)
    if ($taskbar -eq [IntPtr]::Zero) { throw 'Taskbar window is unavailable.' }
    $root = [Windows.Automation.AutomationElement]::FromHandle($taskbar)
    $condition = [Windows.Automation.PropertyCondition]::new(
        [Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $control = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
        if ($control) { break }
        Start-Sleep -Milliseconds 75
    } while ($timer.ElapsedMilliseconds -lt 3000)
    if ($null -eq $control -or $control.Current.BoundingRectangle.IsEmpty) {
        throw "Taskbar control $Id is unavailable."
    }
    $point = $control.Current.BoundingRectangle
    [ContourStability.Input]::Click([int]($point.X + $point.Width / 2), [int]($point.Y + $point.Height / 2))
}

$runTimer = [Diagnostics.Stopwatch]::StartNew()
function Measure-Phase([string]$Phase, [int]$DurationMs, [string]$ForegroundPattern = '') {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $seen = $false
    [long]$missingSince = -1
    [long]$longestMissing = 0
    $invalid = 0
    do {
        $geometry = [ContourValidation.Native]::Read()
        $foreground = [ContourStability.Input]::Foreground()
        $compact = Test-Compact $geometry
        $now = $timer.ElapsedMilliseconds
        if ($ForegroundPattern -and $foreground -match $ForegroundPattern) { $seen = $true }
        if (-not $compact) {
            $invalid++
            if ($missingSince -lt 0) { $missingSince = $now }
        } elseif ($missingSince -ge 0) {
            $longestMissing = [Math]::Max($longestMissing, ($now - $missingSince))
            $missingSince = -1
        }
        $report.Samples.Add([pscustomobject]@{
            Phase = $Phase
            Ms = $runTimer.ElapsedMilliseconds
            Foreground = $foreground
            Compact = [bool]$compact
            Region = $geometry.RegionKind
            Width = $geometry.TaskbarWidth
            DockLeft = $geometry.DockLeft
            DockWidth = $geometry.DockWidth
            Runs = $geometry.VisibleRuns
        })
        Start-Sleep -Milliseconds 40
    } while ($timer.ElapsedMilliseconds -lt $DurationMs)
    if ($missingSince -ge 0) {
        $longestMissing = [Math]::Max($longestMissing, ($timer.ElapsedMilliseconds - $missingSince))
    }
    $summary = [pscustomobject]@{
        Name = $Phase
        ForegroundSeen = $seen
        NonCompactSamples = $invalid
        LongestNonCompactMs = $longestMissing
    }
    $report.Phases.Add($summary)
    $summary
}

function Wait-Region([scriptblock]$Matches, [int]$TimeoutMs) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $geometry = [ContourValidation.Native]::Read()
        if (& $Matches $geometry) { return $geometry }
        Start-Sleep -Milliseconds 100
    } while ($timer.ElapsedMilliseconds -lt $TimeoutMs)
}

$searchPattern = '^Search(Host|App|UI)$'
# On newer shell layouts the actual Start flyout also takes foreground focus through SearchHost.
# Start is invoked by clicking StartButton after dismissing the Search flyout.
$startPattern = '^(StartMenuExperienceHost|SearchHost)$'
$dockProcess = $null
try {
    $exe = (Resolve-Path -LiteralPath $ExePath).Path
    if (Get-Process -Name ContourBar -ErrorAction SilentlyContinue) {
        throw 'Close the existing ContourBar preview before validating the test executable.'
    }
    [ContourStability.Input]::Tap(0x1B)
    [ContourStability.Input]::ClickOutsideFlyouts()
    Start-Sleep -Milliseconds 300
    $report.ExecutableSha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    $report.Baseline = Wait-Region { param($g) $g.Found -and -not (Test-Compact $g) } 5000
    if ($null -eq $report.Baseline) { throw 'Could not establish the unmodified taskbar baseline.' }

    $trace = Join-Path $OutputDirectory 'app.log'
    $dockProcess = Start-Process -FilePath $exe -ArgumentList @('--log', ('"{0}"' -f $trace)) -PassThru -WindowStyle Hidden
    if (-not (Wait-Region { param($g) Test-Compact $g } 10000)) {
        throw 'ContourBar did not make the taskbar compact.'
    }

    $report.Tests.SearchOpened = $true
    $report.Tests.StartOpened = $true
    for ($iteration = 1; $iteration -le $Iterations; $iteration++) {
        if ($iteration % 2 -eq 0) {
            Invoke-TaskbarClick 'SearchButton'
            $search = Measure-Phase "SearchMouse-$iteration" 2300 $searchPattern
        } else {
            [ContourStability.Input]::OpenSearch()
            $search = Measure-Phase "SearchKeyboard-$iteration" 2300 $searchPattern
        }
        if (-not $search.ForegroundSeen) {
            $report.Tests.SearchOpened = $false
            $report.Errors.Add("Search did not receive focus in iteration $iteration.")
        }
        [ContourStability.Input]::Tap(0x1B)
        $null = Measure-Phase "SearchClosed-$iteration" 1600
        [ContourStability.Input]::ClickOutsideFlyouts()
        Start-Sleep -Milliseconds 250

        Invoke-TaskbarClick 'StartButton'
        $start = Measure-Phase "StartMouse-$iteration" 1800 $startPattern
        if (-not $start.ForegroundSeen) {
            $report.Tests.StartOpened = $false
            $report.Errors.Add("Start did not receive focus in iteration $iteration.")
        }
        [ContourStability.Input]::Tap(0x1B)
        $null = Measure-Phase "StartClosed-$iteration" 1600
        [ContourStability.Input]::ClickOutsideFlyouts()
        Start-Sleep -Milliseconds 250
    }
    $null = Measure-Phase 'Idle' ($IdleSeconds * 1000)
    $badPhases = @($report.Phases | Where-Object { $_.LongestNonCompactMs -gt 150 })
    $report.Tests.StableRegion = -not $dockProcess.HasExited -and $badPhases.Count -eq 0
    foreach ($badPhase in $badPhases) {
        $report.Errors.Add("$($badPhase.Name): taskbar lost compact region for $($badPhase.LongestNonCompactMs) ms.")
    }
} catch {
    $report.Errors.Add($_.Exception.Message)
} finally {
    if ([ContourStability.Input]::Foreground() -match ($searchPattern + '|' + $startPattern)) {
        [ContourStability.Input]::Tap(0x1B)
    }
    [ContourStability.Input]::ClickOutsideFlyouts()
    if ($null -ne $dockProcess) {
        try {
            if (-not $dockProcess.HasExited) {
                $stop = Start-Process -FilePath $exe -ArgumentList '--exit' -PassThru -WindowStyle Hidden
                if (-not $stop.WaitForExit(5000) -or -not $dockProcess.WaitForExit(5000)) {
                    throw 'ContourBar did not exit cleanly.'
                }
            }
            $report.Restored = Wait-Region {
                param($g)
                $g.Found -and $g.RegionKind -eq $report.Baseline.RegionKind -and
                    $g.DockLeft -eq $report.Baseline.DockLeft -and $g.DockWidth -eq $report.Baseline.DockWidth
            } 5000
            $report.Tests.RestoredOnExit = $null -ne $report.Restored
            if (-not $report.Tests.RestoredOnExit) { throw 'The original taskbar region did not return.' }
        } catch {
            $report.Errors.Add($_.Exception.Message)
        }
    }
    $report.Passed = -not $report.Errors.Count -and $report.Tests.Values -notcontains $false
    $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $reportPath -Encoding UTF8
}
if (-not $report.Passed) { exit 1 }
