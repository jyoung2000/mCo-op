# Run from an interactive Windows session after build.ps1. Only click profiles made here.
#requires -Version 7.0
param([string[]]$ReplacementJars, [switch]$Bulk)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$installer = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $installer 'publish\MCo-op-Installer.exe'
$catalog = Get-Content -LiteralPath (Join-Path $installer 'catalog.json') -Raw | ConvertFrom-Json
$token = [guid]::NewGuid().ToString('N')
$tempRoot = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))
$testRoot = Join-Path $tempRoot "MCoop UI $token"
$null = New-Item -ItemType Directory -Path $testRoot

function Wait-InstallerControl([string]$Name, [bool]$Enabled = $true, [switch]$Button) {
    $query = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $Name)
    if ($Button) {
        $kind = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,
            [Windows.Automation.ControlType]::Button)
        $query = [Windows.Automation.AndCondition]::new($query, $kind)
    }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $element = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $query)
        if ($element -and $element.Current.IsEnabled -eq $Enabled) { return $element }
        Start-Sleep -Milliseconds 120
    } while ($timer.Elapsed.TotalSeconds -lt 45)
    throw "Timed out waiting for '$Name' (enabled=$Enabled)"
}

function Invoke-InstallerControl([string]$Name) {
    $control = Wait-InstallerControl $Name -Button
    try { $control.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
    catch { throw "Cannot invoke '$Name' using UI Automation. $($_.Exception.Message)" }
    Start-Sleep -Milliseconds 180
}

function Invoke-ProfileMenu([string]$Name, [string]$Action, [switch]$Verified) {
    # Opening a WPF popup on an offscreen button can dismiss it when the list scrolls.
    $button = Wait-InstallerControl "Manage MCo-op · $Name" -Button
    $button.SetFocus()
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($button.Current.IsOffscreen -and $timer.Elapsed.TotalSeconds -lt 5) { Start-Sleep -Milliseconds 100 }
    if ($button.Current.IsOffscreen) { throw "Manage button still offscreen on $Name" }
    $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 180
    # WPF exposes context menus in a separate popup window on some systems.
    $pidQuery = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $kind = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::MenuItem)
    $timer.Restart()
    do {
        $windows = [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, $pidQuery)
        $items = @($windows | ForEach-Object { $_.FindAll([Windows.Automation.TreeScope]::Descendants, $kind) })
        $item = $items | Where-Object { $_.Current.Name -eq $Action -and $_.Current.IsEnabled } | Select-Object -First 1
        if ($item) {
            if ($Verified -and ($items | Where-Object { $_.Current.Name -eq 'Replace…' })) { throw 'Replacement on a verified profile' }
            $item.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
            Start-Sleep -Milliseconds 180
            return
        }
        Start-Sleep -Milliseconds 120
    } while ($timer.Elapsed.TotalSeconds -lt 8)
    throw "Missing menu action $Action on $Name"
}

function Assert-LaunchReady([string]$Name) {
    $null = Wait-InstallerControl "Launch · $Name" -Button
    # An installed profile must not allow a duplicate install, update or replacement.
    foreach ($action in 'Install', 'Update', 'Replace…', 'Add API') {
        $query = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, "$action · $Name")
        $element = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $query)
        if ($element -and $element.Current.IsEnabled) { throw "$action still enabled on verified $Name" }
    }
}

