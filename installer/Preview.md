# MCo-op Launcher 0.1.29 for Windows x64

This unsigned build includes MCo-op 0.1.11 for Java 26.3, an instance editor and portable Prism Launcher 12.0.0. There is no separate Prism installation step.

**Friends** uses Minecraft Java accounts. Update your 26.3 instance first. Keep Minecraft open and signed in. Choose **Friends → Add friend** to search by exact name, preview skins and send invites. Accept from the Friends page or in game. To share activity, one friend clicks **Copy code** and the other clicks **Paste code** once. Check the Minecraft version, loader and modpack on each activity card. **Download modpack** saves the provider release as an instance without playing. For a custom host, it saves the mod jars only. **Download mods & join** matches the active host jars. Use **Request to join** for a solo world. Only approve **Run & join** for a host you trust. This runs their mods in a new instance and excludes saves and custom pack settings. In game, use **Co-op Worlds → Friends**. If you configured a private directory, choose **Advanced → Turn off** to return to Java Friends. [Friends guide](https://github.com/jyoung2000/mCo-op/blob/v0.1.11/friends/README.md).

**Before opening** close your games and back up any profiles you care about. This launcher automatically installs MCo-op and missing Fabric API dependencies into compatible profiles it discovers, including profiles from other launchers. It skips Vanilla, unsupported or shared directories, disabled copies, profiles with an MCo-op backup folder and games detected as running. The installer checks again after the game closes. To review new installations manually, start `MCo-op-Installer.exe --manual-install`. New packs and new modded instances created here always include MCo-op.

1. Extract the artifact ZIP and run **MCo-op-Installer.exe**. The executable contains both runtimes. The accompanying source and notice files are for reference.
2. Choose **Microsoft sign-in** to open the account panel. On a new setup, select **Add Microsoft account**. Complete Microsoft's verification in your browser or on your phone with an account that owns Minecraft Java Edition. Return with **← Instances**. Never send a sign-in code to another person.
3. Choose **+ New instance**. Pick **Start fresh** to choose a preset, **Modpacks** to browse catalogs, or **Import link** to paste a pack URL. Keep **MCo-op library** selected for the integrated experience. Use the search box to find an instance by name, version, loader or launcher. The colored cards show the game, loader, status and available actions.
4. Click **Launch**. First play requires internet for game files, loader dependencies and Java if needed. Complete any remaining setup in the panel. If setup returns to the library without launching, click **Launch** again. Minecraft opens in its own game window.
5. Close Minecraft before making changes. Choose **••• → Edit instance…** to open the editor inside MCo-op. Closing the editor refreshes your cards. Keep MCo-op open during play to use **Stop** or **Force quit**. Force quitting may lose unsaved progress.

## New in 0.1.29

- Select a Client mods card once to install a matching release with dependencies, disable it or enable it. Beta-only installs are labeled. Only install mods you trust.
- Client HUD shows the whole game frame inside the launcher. Check compatible instances, arrange 24 widgets and save. F7 edits the same layout in Minecraft.
- Tweaks includes automatic previews, category wraparound and a separate switch for applying saved keybinds.

## New in 0.1.22

- Friends shows paired players’ singleplayer and co-op world names. Pairing shares your world display name with that friend.
- Press F7 in Java 26.3 to customize your HUD. The mod adds zoom, crosshairs, FPS, keystrokes and coordinates.
- Choose windowed, borderless or exclusive fullscreen in Tweaks. Use **+ Content → Datapacks** to add compatible packs to a closed Java world. Back up your save first.

## Changes in 0.1.18

Search **Tweaks** for 77 game settings across Basics, Controls, Video, HUD, Chat, Sound and Skin. Keybinds and packs have their own tabs. Choose shared defaults or check Minecraft versions for overrides. Enable **Apply automatically before launch** and save to apply the checked settings. Version-specific options are skipped on unsupported versions. Minecraft 26.3 switches to Custom when you manage a setting controlled by a graphics preset.

For direct 26.3 launches with Iris, MCo-op passes `-Dmax.bg.threads=1` through the new launcher process to reduce simultaneous shader compilation. This may slow background loading. If another launcher is already open or ignores inherited Java options, close it first or set the same argument in that instance's Java settings. Explicit thread limits take precedence.

Modpack and content catalogs now update as you type. Combine multiple Minecraft versions, loaders and sources with checkboxes. The instance library still filters locally until you submit a search.

## New in 0.1.15

Type in the library to filter installed instances. Press **Enter** to search Modrinth, CurseForge, Feed The Beast and Technic together or open a supported modpack link. **+ Content** combines mod results across Modrinth and CurseForge, checks eligible loaders for the same Minecraft version and keeps website searches in labeled tabs. Review the destination before installing. Online search sends your query to providers, so keep private codes out of the search field.

## New in 0.1.14

Filter the library by Minecraft version or check several versions under **New instance > Start fresh > Custom** to create separate profiles. In **Tweaks**, preview creator screenshots before downloading shaders or texture packs. Check the release and Minecraft version for each target before confirming a multi-version download.

## Shared Tweaks

Open **Tweaks** and choose a closed instance. Pick **Shared defaults** for common settings, keybinds and shaders, or check individual Minecraft versions to override them. Click a keycap and press a key, or use its arrow for mouse buttons. Unchecked settings keep their current values unless inherited from a shared preset.

In **Shaders** or **Texture packs**, download a compatible ZIP or select one already installed. Texture choices apply to the selected Minecraft version and replace external packs in the active list. Review Iris or Oculus and any required dependencies before installing. Without a supported loader the launcher leaves shader settings alone.

Enable **Apply automatically before launch** and click **Save tweaks** to apply the selection now and on subsequent launches through MCo-op. The preset and cached packs stay under `%LOCALAPPDATA%\MCo-op\Tweaks`. Existing settings files are backed up under `mcoop-tweaks-backups` inside each changed instance. Turning automatic application off stops future changes and leaves existing settings in place.

## Installer updates

Choose **Check updates** to compare the installed launcher with the latest verified stable installer on GitHub. The results also show MCo-op versions and profiles with updates. Choose **Update installer** if offered. The installer verifies the download, keeps a backup and restarts. A stable release supersedes a preview with the same version number. Test artifacts do not enter the stable update feed.

## Adding content to one instance

1. Close the game and choose **+ Content** on its card. The instance name, Minecraft version, loader and destination appear at the top. Use **Installed** to inspect files in the selected category.
2. Select **Mods**, **Shaders** or **Resource packs**. **Modrinth** offers all three. **CurseForge** offers mod search through the Modpacks.ch catalog and opens its website for the other categories. Select a result and check its version. Only install files you trust.
3. For a direct download, choose **Install**, review the files and select **Install files**. The launcher checks the published sizes and hashes, adds required mod dependencies where available and preserves existing files. It cannot guarantee mod interoperability. A missing compatible dependency, a conflicting mod ID or a damaged file can block installation.
4. **Planet Minecraft** uses a tag search on the creator site. The website panel uses Microsoft Edge WebView2. Choose a Java Edition file for your game and loader. For completed in-panel downloads use **Install download…**. If a site needs verification, a separate browser or another source, use **Open in browser**, then **Import file…**. Imported files have no catalog checksum or automatic dependency resolution. The launcher checks archive structure and loader metadata where available.
5. Mods go into `mods`, shader ZIPs into `shaderpacks` and resource ZIPs into `resourcepacks`. Enable resource packs under **Options → Resource Packs**. Install a compatible shader loader such as Iris first and select the shader in video settings. Shader and resource packs remain ZIPs. Vanilla profiles only offer resource packs.

## Choosing an instance

- **MCo-op only** and **Bedrock LAN** use Java 26.3 with NeoForge. **Custom** lets you choose a supported version and loader. **Vanilla** creates a plain Java 26.4.1 instance without a loader, MCo-op or the Bedrock bridge.
- **Modpacks** searches Modrinth, Feed The Beast, CurseForge and Technic. For Tekkit, choose **Technic / Tekkit**. Tekkit 2 and Tekkit SMP use Forge on 1.12.2. Older Tekkit editions can require unsupported game versions. MixinBooter may conflict with the MCo-op Forge build. Test with a new world first.
- **Import link** opens the same browser. Paste a project or version link directly into the instance search box or the modpack browser and press Enter. A version link selects that release. If the release is unsupported, use the project page link to see other versions. Only recognized provider links are accepted.
- Choose a version and unique name, then click **Install with MCo-op**. Older loaders may be raised to the minimum supported version in the same series. Optional and server-only files are skipped. These changes can affect pack behavior. Downloads use provider metadata, including the Feed The Beast and Modpacks.ch public catalogs and CFWidget for CurseForge slugs.
- If a publisher restricts a CurseForge download, choose **Open included importer** when offered. Complete any required steps and choose **← Instances** to scan for the new profile. Some files may still require a manual download or a newer loader. MCo-op never substitutes another pack version for a pinned link.

Examples you can paste include [Tekkit 2](https://www.technicpack.net/modpack/tekkit-2.1935271), [Tekkit SMP](https://www.technicpack.net/modpack/tekkit-smp.1988819), [Simply Optimized Continued](https://www.curseforge.com/minecraft/modpacks/sop-continued/files/8665375), [FTB Evolution](https://www.feed-the-beast.com/modpacks/125-ftb-evolution?version=100684) and [Fabulously Optimized](https://modrinth.com/modpack/fabulously-optimized).

- Packs can run third-party code. Only install packs you trust. The launcher checks the downloaded files against provider metadata. It stages a new instance and adds MCo-op and any missing Fabric API before placing it in your library. Canceling or failing verification discards the staged files.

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

Back up your instances before using the launcher. Never share account files. The launcher keeps changed runtime installations under an .old suffix when it repairs them. It leaves profiles from external launchers in their original locations. If you select an external launcher's folder in the creator, that launcher continues to handle sign-in and play.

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
