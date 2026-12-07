param(
    [string]$ResultDirectory = 'C:\ContourResult',
    [ValidateSet('Universal', 'x64', 'arm64')][string]$Architecture = 'Universal',
    [switch]$ArchiveOnly,
    [switch]$RuntimeOnly
)

$ErrorActionPreference = 'Stop'
$result = $ResultDirectory
$tempRoot = (Get-Item -LiteralPath $env:TEMP).FullName
$stage = Join-Path $tempRoot ('ContourBar.' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $stage 'src'
$test = Get-Content -LiteralPath (Join-Path $result 'validation.json') -Raw | ConvertFrom-Json
if (-not $test.Passed) {
    throw 'ContourBar did not pass validation.'
}

New-Item -ItemType Directory -Path $stage -Force | Out-Null
$app = Join-Path $result 'ContourBar.exe'
Copy-Item -LiteralPath $app -Destination $stage
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination $stage
Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'LICENSE') -Destination $stage
if ($RuntimeOnly) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'GitHub-Mark-LICENSE.txt') -Destination $stage
} else {
    New-Item -ItemType Directory -Path $source -Force | Out-Null
    foreach ($file in 'Build.ps1', 'Native.cs', 'Program.cs', 'SettingsForm.cs', 'UserSettings.cs', 'TaskbarController.cs', 'TaskbarLayout.cs',
        'TaskbarAutomation.cs', 'TaskbarBackdropEffect.cs', 'SettingsTheme.cs', 'TrayMenu.cs', 'ContourBar.ico', 'ContourBar.png',
        'GitHub-Mark.png', 'GitHub-Mark-LICENSE.txt', 'WelcomeForm.cs', 'Welcome-Art.jpg', 'UiText.cs') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $source
    }
}

$vendorName = 'TranslucentTB-2026.4'
$vendorSource = Join-Path $PSScriptRoot "vendor\$vendorName"
$correspondingSourceName = 'TranslucentTB-source-2026.4.zip'
$correspondingSource = Join-Path $vendorSource $correspondingSourceName
if (-not (Test-Path -LiteralPath $correspondingSource -PathType Leaf)) {
    throw 'Restore the corresponding TranslucentTB source archive before packaging.'
}
$vendor = New-Item -ItemType Directory -Path (Join-Path $stage "vendor\$vendorName") -Force
foreach ($file in 'LICENSE.md', 'NOTICE.md') {
    Copy-Item -LiteralPath (Join-Path $vendorSource $file) -Destination $vendor.FullName
}
if (-not $RuntimeOnly) {
    Copy-Item -LiteralPath $correspondingSource -Destination $vendor.FullName
}

$platform = $Architecture.ToLowerInvariant()
$platforms = if ($platform -eq 'universal') { @('x64', 'arm64') } else { @($platform) }
foreach ($target in $platforms) {
    Copy-Item -LiteralPath (Join-Path $vendorSource "TranslucentTB-portable-$target.zip") -Destination $vendor.FullName
}

$archiveName = if ($platform -eq 'universal') { 'ContourBar' } else { "ContourBar-$platform" }
if ($RuntimeOnly) {
    $archiveName += '-runtime'
    Copy-Item -LiteralPath $correspondingSource -Destination (Join-Path $result $correspondingSourceName) -Force
}
$archive = Join-Path $result ($archiveName + '.zip')
Compress-Archive -LiteralPath (Get-ChildItem -LiteralPath $stage | Select-Object -ExpandProperty FullName) -DestinationPath $archive -CompressionLevel Optimal -Force
$generatedStage = Get-Item -LiteralPath $stage
if ($generatedStage.Parent.FullName -eq $tempRoot -and $generatedStage.Name -like 'ContourBar.*' -and
    -not ($generatedStage.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    Remove-Item -LiteralPath $generatedStage.FullName -Recurse -Force
}
if ($ArchiveOnly) {
    $archive
    return
}
$previewName = if ($platform -eq 'universal') { 'ContourBarPreview' } else { "ContourBarPreview-$platform" }
if ($RuntimeOnly) { $previewName += '-runtime' }
$preview = Join-Path $env:LOCALAPPDATA $previewName
Expand-Archive -LiteralPath $archive -DestinationPath $preview -Force
$previewApp = Join-Path $preview 'ContourBar.exe'
if ((Get-FileHash -LiteralPath $previewApp).Hash -ne (Get-FileHash -LiteralPath $app).Hash) {
    throw 'The archived executable differs from the tested executable.'
}

$previewLog = Join-Path $result 'preview.txt'
$process = Start-Process -FilePath $previewApp -WindowStyle Hidden -ArgumentList '--log', $previewLog -PassThru
for ($i = 0; $i -lt 30 -and -not (Test-Path -LiteralPath $previewLog); $i++) {
    Start-Sleep -Milliseconds 200
}
if ($process.HasExited -or -not (Test-Path -LiteralPath $previewLog)) {
    throw 'The archived executable did not start in Windows Sandbox.'
}
