$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'src'
$vendor = Join-Path $source 'vendor\TranslucentTB-2026.4'
if (-not (Get-ChildItem -LiteralPath $vendor -Filter 'TranslucentTB-portable-*.zip' -File)) {
    throw 'Run .\src\Restore-Dependencies.ps1 before starting the offline sandbox.'
}
$results = New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot 'sandbox-results') -Force
$config = Join-Path $results.FullName 'ContourTest.wsb'

[xml]$sandbox = @'
<Configuration>
  <Networking>Disable</Networking>
  <ClipboardRedirection>Disable</ClipboardRedirection>
  <AudioInput>Disable</AudioInput>
  <ProtectedClient>Enable</ProtectedClient>
  <MappedFolders>
    <MappedFolder>
      <HostFolder />
      <SandboxFolder>C:\ContourSource</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
    <MappedFolder>
      <HostFolder />
      <SandboxFolder>C:\ContourResult</SandboxFolder>
      <ReadOnly>false</ReadOnly>
    </MappedFolder>
  </MappedFolders>
  <LogonCommand>
    <Command>powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File C:\ContourSource\RunTest.ps1</Command>
  </LogonCommand>
</Configuration>
'@
$sandbox.SelectSingleNode('/Configuration/MappedFolders/MappedFolder[1]/HostFolder').InnerText = $source
$sandbox.SelectSingleNode('/Configuration/MappedFolders/MappedFolder[2]/HostFolder').InnerText = $results.FullName
$sandbox.Save($config)

Start-Process -FilePath (Join-Path $env:windir 'System32\WindowsSandbox.exe') -ArgumentList ('"{0}"' -f $config)
