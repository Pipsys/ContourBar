param(
    [string]$OutputDirectory = (Join-Path $env:LOCALAPPDATA 'ContourBarBuild')
)

$ErrorActionPreference = 'Stop'
$vendor = Join-Path $PSScriptRoot 'vendor\TranslucentTB-2026.4'
if (-not (Test-Path -LiteralPath $vendor -PathType Container)) {
    $vendor = Join-Path (Split-Path -Parent $PSScriptRoot) 'vendor\TranslucentTB-2026.4'
}
if (-not (Get-ChildItem -LiteralPath $vendor -Filter 'TranslucentTB-portable-*.zip' -File -ErrorAction SilentlyContinue)) {
    throw 'TranslucentTB files are missing. Run Restore-Dependencies.ps1 from the repository first or extract the entire release archive.'
}
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    $framework = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
}

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$executable = Join-Path $OutputDirectory 'ContourBar.exe'
$icon = Join-Path $PSScriptRoot 'ContourBar.ico'
$logo = Join-Path $PSScriptRoot 'ContourBar.png'
$gitHubMark = Join-Path $PSScriptRoot 'GitHub-Mark.png'
$welcomeArt = Join-Path $PSScriptRoot 'Welcome-Art.jpg'
$arguments = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/optimize+'
    '/codepage:65001'
    '/warnaserror+'
    "/out:$executable"
    "/win32icon:$icon"
    "/resource:$logo,ContourBar.Logo"
    "/resource:$gitHubMark,ContourBar.GitHubMark"
    "/resource:$welcomeArt,ContourBar.WelcomeArt"
    '/reference:System.Drawing.dll'
    '/reference:System.Windows.Forms.dll'
    '/reference:System.IO.Compression.dll'
    '/reference:System.IO.Compression.FileSystem.dll'
)
foreach ($assembly in 'UIAutomationClient.dll', 'UIAutomationTypes.dll', 'WindowsBase.dll') {
    $arguments += '/reference:' + (Join-Path $framework "WPF\$assembly")
}
foreach ($source in 'Native.cs', 'Program.cs', 'SettingsForm.cs', 'UserSettings.cs', 'TaskbarLayout.cs', 'TaskbarController.cs',
    'TaskbarBackdropEffect.cs', 'SettingsTheme.cs', 'TrayMenu.cs', 'WelcomeForm.cs', 'UiText.cs') {
    $arguments += Join-Path $PSScriptRoot $source
}

& $compiler @arguments
if ($LASTEXITCODE -ne 0) {
    throw "C# compiler exited with code $LASTEXITCODE."
}

$outputVendor = New-Item -ItemType Directory -Force -Path (Join-Path $OutputDirectory 'vendor')
Copy-Item -LiteralPath $vendor -Destination $outputVendor.FullName -Recurse -Force

$executable
