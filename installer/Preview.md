# MCo-op launcher 0.1.9 preview 2 for Windows x64

This unsigned test build includes an instance editor and the official portable Prism Launcher 12.0.0. There is no separate Prism installation step. The stable installer remains on 0.1.8.

1. Extract the artifact ZIP and run **MCo-op-Installer.exe**. The executable contains both runtimes. The accompanying source and notice files are for reference.
2. Select **+ New instance**. Keep **MCo-op library** selected, enter a unique name and choose a preset. **MCo-op only** and **Bedrock LAN** use Minecraft Java 26.3. **Custom** selects a supported loader. **Vanilla** creates a plain Minecraft 26.4.1 instance.
3. Choose **Microsoft sign-in** or click **Launch** on your new instance. Complete the included Prism setup and sign in to Microsoft with an account that owns Minecraft Java Edition. The first play needs internet access to download game files, loader dependencies and Java if needed. If setup returns to the library, choose **Launch** again.
4. Close Minecraft before making changes. Choose **••• → Edit instance…** to open the native editor for that profile. Closing the editor refreshes the MCo-op list. Use **Microsoft sign-in** for import, renaming and account management. Rescan after making changes there. Avoid editing the same profile in two windows.
5. Keep MCo-op open when starting a game through its **Launch** button to use **Stop** and **Force quit**. Force quitting may lose unsaved progress.

**Bedrock LAN** is experimental. Use a backed-up world on a trusted local network and keep the Java host online. Run `/coop code` for the LAN address and port. Share the private Java save key only with trusted Java members.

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

MCo-op Companion is an independent, modified fork of Prism Launcher. It is unaffiliated with the Prism Launcher project. The editor runs as a separate process and uses its own settings. The unmodified official [portable build](https://github.com/PrismLauncher/PrismLauncher/releases/tag/12.0.0) handles account sign-in and gameplay in a second process. MCo-op passes the library location and instance folder ID. It does not copy account tokens or use Prism's application ID in the fork.

Prism Launcher and MCo-op Companion are GPL-3.0-only. See Notices/LICENSE and Notices/COPYING.md for credits and component licenses. Sources/PrismLauncher-12.0.0.tar.gz is the official source. The editor is based on Sources/MCo-op-Prism-source.zip with Sources/Companion/editor.patch. The changes configure the editor to share only the managed instance directory, suppress the setup wizard in editor mode and return launch control to MCo-op. Sources/MCo-op-source.zip contains the launcher, scripts and tests.

To rebuild on Windows x64, use the pinned tools from .github/workflows/companion-test.yml. From the MCo-op source directory in a Visual Studio x64 developer PowerShell 7 shell with Qt 6.11.2, CMake, Ninja and JDK 17, run the following. The first command retrieves the pinned source and submodules. The output directory must be new.

```powershell
./installer/Companion/Build.ps1 -Work D:/mcbuild
New-Item -Type Directory -Force installer/payload | Out-Null
Copy-Item D:/mcbuild/Editor.zip installer/payload/
./installer/build.ps1
```

The final command uses the .NET 10 SDK and verifies the pinned official portable ZIP and MCo-op payloads before packaging.
