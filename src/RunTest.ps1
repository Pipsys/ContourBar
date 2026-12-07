$ErrorActionPreference = 'Stop'
$result = 'C:\ContourResult'
$log = Join-Path $result 'build.txt'
Start-Transcript -LiteralPath $log
try {
    cmd.exe /d /c ver
    $files = 'explorer.exe', 'System32\Taskbar.dll',
        'SystemApps\MicrosoftWindows.Client.Core_cw5n1h2txyewy\Taskbar.View.dll',
        'System32\twinui.pcshell.dll', 'System32\UIAutomationCore.dll', 'System32\Windows.UI.Xaml.dll'
    $files | ForEach-Object {
        $path = Join-Path $env:windir $_
        if (Test-Path -LiteralPath $path) {
            [PSCustomObject]@{ File = $_; SHA256 = (Get-FileHash -LiteralPath $path).Hash }
        }
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $result 'modules.json') -Encoding UTF8

    $app = & (Join-Path $PSScriptRoot 'Build.ps1')
    Copy-Item -LiteralPath $app -Destination $result -Force
    & (Join-Path $PSScriptRoot 'Validate.ps1') -ExePath $app -OutputDirectory $result
    if ($LASTEXITCODE -ne 0) {
        throw "Validation exited with code $LASTEXITCODE."
    }
} catch {
    $_ | Out-String | Write-Host
    exit 1
} finally {
    Stop-Transcript
}
