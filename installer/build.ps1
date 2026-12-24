[CmdletBinding()]
param([switch]$PrepareOnly)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $payload = New-Item -ItemType Directory -Path 'payload' -Force
    $releases = @(Get-Content -Raw 'catalog.json' | ConvertFrom-Json)
    $releases += [pscustomobject]@{ mod = (Get-Content -Raw 'bedrock.json' | ConvertFrom-Json) }
    foreach ($release in $releases) {
        foreach ($item in @($release.mod, $release.api)) {
            if (!$item) { continue }
            $file = Join-Path $payload.FullName $item.name
            if (!(Test-Path -LiteralPath $file)) {
                $name = [Uri]::EscapeDataString($item.name)
                $url = if ($item -eq $release.mod) {
                    "https://github.com/jyoung2000/mCo-op/releases/download/$($item.source)/$name"
                } else {
                    "https://maven.fabricmc.net/net/fabricmc/fabric-api/fabric-api/$($item.source)/$name"
                }
                $temp = "$file.$([guid]::NewGuid()).tmp"
                try {
                    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $temp
                    if ((Get-FileHash -LiteralPath $temp).Hash -ne $item.hash) { throw "Download mismatch for $name" }
                    [IO.File]::Move($temp, $file)
                } finally {
                    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
                }
            }
            if ((Get-FileHash -LiteralPath $file).Hash -ne $item.hash) { throw "Hash mismatch for $file" }
            Write-Host "Verified $($item.name)"
        }
    }
    if (!$PrepareOnly) {
        dotnet run --project Checks -c Release
        if ($LASTEXITCODE) { throw 'Installer checks failed' }
        dotnet publish App -c Release -r win-x64 --self-contained true -o publish -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None
        if ($LASTEXITCODE) { throw 'Publish failed' }
        Get-FileHash -LiteralPath 'publish/MCo-op-Installer.exe' | Format-List
    }
} finally {
    Pop-Location
}
