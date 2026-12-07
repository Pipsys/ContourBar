$ErrorActionPreference = 'Stop'
$folder = Join-Path $PSScriptRoot 'vendor\TranslucentTB-2026.4'
New-Item -ItemType Directory -Path $folder -Force | Out-Null

$release = 'https://github.com/TranslucentTB/TranslucentTB/releases/download/2026.4'
$archives = @(
    @{
        Name = 'TranslucentTB-portable-x64.zip'
        Url = "$release/TranslucentTB-portable-x64.zip"
        Sha256 = '7C0007CC1A1A1F6A3124FEE3551FC3653A301D3162AEBA78ED9ECF4CDD16AEA3'
    },
    @{
        Name = 'TranslucentTB-portable-arm64.zip'
        Url = "$release/TranslucentTB-portable-arm64.zip"
        Sha256 = '1D35F909FAD8D6619E0A42A78E221F92F84E98299AD4C0840293EF0343B12F22'
    },
    @{
        Name = 'TranslucentTB-source-2026.4.zip'
        Url = 'https://codeload.github.com/TranslucentTB/TranslucentTB/zip/refs/tags/2026.4'
        Sha256 = '07ED1709E6CA5D4C858A307F56568346FED4837DF3BBD8917372505FB3D79F36'
    }
)

foreach ($archive in $archives) {
    $path = Join-Path $folder $archive.Name
    if ((Test-Path -LiteralPath $path -PathType Leaf) -and (Get-FileHash -LiteralPath $path).Hash -eq $archive.Sha256) {
        continue
    }

    $temp = Join-Path $folder ([Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        Write-Host "Downloading $($archive.Name)"
        curl.exe --fail --location --silent --show-error --retry 2 --max-time 120 --output $temp $archive.Url
        if ($LASTEXITCODE -ne 0) {
            throw "Download failed for $($archive.Name)."
        }
        if ((Get-FileHash -LiteralPath $temp).Hash -ne $archive.Sha256) {
            throw "SHA-256 mismatch for $($archive.Name)."
        }
        Move-Item -LiteralPath $temp -Destination $path -Force
    } finally {
        if (Test-Path -LiteralPath $temp -PathType Leaf) { Remove-Item -LiteralPath $temp -Force }
    }
}

Write-Host 'TranslucentTB dependencies verified.'
