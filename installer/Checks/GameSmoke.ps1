#Requires -Version 7.0
# Run only on a disposable Windows CI runner with an unused MultiMC location.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$IsWindows) { throw 'Requires a disposable Windows Actions runner.' }
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$installer = Split-Path $PSScriptRoot
$app = Join-Path $installer 'publish/MCo-op-Installer.exe'
$stub = Join-Path ([Environment]::GetFolderPath('UserProfile')) 'MultiMC'
if (Test-Path $stub) { throw 'Will not touch an existing MultiMC installation.' }
$null = New-Item -ItemType Directory $stub
$work = New-Item -ItemType Directory (Join-Path $env:RUNNER_TEMP ("mcoop-games-" + [guid]::NewGuid()))
$root = Join-Path $work.FullName 'MultiMC'
$env:MCOOP_FIXTURES = $work.FullName
$env:MCOOP_FIXTURE_JAVA = (Get-Command javaw.exe).Source
$env:MCOOP_FIXTURE_RUNDIR = $root
$gui = $null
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
try {
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>WinExe</OutputType></PropertyGroup>
</Project>
'@ | Set-Content (Join-Path $work 'MultiMC.csproj')
    @'
using System;
using System.Diagnostics;
if (args.Length != 4 || args[1] != Environment.GetEnvironmentVariable("MCOOP_FIXTURE_RUNDIR") || args[3] is not ("Alpha" or "Beta")) return 1;
var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("MCOOP_FIXTURE_JAVA")) { UseShellExecute=false };
info.ArgumentList.Add("-cp");
info.ArgumentList.Add(Environment.GetEnvironmentVariable("MCOOP_FIXTURES"));
info.ArgumentList.Add("TestGame");
info.ArgumentList.Add(args[3]);
Process.Start(info);
return 0;
'@ | Set-Content (Join-Path $work 'Program.cs')
    @'
import javax.swing.*;
import java.awt.event.*;
import java.nio.file.*;
import java.io.*;
public final class TestGame {
    public static void main(String[] args) throws Exception {
        Path dir=Path.of(System.getenv("MCOOP_FIXTURE_RUNDIR"),"instances",args[0],"minecraft");
        Files.createDirectories(dir.resolve("logs"));
        FileWriter log=new FileWriter(dir.resolve("logs/latest.log").toFile());
        JFrame frame=new JFrame("Minecraft "+args[0]);
        frame.setSize(450,250);
        frame.setDefaultCloseOperation(WindowConstants.DO_NOTHING_ON_CLOSE);
        frame.addWindowListener(new WindowAdapter(){
            public void windowClosing(WindowEvent event){
                if (args[0].equals("Beta")) return;
                try { log.close(); Files.writeString(dir.resolve("closed.txt"),"ok"); }
                catch(Exception ex){System.exit(2);}
                System.exit(0);
            }
        });
        frame.setVisible(true);
        Files.writeString(dir.resolve("game.pid"),Long.toString(ProcessHandle.current().pid()));
        log.write("MCo-op: Co-op Worlds button ready\n");
        log.flush();
        Thread.sleep(210000);
        System.exit(3);
    }
}
'@ | Set-Content (Join-Path $work 'TestGame.java')
    javac (Join-Path $work 'TestGame.java')
    if ($LASTEXITCODE) { throw 'Test game build failed' }
    dotnet publish (Join-Path $work 'MultiMC.csproj') -o $stub --self-contained false
    if ($LASTEXITCODE) { throw 'Test launcher build failed' }
    foreach ($n in 'Alpha','Beta') {
        $dir = Join-Path $root "instances/$n"
        $mods = New-Item -ItemType Directory -Path (Join-Path $dir 'minecraft/mods') -Force
        "name=$n" | Set-Content (Join-Path $dir 'instance.cfg')
        '{"components":[{"uid":"net.minecraft","version":"26.3"},{"uid":"net.neoforged","version":"26.3.0.103"}]}' | Set-Content (Join-Path $dir 'mmc-pack.json')
        Copy-Item (Join-Path $installer 'payload/MCo-op-0.1.10.jar') $mods.FullName
    }
    $gui = Start-Process $app -ArgumentList @('--folder',('"' + $root + '"')) -PassThru
    $null = $gui.WaitForInputIdle(30000)
    $null = Find-UI 'Launch · Alpha'
    Type-UI 'Search profiles' 'alpha 26.3'
    $null = Find-UI 'Launch · Alpha'
    Click-UI 'Clear profile search'
    Click-UI 'Launch · Alpha'
    $null = Find-UI 'Stop · Alpha'
    Click-UI 'Launch · Beta'
    $null = Find-UI 'Stop · Beta'
    Click-UI 'Rescan'
    Click-UI 'Stop · Alpha'
    $null = Find-UI 'Launch · Alpha'
    if (!(Test-Path (Join-Path $root 'instances/Alpha/minecraft/closed.txt'))) { throw 'Normal close was bypassed' }
    $beta = Get-Process -Id (Get-Content (Join-Path $root 'instances/Beta/minecraft/game.pid'))
    if ($beta.HasExited) { throw 'Sibling was closed' }
    Click-UI 'Stop · Beta'
    Click-UI 'Force quit · Beta'
    Click-UI 'No'
    if ($beta.HasExited) { throw 'Cancelled force quit took effect' }
    Click-UI 'Force quit · Beta'
    Click-UI 'Yes'
    $null = Find-UI 'Launch · Beta'
    if (!$beta.HasExited) { throw 'Frozen game still running' }
    Write-Output 'PASS two Java windows, launcher handoff, rescan, graceful close, cancellation and force quit'
    Click-UI '+ New instance'
    Click-UI 'Start fresh'
    Type-UI 'Instance name' 'LAN test'
    Type-UI 'Prism data folder' (Join-Path $work 'PrismLauncher')
    Click-UI 'Bedrock LAN'
    Click-UI 'Create instance'
    $null = Find-UI 'Launch · LAN test'
    if (!(Test-Path (Join-Path $work 'PrismLauncher/instances/LAN test/minecraft/config/dropin/bedrock/BedrockLanAdvertiser.exe'))) { throw 'Preset failed' }
    Write-Output 'PASS themed instance dialog, launcher search and Bedrock preset'
} finally {
    if ($gui -and !$gui.HasExited) { $null=$gui.CloseMainWindow(); $null=$gui.WaitForExit(5000) }
    # Disposable Java fixtures have their own timeout. The runner discards its test folders.
}