function Get-InstalledCount {
    $id = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty, 'Installed')
    $tab = $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $id)
    if ($tab.Current.Name -notmatch '^Installed \((\d+)\)$') { throw 'Missing Installed tab count' }
    return [int]$Matches[1]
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
    if (!$ReplacementJars) {
        $ReplacementJars = @($catalog[0].mod.name, $catalog[0].mod.name) |
            ForEach-Object { Join-Path $installer "payload\$_" }
    }
    $replacements = for ($i = 0; $i -lt $ReplacementJars.Count; $i++) {
        $name = "01 Replacement $i $token"
        $dir = New-Item -ItemType Directory -Path (Join-Path $testRoot $name)
        $mods = New-Item -ItemType Directory -Path (Join-Path $dir.FullName 'mods')
        $loader = if ($i % 2) { 'NeoForge-26.3.0.103' } else { 'Fabric-0.20.1' }
        @{name=$name;gameVersion='26.3';baseModLoader=@{name=$loader}} |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $dir.FullName 'minecraftinstance.json')
        $oldName = if ($i) { 'dropin-0.1.0+mc26.3.jar' } else { $catalog[0].mod.name }
        $oldPath = Join-Path $mods.FullName $oldName
        Copy-Item -LiteralPath $ReplacementJars[$i] -Destination $oldPath
        # Keep the alternate builds playable. Wrong-game and incomplete jars are now repaired on discovery.
        $jar = [IO.Compression.ZipFile]::Open($oldPath, [IO.Compression.ZipArchiveMode]::Update)
        try { $null = $jar.CreateEntry("fixture-$i.txt") } finally { $jar.Dispose() }
        if ($loader -like 'Fabric*') {
            Copy-Item -LiteralPath (Join-Path $installer "payload\$($catalog[0].api.name)") -Destination $mods.FullName
        }
        [pscustomobject]@{Name=$name; Game=$dir.FullName; Hash=(Get-FileHash -LiteralPath $oldPath).Hash}
    }
    if ($Bulk) {
        # Restrict discovery to this disposable tree. Never use global bulk actions on user profiles.
        $unsupported = New-Item -ItemType Directory -Path (Join-Path $testRoot 'Unsupported')
        @{gameVersion='1.21.11';name="Unsupported $token";baseModLoader=@{name='Fabric-0.20.1'}} |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $unsupported.FullName 'minecraftinstance.json')
        foreach ($case in $replacements) {
            $old = Get-ChildItem -LiteralPath (Join-Path $case.Game 'mods') -Filter '*.jar' | Where-Object Name -NotLike 'fabric-api*'
            $jar = [IO.Compression.ZipFile]::Open($old.FullName, [IO.Compression.ZipArchiveMode]::Update)
            try {
                $jar.GetEntry('META-INF/MANIFEST.MF').Delete()
                $writer = [IO.StreamWriter]::new($jar.CreateEntry('META-INF/MANIFEST.MF').Open())
                try { $writer.WriteLine('Implementation-Version: 0.0.9'); $writer.WriteLine('Built-On-Minecraft: 26.3') } finally { $writer.Dispose() }
            } finally { $jar.Dispose() }
            $case.Hash = (Get-FileHash -LiteralPath $old.FullName).Hash
        }
        $process = Start-Process -FilePath $exe -ArgumentList @('--folder', ('"' + $testRoot + '"'), '--manual-install') -PassThru
    } else {
        # Automatic repairs must never operate on a user's real profiles during this test.
        $emptyRoot = New-Item -ItemType Directory -Path (Join-Path $testRoot 'empty')
        $process = Start-Process -FilePath $exe -ArgumentList @('--folder', ('"' + $emptyRoot.FullName + '"'), '--manual-install') -PassThru
    }
    $null = $process.WaitForInputIdle(20000)
    for ($i=0; $i -lt 150 -and $process.MainWindowHandle -eq [IntPtr]::Zero; $i++) {
        Start-Sleep -Milliseconds 100
        $process.Refresh()
    }
    if ($process.MainWindowHandle -eq [IntPtr]::Zero) { throw "The installer did not open a window." }
    $window = [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    $null = Wait-InstallerControl '+ Add folder'
    if ($Bulk) {
        $baseline = 0
        $total = $cases.Count + $replacements.Count + 1
        $null = Wait-InstallerControl "All ($total)" -Button
        foreach ($case in $cases) { $null = Wait-InstallerControl "Install · $($case.Name)" -Button }
        foreach ($case in $replacements) { $null = Wait-InstallerControl "Update · $($case.Name)" -Button }
        Invoke-InstallerControl 'Not compatible (1)'
        $null = Wait-InstallerControl "Incompatible · Unsupported $token" $false -Button
        Invoke-InstallerControl "All ($total)"
        Invoke-InstallerControl "Update all ($($replacements.Count))"
        $null = Wait-InstallerControl '+ Add folder'
    } else {
        $baseline = Get-InstalledCount
        Invoke-InstallerControl '+ Add folder'
        (Wait-InstallerControl 'Folder path').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($testRoot)
        Invoke-InstallerControl 'Scan folder'
        $null = Wait-InstallerControl '+ Add folder'
        $selector = $window.FindFirst([Windows.Automation.TreeScope]::Descendants,
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty, 'IncludeOther'))
        $toggle = $selector.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
        if ($selector.Current.Name -notmatch '\((\d+)\)$') { throw 'Missing different-build count' }
        $count = [int]$Matches[1]
        if ($count -lt $replacements.Count) { throw 'Different builds not included in opt-in' }
        $update = $window.FindFirst([Windows.Automation.TreeScope]::Descendants,
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty, 'UpdateAll'))
        if ($update.Current.Name -notmatch '\((\d+)\)$') { throw 'Missing update count' }
        $normal = [int]$Matches[1]
        $toggle.Toggle()
        $null = Wait-InstallerControl "Update all ($($normal + $count))" -Button
        $toggle.Toggle()
        $null = Wait-InstallerControl "Update all ($normal)" ($normal -gt 0) -Button
        Write-Output "PASS opt-in adds and removes $count same-version profiles"
    }
    $expected = $baseline + $replacements.Count
    Invoke-InstallerControl "Installed ($expected)"
    foreach ($case in $replacements) {
        if (!$Bulk) {
            Invoke-ProfileMenu $case.Name 'Replace…'
            $dialog = Wait-InstallerControl 'Back up and replace MCo-op?'
            $details = $dialog.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition)
            if (!($details | Where-Object { $_.Current.Name.Contains($case.Game) })) { throw 'Wrong replacement target' }
            Invoke-InstallerControl 'Back up and replace'
        }
        Assert-LaunchReady $case.Name
        if ((Get-InstalledCount) -ne $expected) { throw 'Replacement changed the profile count' }
        $backups = @(Get-ChildItem -LiteralPath (Join-Path $case.Game 'MCo-op backups') -Filter '*.bak')
        if ($backups.Count -ne 1 -or (Get-FileHash -LiteralPath $backups[0].FullName).Hash -ne $case.Hash) { throw 'Backup mismatch' }
        $target = Join-Path $case.Game "mods\$($catalog[0].mod.name)"
        if ((Get-FileHash -LiteralPath $target).Hash -ne $catalog[0].mod.hash) { throw 'Replacement mismatch' }
        Write-Output "PASS replacement, backup and Installed ($expected)"
    }
    $all = $window.FindFirst([Windows.Automation.TreeScope]::Descendants,
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'All'))
    Invoke-InstallerControl $all.Current.Name
    if ($Bulk) {
        $controls = $window.FindAll([Windows.Automation.TreeScope]::Descendants,
            [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Button))
        $actions = @($controls | ForEach-Object { $_.Current.Name } | Where-Object { $_ -match '^(Launch|Install) · ' })
        if ($actions.Count -ne $replacements.Count + $cases.Count -or
            ($actions | Select-Object -First $replacements.Count | Where-Object { $_ -notlike 'Launch · *' })) {
            throw "Launchable profiles should come before new installations. Found $actions"
        }
        Write-Output "PASS launchable profiles first in All after update"
        Invoke-InstallerControl "Install all ($($cases.Count))"
        $null = Wait-InstallerControl '+ Add folder'
        $expected += $cases.Count
        $null = Wait-InstallerControl 'Install all (0)' $false -Button
        $null = Wait-InstallerControl 'Update all (0)' $false -Button
        if (Test-Path -LiteralPath (Join-Path $unsupported.FullName 'mods')) { throw 'Incompatible profile was modified' }
        Write-Output 'PASS Not compatible, Update all and Install all'
    }
    foreach ($case in $cases) {
        if (!$Bulk) {
            Invoke-InstallerControl "Install · $($case.Name)"
            $expected++
        }
        Assert-LaunchReady $case.Name
        if ((Get-InstalledCount) -ne $expected) { throw 'New install did not increment the profile count' }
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
    Invoke-InstallerControl "Installed ($expected)"
    foreach ($case in $replacements) { Assert-LaunchReady $case.Name }
    foreach ($case in $cases) { Assert-LaunchReady $case.Name }
    Write-Output "PASS Launch enabled and duplicate installs disabled after rescan"
    Write-Output "PASS rescan of $($cases.Count) installations and $($replacements.Count) replacements from baseline $baseline"
    $fixture = $cases | Where-Object { $_.Files.Count -eq 2 } | Select-Object -First 1
    $modPath = Join-Path $fixture.Mods $fixture.Files[0].name
    $apiPath = Join-Path $fixture.Mods $fixture.Files[1].name
    Invoke-ProfileMenu $fixture.Name 'Remove MCo-op…' -Verified
    $dialog = Wait-InstallerControl 'Remove MCo-op?'
    $details = $dialog.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition)
    if (!($details | Where-Object { $_.Current.Name -eq $modPath })) { throw 'Wrong removal target' }
    Invoke-InstallerControl 'Cancel'
    Assert-LaunchReady $fixture.Name
    if (!(Test-Path -LiteralPath $modPath) -or (Get-InstalledCount) -ne $expected) { throw 'Cancel removed a mod' }
    Invoke-ProfileMenu $fixture.Name 'Remove MCo-op…' -Verified
    Invoke-InstallerControl 'Back up and remove'
    $null = Wait-InstallerControl '+ Add folder'
    if ((Get-InstalledCount) -ne ($expected - 1) -or (Test-Path -LiteralPath $modPath)) { throw 'Incorrect removal count or jar left behind' }
    $copies = @(Get-ChildItem -LiteralPath (Join-Path (Split-Path $fixture.Mods) 'MCo-op backups') -Filter '*.bak')
    if ($copies.Count -ne 1 -or (Get-FileHash -LiteralPath $copies[0].FullName).Hash -ne $fixture.Files[0].hash) { throw 'Wrong removal backup' }
    if ((Get-FileHash -LiteralPath $apiPath).Hash -ne $fixture.Files[1].hash) { throw 'Removal changed Fabric API' }
    Invoke-InstallerControl 'Rescan'
    $null = Wait-InstallerControl '+ Add folder'
    if ((Get-InstalledCount) -ne ($expected - 1)) { throw 'Wrong count after removal rescan' }
    Invoke-InstallerControl $all.Current.Name
    Invoke-InstallerControl "Install · $($fixture.Name)"
    Assert-LaunchReady $fixture.Name
    if ((Get-InstalledCount) -ne $expected) { throw 'Wrong count after reinstall' }
    Write-Output 'PASS menu, cancel, remove, backup, Fabric API, installed count, rescan and reinstall'
    $fixture = $cases | Where-Object { $_.Name -like '00 26.3 NeoForge *' } | Select-Object -First 1
    $game = Split-Path $fixture.Mods
    $modPath = Join-Path $fixture.Mods $fixture.Files[0].name
    $jar = [IO.Compression.ZipFile]::Open($modPath, [IO.Compression.ZipArchiveMode]::Update)
    try { $jar.GetEntry('dropin/mc/menu/CoopWorldsScreen.class').Delete() } finally { $jar.Dispose() }
    $damagedHash = (Get-FileHash -LiteralPath $modPath).Hash
    $log = New-Item -ItemType Directory -Path (Join-Path $game 'logs')
    $held = [IO.File]::Open((Join-Path $log.FullName 'latest.log'), 'Create', 'ReadWrite', 'ReadWrite')
    try {
        Invoke-InstallerControl 'Rescan'
        $null = Wait-InstallerControl '+ Add folder'
        $null = Wait-InstallerControl "Launch · $($fixture.Name)" $false -Button
        if ((Get-InstalledCount) -ne ($expected - 1)) { throw 'Damaged copy counted' }
        if ((Get-FileHash -LiteralPath $modPath).Hash -ne $damagedHash) { throw 'Changed open game' }
    } finally { $held.Dispose() }
    # Closing the game alone must trigger a fresh check, backup and repair.
    Assert-LaunchReady $fixture.Name
    if ((Get-InstalledCount) -ne $expected) { throw 'Missing repaired profile' }
    $copies = @(Get-ChildItem -LiteralPath (Join-Path $game 'MCo-op backups') -Filter '*.bak')
    if ($copies.Count -ne 1 -or (Get-FileHash -LiteralPath $copies[0].FullName).Hash -ne $damagedHash) { throw 'Wrong repair backup' }
    if ((Get-FileHash -LiteralPath $modPath).Hash -ne $fixture.Files[0].hash) { throw 'Wrong repair payload' }
    Write-Output 'PASS grey Launch during locked repair, automatic recovery on close, backup and launchable count'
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
