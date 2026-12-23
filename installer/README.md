# MCo-op Installer for Windows

Run [MCo-op Installer 0.1.1](https://github.com/jyoung2000/mCo-op/releases/download/installer-v0.1.1/MCo-op-Installer.exe) on Windows 10 or 11 x64. It includes the .NET runtime and the five [MCo-op 0.1.0 pre-release jars](https://github.com/jyoung2000/mCo-op/releases). It works offline. The mod itself can download native libraries when first used.

1. Install a supported loader for Minecraft Java Edition and start the profile once. Close Minecraft and back up your worlds.
2. Check the profile, game version, loader, and game directory. Use **Add folder** to browse or paste a path if your profile is missing. A custom location is remembered until the window closes.
3. Click **Install**. Fabric profiles also get Fabric API when missing. **Installed** counts profiles with a recognized MCo-op jar, including different builds and profiles that need attention. **Verified** means the jar matches the published release. **Replace** asks before moving a different build to `MCo-op backups` inside the game directory. To restore it, close Minecraft, remove the replacement jar, and put the original file back under its original name without the timestamp, identifier or `.bak` suffix.
4. Start the same profile and choose **Co-op Worlds** on the title screen.

| Game | Loader | Java | Fabric API included if needed |
| --- | --- | --- | --- |
| 26.3 | Fabric 0.20.1+ or NeoForge 26.3.0.103+ | 25 | 0.166.2+26.3 |
| 1.21.1 | Fabric 0.20.1+ or NeoForge 21.1.200+ | 21 | 0.116.7+1.21.1 |
| 1.20.1 | Fabric 0.20.1+ or Forge 47.4.29+ | 17 | 0.92.6+1.20.1 |
| 1.12.2 | Forge 14.23.5.2847+ | 8 | — |
| 1.12.2 | Cleanroom 0.7.16-alpha | 25 | — |

These are the installer’s accepted combinations for this release. Keep each loader on the correct game version. The Java column lists requirements. Check the actual runtime in your launcher. The installer leaves Java, loaders, launcher settings, and worlds alone. Forge 1.12.2 includes Mixin and can conflict with MixinBooter or UniMixins. Remove standalone e4mc before installing.

## Finding profiles

The installer searches known Minecraft Launcher, Prism Launcher, MultiMC, CurseForge, Modrinth and ATLauncher locations, including common portable locations on fixed drives. It reads launcher metadata, including the Modrinth profile index through the Windows SQLite library in read-only mode. It checks jar manifests and hashes locally. No launcher passwords or account files are required.

Choose the launcher or instance directory if a bare `mods` folder has no version metadata nearby. A manually selected tree is searched up to seven levels and 12,000 subdirectories. Saves, linked directories, and bulky content folders are excluded. **Scan details** lists locations and errors. If two different modded game versions or loaders share one directory, give them separate game directories in the launcher.

## Building and checking

Use the .NET 8 SDK on Windows with PowerShell 7. From the repository root run

```powershell
.\installer\build.ps1
.\installer\Checks\GuiSmoke.ps1
```

The first command verifies the files pinned in [catalog.json](catalog.json), fetching missing jars from GitHub Releases and Fabric Maven. It runs the disposable profile checks and builds `installer/publish/MCo-op-Installer.exe`. The second command opens that executable in your interactive Windows session and installs into unique temporary profiles through UI Automation. For a read-only inventory, run `dotnet run --project installer/Checks -c Release -- --scan`.

Before updating the catalog, check each release’s tag, loader metadata, prerequisites, and published SHA-256. The installer does not download newer builds automatically. Refresh the version labels and re-run the checks when changing releases.

MCo-op is [MIT licensed](../LICENSE) and includes e4mc by Skye. The embedded mod jars are unchanged, with their bundled libraries and notices. See the [Forge 1.12.2 release notes](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.0-mc1.12.2-forge) for additional library licenses. Fabric API is Apache-2.0 licensed and includes its license in each jar.
