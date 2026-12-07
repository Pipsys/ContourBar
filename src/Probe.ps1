$ErrorActionPreference = 'Stop'
$log = 'C:\ContourResult\probe.txt'
Start-Transcript -LiteralPath $log
try {
    Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' |
        Format-List EditionID, DisplayVersion, CurrentBuild, UBR
    Get-Item "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, WindowsBase
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class ProbeNative {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll")]
    public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
}
'@
    [ProbeNative]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
    $tray = [IntPtr]::Zero
    for ($i = 0; $i -lt 25 -and $tray -eq [IntPtr]::Zero; $i++) {
        $tray = [ProbeNative]::FindWindow('Shell_TrayWnd', $null)
        if ($tray -eq [IntPtr]::Zero) { Start-Sleep -Seconds 1 }
    }
    if ($tray -eq [IntPtr]::Zero) { throw 'No Explorer taskbar' }
    Start-Sleep -Seconds 2
    $root = [Windows.Automation.AutomationElement]::FromHandle($tray)
    $walker = [Windows.Automation.TreeWalker]::RawViewWalker
    function Write-Element($element, [int]$depth) {
        $properties = $element.Current
        '{0}{1} | {2} | {3} | screen={4} | {5}' -f ('  ' * $depth), $properties.AutomationId,
            $properties.ClassName, $properties.BoundingRectangle, (-not $properties.IsOffscreen), $properties.Name
        if ($depth -lt 10) {
            $child = $walker.GetFirstChild($element)
            while ($null -ne $child) {
                Write-Element $child ($depth + 1)
                $child = $walker.GetNextSibling($child)
            }
        }
    }
    Write-Element $root 0
    'Probe complete'
} catch {
    $_ | Out-String | Write-Host
    exit 1
} finally {
    Stop-Transcript
}
