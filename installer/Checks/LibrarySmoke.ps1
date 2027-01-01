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
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class HostedSurface {
    delegate bool EnumChild(IntPtr h, IntPtr arg);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumChild cb, IntPtr data);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int id);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowTextW(IntPtr h, StringBuilder b, int size);
    public static string Title(IntPtr root, int pid) {
        string title = "";
        EnumChildWindows(root, (h, _) => {
            GetWindowThreadProcessId(h,out int id);
            if (id!=pid || !IsWindowVisible(h)) return true;
            var b = new StringBuilder(512);
            if(GetWindowTextW(h,b,b.Capacity)==0) return true;
            title=b.ToString();
            return false;
        },IntPtr.Zero);
        return title;
    }
}
'@
function Wait-RuntimeWindow($kind, $expected, $flag) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $prefix = Join-Path $base "Runtime/$kind-"
    do {
        foreach ($p in Get-Process prismlauncher -ErrorAction SilentlyContinue) {
            if (!$p.Path -or !$p.Path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)) { continue }
            $gui.Refresh()
            $caption = [HostedSurface]::Title($gui.MainWindowHandle,$p.Id)
            if (!$caption -or $p.MainWindowHandle -ne [IntPtr]::Zero) { continue }
            $line = (Get-CimInstance Win32_Process -Filter "ProcessId = $($p.Id)").CommandLine
            if (!$line.Contains($expected) -or !$line.Contains($flag) -or !$line.Contains($profileName)) {
                throw "Incorrect $kind instance or data directory."
            }
            if ($kind -eq 'editor' -and !$caption.Contains($profileName)) { continue }
            # Get-Process discovered a child owned by the launcher. Keep its handle so
            # Windows still has an exit code after the editor and its parent release it.
            $null = $p.Handle
            $null = $p.WaitForInputIdle(15000)
            $p.Refresh()
            Write-Output "Found embedded $kind window '$caption' PID $($p.Id)" | Out-Host
            return $p
        }
        Start-Sleep -Milliseconds 300
    } while ($timer.Elapsed.TotalSeconds -lt 45)
    Get-Process -Id $gui.Id | Select-Object MainWindowTitle,Responding | Out-Host
    Get-ChildItem $expected -ErrorAction SilentlyContinue | Select-Object Name | Out-Host
    Write-Host "Last hosted caption [$caption] in $($gui.MainWindowHandle)"
    Get-Process prismlauncher -ErrorAction SilentlyContinue | Select-Object Path,MainWindowTitle | Out-Host
    Get-ChildItem $expected -Recurse -Filter '*.log' -ErrorAction SilentlyContinue |
        ForEach-Object { Get-Content $_.FullName -Tail 60 | Select-String 'Instance path|Showing window|not found|Failed|Error|Loading Instances' | Out-Host }
    throw "Could not verify the $kind window"
}
try {
    # The disposable runner has no user profiles. Verify startup in a third-party library.
    $external = Join-Path $env:APPDATA "PrismLauncher/instances/External MCoop check"
    if (Test-Path $external) { throw "External fixture already exists" }
    $null = New-Item -ItemType Directory -Path "$external/minecraft" -Force
    '{"components":[{"uid":"net.minecraft","version":"1.21.1"},{"uid":"net.fabricmc.fabric-loader","version":"0.20.1"}]}' | Set-Content "$external/mmc-pack.json"
    "name=External MCoop check" | Set-Content "$external/instance.cfg"
    $gui = Start-Process $app -PassThru
    $null = $gui.WaitForInputIdle(30000)
    $null = Find-UI 'Launch · External MCoop check'
    if (!(Test-Path -LiteralPath "$external/minecraft/mods/MCo-op-0.1.1+mc1.21.1.jar") -or
        !(Test-Path -LiteralPath "$external/minecraft/mods/fabric-api-0.116.7+1.21.1.jar")) { throw "Missing automatic startup install" }
    Write-Host 'PASS automatic MCo-op and Fabric API setup in an existing external instance on startup'
    Click-UI '+ New instance'
    $null = Find-UI 'Modpacks'
    $null = Find-UI 'Import link'
    Click-UI 'Cancel'
    Click-UI '+ New instance'
    Click-UI 'Start fresh'
    Type-UI 'Instance name' $profileName
    Click-UI 'MCo-op only'
    Click-UI 'Create instance'
    $null = Find-UI "Launch · $profileName"
    if (!(Test-Path "$profileDir/minecraft/mods/MCo-op-0.1.10.jar")) { throw 'Default library not used' }
    Click-UI 'Friends'
    Click-UI 'Add friend'
    $null = Find-UI 'Java username'
    Click-UI 'Done'
    Click-UI 'Advanced'
    Type-UI 'Friends server URL' 'https://friends.example.org'
    Click-UI 'Save server'
    $setting = "$profileDir/minecraft/config/dropin/friends-url.txt"
    if ((Get-Content -LiteralPath $setting -Raw) -ne 'https://friends.example.org') { throw 'Friends URL not saved' }
    Click-UI 'Turn off'
    if (Test-Path -LiteralPath $setting) { throw 'Friends still enabled' }
    Click-UI 'Back'
    Click-UI '← Instances'
    Write-Host 'PASS per-instance Friends setup and opt-out'
    Click-UI 'Tweaks'
    Click-UI 'Client HUD'
    $null = Find-UI 'F7   •   Edit in game'
    Click-UI 'Game settings'
    $slider = Find-UI 'Field of view value'
    $slider.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue(90)
    Click-UI 'Sound'
    $volume = Find-UI 'Music value'
    $volume.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue(38)
    $query = (Find-UI 'Find a tweak' 8 ([Windows.Automation.ControlType]::Edit)).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    $query.SetValue('sprint')
    Click-UI 'Toggle sprint toggle'
    Click-UI 'Sound'
    if ((Find-UI 'Music value').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current.Value -ne 38) { throw 'Lost volume setting' }
    Click-UI 'Basics'
    Click-UI 'Keybinds'
    $null = Find-UI 'Jump key'
    Click-UI 'Shaders'
    $null = Find-UI 'Download shaders'
    Click-UI 'Texture packs'
    Click-UI 'Use Default textures'
    $null = Find-UI 'Selected Default textures'
    Click-UI 'Game settings'
    $slider = Find-UI 'Field of view value'
    if ($slider.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).Current.Value -ne 90) { throw 'Lost shared setting' }
    Click-UI '← Instances'
    Write-Host 'PASS Tweaks navigation, selected texture and shared FOV'
    if (!$gui.CloseMainWindow() -or !$gui.WaitForExit(15000)) { throw 'Could not restart launcher' }
    $gui = Start-Process $app -PassThru
    $null = $gui.WaitForInputIdle(30000)
    $null = Find-UI "Launch · $profileName"
    Click-UI 'Check updates'
    $null = Find-UI 'Installer updates'
    Click-UI 'Done'
    Write-Host 'PASS explicit installer update result and return to library'
    Click-UI "Add content · $profileName"
    $null = Find-UI 'Content search'
    $null = Find-UI 'Import file…'
    Click-UI 'Installed'
    $null = Find-UI 'Installed files'
    $null = Find-UI 'MCo-op-0.1.10.jar'
    Click-UI 'Shaders'
    Click-UI 'Modrinth'
    $null = Find-UI 'Find Iris'
    Type-UI 'Content search' 'Complementary'
    Click-UI 'Search content'
    Click-UI 'Resource packs'
    Type-UI 'Content search' 'Faithful'
    Click-UI 'Search content'
    Click-UI 'Mods'
    Click-UI 'CurseForge'
    Type-UI 'Content search' 'AppleSkin'
    Click-UI 'Search content'
    Click-UI 'Planet Minecraft'
    $null = Find-UI 'Open in browser'
    Click-UI 'Done'
    $null = Find-UI "Launch · $profileName"
    Write-Host 'PASS per-instance content dialog, installed files, provider controls, shaders and resource packs'
    $link = 'https://www.technicpack.net/modpack/tekkit-2.1935271'
    Type-UI 'Search profiles' $link
    Click-UI '+ New instance'
    Click-UI 'Import link'
    $term = Find-UI 'Search modpacks' 15 ([Windows.Automation.ControlType]::Edit)
    if ($term.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ne $link) {
        throw 'The pasted profile link was lost'
    }
    $null = Find-UI 'Open link'
    Click-UI 'Done'
    Click-UI '+ New instance'
    Click-UI 'Modpacks'
    $null = Find-UI 'Search modpacks'
    $null = Find-UI 'CurseForge'
    $null = Find-UI 'Technic / Tekkit'
    Type-UI 'Search modpacks' 'https://www.curseforge.com/minecraft/modpacks/sop-continued/files/8665375'
    Click-UI 'Open link'
    Click-UI 'Technic / Tekkit'
    Click-UI 'CurseForge'
    Write-Host 'PASS instance link handoff, CurseForge file input, Technic and CurseForge controls'
    $null = Find-UI 'Modrinth'
    Type-UI 'Search modpacks' 'Skies'
    Click-UI 'Feed The Beast'
    $null = Find-UI 'Pack search results'
    Click-UI 'Done'
    Write-Host 'PASS in-app pack search, provider controls and return to library'
    $null = Find-UI "Microsoft sign-in"
    Write-Output 'PASS created an instance with no installed launcher and rediscovered it on restart'
    Click-UI "Manage MCo-op · $profileName"
    $edit = Find-UI 'Edit instance…' 15 ([Windows.Automation.ControlType]::MenuItem)
    $edit.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    $editor = Wait-RuntimeWindow 'editor' $editorData '--show'
    $editorPath = $editor.Path
    Click-UI 'Close panel'
    $ended = $editor.WaitForExit(20000)
    if (!$ended -or $editor.ExitCode -ne 0) {
        Get-ChildItem "$editorData/logs" -File -Filter '*.log' -ErrorAction SilentlyContinue |
            ForEach-Object { Get-Content $_.FullName -Tail 22 | Out-Host }
        throw "Editor after close, exited $ended, code '$($editor.ExitCode)', window '$($editor.MainWindowTitle)'"
    }
    Write-Output "Editor exited with code $($editor.ExitCode)"
    $null = Find-UI "Launch · $profileName"
    Write-Output 'PASS opened the native fork on the correct instance, closed it and rescanned'
    Click-UI "Launch · $profileName"
    $play = Wait-RuntimeWindow 'play' $library '-l'
    if ($play.Path -eq $editorPath) { throw 'Play and editor binaries must be separate' }
    foreach ($data in @($library,$editorData)) {
        if (!(Test-Path "$data/themes/mcoop/themeStyle.css") -or
            !(Select-String -LiteralPath "$data/prismlauncher.cfg" -Pattern '^ApplicationTheme=mcoop$' -Quiet)) {
            throw 'MCo-op theme missing from a fresh runtime'
        }
    }
    Write-Host 'PASS both private runtimes use the MCo-op theme'
    Click-UI 'Return to instances'
    $null = Find-UI "Cancel wait · $profileName"
    Click-UI "Cancel wait · $profileName"
    if ($play.HasExited) { throw 'Cancel wait terminated the runtime' }
    Click-UI 'Microsoft sign-in'
    $null = Wait-RuntimeWindow 'play' $library '-l'
    Write-Output 'PASS hosted setup and editor with correct IDs, no separate main windows, return and reopen'
} finally {
    foreach ($proc in @($editor,$play,$gui)) {
        if ($proc -and !$proc.HasExited) { $null = $proc.CloseMainWindow() }
    }
}
