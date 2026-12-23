# Run from an interactive Windows session after build.ps1. Only click profiles made here.
#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$installer = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $installer 'publish\MCo-op-Installer.exe'
$catalog = Get-Content -LiteralPath (Join-Path $installer 'catalog.json') -Raw | ConvertFrom-Json
$token = [guid]::NewGuid().ToString('N')
$tempRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
$testRoot = Join-Path $tempRoot "MCoop UI $token"
$null = New-Item -ItemType Directory -Path $testRoot

function Wait-InstallerControl([string]$Name, [bool]$Enabled = $true) {
    $query = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $Name)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $element = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $query)
        if ($element -and $element.Current.IsEnabled -eq $Enabled) { return $element }
        Start-Sleep -Milliseconds 120
    } while ($timer.Elapsed.TotalSeconds -lt 45)
    throw "Timed out waiting for '$Name' (enabled=$Enabled)"
}

function Invoke-InstallerControl([string]$Name) {
    $control = Wait-InstallerControl $Name
    $control.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 180
}

$process = $null
try {
    $cases = foreach ($release in $catalog) {
        foreach ($loader in $release.loaders.psobject.Properties) {
            $name = "00 $($release.game) $($loader.Name) $token"
            $dir = New-Item -ItemType Directory -Path (Join-Path $testRoot $name)
            $game = $dir.FullName
            if ($loader.Name -eq 'Cleanroom') {
                $patches = New-Item -ItemType Directory -Path (Join-Path $game 'patches')
                @{name='Cleanroom';uid='net.minecraftforge';version=$loader.Value} | ConvertTo-Json |
                    Set-Content -LiteralPath (Join-Path $patches.FullName 'net.minecraftforge.json')
                @{components=@(@{uid='net.minecraft';version=$release.game},@{uid='net.minecraftforge';version=$loader.Value})} |
                    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $game 'mmc-pack.json')
                $game = (New-Item -ItemType Directory -Path (Join-Path $game '.minecraft')).FullName
            } else {
                @{name=$name;gameVersion=$release.game;baseModLoader=@{name="$($loader.Name)-$($loader.Value)"}} |
                    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $game 'minecraftinstance.json')
            }
            $files = @($release.mod)
            if ($loader.Name -eq 'Fabric') { $files += $release.api }
            [pscustomobject]@{Name=$name; Mods=(Join-Path $game 'mods'); Files=$files}
        }
    }
    $process = Start-Process -FilePath $exe -PassThru
    $null = $process.WaitForInputIdle(20000)
    for ($i=0; $i -lt 150 -and $process.MainWindowHandle -eq [IntPtr]::Zero; $i++) {
        Start-Sleep -Milliseconds 100
        $process.Refresh()
    }
    if ($process.MainWindowHandle -eq [IntPtr]::Zero) { throw "The installer did not open a window." }
    $window = [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    Invoke-InstallerControl '+ Add folder'
    (Wait-InstallerControl 'Folder path').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($testRoot)
    Invoke-InstallerControl 'Scan folder'
    foreach ($case in $cases) {
        Invoke-InstallerControl "Install · $($case.Name)"
        $null = Wait-InstallerControl "Installed · $($case.Name)" $false
        $installed = @(Get-ChildItem -LiteralPath $case.Mods -File)
        if ($installed.Count -ne $case.Files.Count) { throw "Wrong file count in $($case.Mods)" }
        foreach ($file in $case.Files) {
            $actual = Get-FileHash -LiteralPath (Join-Path $case.Mods $file.name)
            if ($actual.Hash -ne $file.hash) { throw "Unexpected file contents for $($file.name)" }
        }
        Write-Output "PASS $($case.Name.Replace($token, '')) $($installed.Count) jar(s)"
    }
    Invoke-InstallerControl 'Rescan'
    $null = Wait-InstallerControl '+ Add folder'
    foreach ($case in $cases) { $null = Wait-InstallerControl "Installed · $($case.Name)" $false }
    Write-Output "PASS rescan of $($cases.Count) installations"
} finally {
    if ($process -and !$process.HasExited) {
        $null = $process.CloseMainWindow()
        $null = $process.WaitForExit(5000)
    }
    $resolved = (Resolve-Path -LiteralPath $testRoot).Path
    if ([IO.Path]::GetDirectoryName($resolved) -eq $tempRoot -and [IO.Path]::GetFileName($resolved) -eq "MCoop UI $token") {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
