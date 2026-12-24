# MCo-op launcher 0.1.9 preview 2 for Windows x64

This unsigned test build includes an instance editor and the official portable Prism Launcher 12.0.0. There is no separate Prism installation step. The stable installer remains on 0.1.8.

1. Extract the artifact ZIP and run **MCo-op-Installer.exe**. The executable contains both runtimes. The accompanying source and notice files are for reference.
2. Choose **Microsoft sign-in** to open the account panel. On a new setup, select **Add Microsoft account**. Complete Microsoft's verification in your browser or on your phone with an account that owns Minecraft Java Edition. Return with **← Instances**. Never send a sign-in code to another person.
3. Choose **+ New instance** or **Modpacks**. Keep **MCo-op library** selected for the integrated experience. Use the search box to find an instance by name, version, loader or launcher. The colored cards show the game, loader, status and available actions.
4. Click **Launch**. First play requires internet for game files, loader dependencies and Java if needed. Complete any remaining setup in the panel. If setup returns to the library without launching, click **Launch** again. Minecraft opens in its own game window.
5. Close Minecraft before making changes. Choose **••• → Edit instance…** to open the editor inside MCo-op. Closing the editor refreshes your cards. Keep MCo-op open during play to use **Stop** or **Force quit**. Force quitting may lose unsaved progress.

## Choosing an instance

- **MCo-op only** and **Bedrock LAN** use Java 26.3 with NeoForge. **Custom** lets you choose a supported version and loader. **Vanilla** creates a plain Java 26.4.1 instance without a loader, MCo-op or the Bedrock bridge.
- **Modpacks** searches Modrinth or Feed The Beast. Type a pack name, press Enter, choose a result, then click its version to see compatible releases. Give it a unique name and choose **Install with MCo-op**. A required loader may be raised to the minimum supported version within its series. This can affect pack behavior. Optional and server-only files are skipped. Some packs require unsupported combinations, conflicting mods or restricted downloads.
- Packs can run third-party code. Only install packs you trust. The launcher checks the downloaded files against provider metadata. It stages a new instance and adds MCo-op and any missing Fabric API before placing it in your library. Canceling or failing verification discards the staged files.
- A rescan also sets up newly imported, supported modded profiles in the MCo-op library. It skips running games, Vanilla and profiles with an existing MCo-op backup directory so intentional removals are respected. External libraries remain under their own launchers' control.

## Playing together

A modpack with MCo-op may still require Java-only mods. Use **Bedrock LAN** for the clean bridge preset. **Bedrock LAN** is experimental. Use a backed-up world on a trusted local network and keep the Java host online. Run `/coop code` for the LAN address and port. Share the private Java save key only with trusted Java members.

## Data locations

MCo-op stores its files in `%LOCALAPPDATA%\MCo-op`.

| Folder | Contents |
| --- | --- |
| Library | Official portable runtime settings, account data, shared game downloads and instances |
| Library\instances | Minecraft profile folders, mods and saves |
| Editor | Separate settings and logs for the native instance editor |
| Runtime | Verified binaries and dependencies, separate from worlds |

Back up your instances before trying this preview. Never share account files. The launcher keeps changed runtime installations under an .old suffix when it repairs them. It leaves profiles from external launchers in their original locations. If you select an external launcher's folder in the creator, that launcher continues to handle sign-in and play.

## Source and notices

MCo-op Companion is an independent, modified fork of Prism Launcher. It is unaffiliated with the Prism Launcher project. The editor has its own process and settings. The unmodified official [portable build](https://github.com/PrismLauncher/PrismLauncher/releases/tag/12.0.0) handles account sign-in and gameplay in a second process. MCo-op hosts both programs' main windows in a themed panel. Microsoft verification stays under Microsoft's control. Windows can briefly display a native dialog while attaching a panel. Existing theme preferences are preserved. To match a fresh setup on older profiles, select the MCo-op theme in the included runtime's appearance settings. MCo-op passes the library location and instance folder ID. It does not copy account tokens or use Prism's application ID in the fork.

Prism Launcher and MCo-op Companion are GPL-3.0-only. See Notices/LICENSE and Notices/COPYING.md for credits and component licenses. Sources/PrismLauncher-12.0.0.tar.gz is the official source. The editor is based on Sources/MCo-op-Prism-source.zip with Sources/Companion/editor.patch. The changes configure the editor to share only the managed instance directory, suppress the setup wizard in editor mode and return launch control to MCo-op. Sources/MCo-op-source.zip contains the launcher, scripts and tests.

To rebuild on Windows x64, use the pinned tools from .github/workflows/companion-test.yml. From the MCo-op source directory in a Visual Studio x64 developer PowerShell 7 shell with Qt 6.11.2, CMake, Ninja and JDK 17, run the following. The first command retrieves the pinned source and submodules. The output directory must be new.

```powershell
./installer/Companion/Build.ps1 -Work D:/mcbuild
New-Item -Type Directory -Force installer/payload | Out-Null
Copy-Item D:/mcbuild/Editor.zip installer/payload/
./installer/build.ps1
```

The final command uses the .NET 10 SDK and verifies the pinned official portable ZIP and MCo-op payloads before packaging.
