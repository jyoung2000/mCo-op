# Exercise actual Windows binaries on a clean Actions desktop. No Microsoft credentials are used.
#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$IsWindows) { throw 'Use a disposable Windows runner.' }
$base = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'MCo-op'
if (Test-Path $base) { throw 'The disposable runner already contains a library.' }
if (Get-Process prismlauncher -ErrorAction SilentlyContinue) { throw 'An unrelated Prism process is already running.' }
$installer = Split-Path $PSScriptRoot
$app = Join-Path $installer 'publish/MCo-op-Installer.exe'
$profileName = 'Integrated test (26.3)'
$library = Join-Path $base 'Library'
$editorData = Join-Path $base 'Editor'
$profileDir = Join-Path $library "instances/$profileName"
$gui = $null
$editor = $null
$play = $null
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
function Find-UI($name, $seconds = 35, $kind = $null) {
    $query = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $name)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        $pids = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $gui.Id)
        $windows = [Windows.Automation.AutomationElement]::RootElement.FindAll([Windows.Automation.TreeScope]::Children, $pids)
        foreach ($w in $windows) {
            foreach ($c in $w.FindAll([Windows.Automation.TreeScope]::Descendants,$query)) {
                if ($c.Current.IsEnabled -and (!$kind -or $c.Current.ControlType -eq $kind)) { return $c }
            }
        }
        Start-Sleep -Milliseconds 250
    } while ($clock.Elapsed.TotalSeconds -lt $seconds)
    $labels = @($windows | ForEach-Object { $_.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) } | ForEach-Object { $_.Current.Name })
    throw "Missing $name. Found $labels"
}
function Click-UI($name) {
    $c = Find-UI $name 40 ([Windows.Automation.ControlType]::Button)
    $c.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 350
}
function Type-UI($name, $value) {
    $c = Find-UI $name 15 ([Windows.Automation.ControlType]::Edit)
    $c.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($value)
}
function Wait-RuntimeWindow($kind, $expected, $flag) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $prefix = Join-Path $base "Runtime/$kind-"
    do {
        foreach ($p in Get-Process prismlauncher -ErrorAction SilentlyContinue) {
            if (!$p.Path -or !$p.Path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)) { continue }
            if (!$p.MainWindowHandle -or !$p.MainWindowTitle) { continue }
            $line = (Get-CimInstance Win32_Process -Filter "ProcessId = $($p.Id)").CommandLine
            if (!$line.Contains($expected) -or !$line.Contains($flag) -or !$line.Contains($profileName)) {
                throw "Incorrect $kind instance or data directory."
            }
            if ($kind -eq 'editor' -and !$p.MainWindowTitle.Contains($profileName)) { continue }
            return $p
        }
        Start-Sleep -Milliseconds 300
    } while ($timer.Elapsed.TotalSeconds -lt 45)
    Get-Process prismlauncher -ErrorAction SilentlyContinue | Select-Object Path,MainWindowTitle | Out-Host
    Get-ChildItem $expected -Recurse -Filter '*.log' -ErrorAction SilentlyContinue |
        ForEach-Object { Get-Content $_.FullName -Tail 60 | Select-String 'Instance path|Showing window|not found|Failed|Error|Loading Instances' | Out-Host }
    throw "Could not verify the $kind window"
}
try {
    $gui = Start-Process $app -PassThru
    $null = $gui.WaitForInputIdle(30000)
    Click-UI '+ New instance'
    Type-UI 'Instance name' $profileName
    Click-UI 'MCo-op only'
    Click-UI 'Create instance'
    $null = Find-UI "Launch · $profileName"
    if (!(Test-Path "$profileDir/minecraft/mods/MCo-op-0.1.4.jar")) { throw 'Default library not used' }
    if (!$gui.CloseMainWindow() -or !$gui.WaitForExit(15000)) { throw 'Could not restart launcher' }
    $gui = Start-Process $app -PassThru
    $null = $gui.WaitForInputIdle(30000)
    $null = Find-UI "Launch · $profileName"
    Write-Output 'PASS created an instance with no installed launcher and rediscovered it on restart'
    Click-UI "Manage MCo-op · $profileName"
    $edit = Find-UI 'Edit instance…' 15 ([Windows.Automation.ControlType]::MenuItem)
    $edit.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $editor = Wait-RuntimeWindow 'editor' $editorData '--show'
    if (!$editor.CloseMainWindow() -or !$editor.WaitForExit(20000) -or $editor.ExitCode -ne 0) { throw 'Editor did not close normally' }
    $null = Find-UI "Launch · $profileName"
    Write-Output 'PASS opened the native fork on the correct instance, closed it and rescanned'
    Click-UI "Launch · $profileName"
    $play = Wait-RuntimeWindow 'play' $library '-l'
    if ($play.Path -eq $editor.Path) { throw 'Play and editor binaries must be separate' }
    $null = Find-UI "Cancel wait · $profileName"
    Click-UI "Cancel wait · $profileName"
    if ($play.HasExited) { throw 'Cancel wait terminated the runtime' }
    Write-Output 'PASS official portable runtime opened with selected folder and ID for first-use setup'
} finally {
    foreach ($proc in @($editor,$play,$gui)) {
        if ($proc -and !$proc.HasExited) { $null = $proc.CloseMainWindow() }
    }
}
