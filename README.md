# MCo-op

MCo-op turns a Minecraft Java Edition singleplayer world into a co-op world shared between friends.

**[Friends for Java 26.3](friends/README.md)** uses the Minecraft friend list by default. With Minecraft running, use **Friends → Add friend** in the launcher to search, preview skins and send invites. Accept from either window. [Pair once](docs/FRIEND-EXCHANGE.md) for activity, join requests and automatic mod downloads. Choose **Download modpack** to save a separate instance or **Download mods & join** to match the host and connect. Only run mods from hosts you trust. In Minecraft open **Co-op Worlds → Friends** or type `/coop friends`. No directory URL is needed.

**[Download the Windows x64 launcher](https://github.com/jyoung2000/mCo-op/releases/download/installer-v0.1.29/MCo-op-Installer.exe)** · [Installer release notes](https://github.com/jyoung2000/mCo-op/releases/tag/installer-v0.1.29) · [Manual installation](#manual-installation)

Launcher **0.1.29** includes **MCo-op 0.1.11 for Minecraft Java 26.3**, the existing 0.1.1 builds for older versions and matching Fabric API builds. **Back up your profiles first.** The launcher automatically installs MCo-op on compatible modded profiles. Run `MCo-op-Installer.exe --manual-install` to review new installations first.

**Bedrock LAN preview** on Java 26.3 is optional. Install or update MCo-op on a separate Fabric or NeoForge profile. Open its **…** menu and choose **Enable Bedrock LAN**. A signed-in Bedrock guest on the same network can try joining without a mod. Keep a Java host online. Bedrock players cannot take over hosting or sync the Java save. Co-op Worlds shows vanilla or modded status, estimated compatibility and host availability. See the [setup guide and limitations](docs/bedrock/README.md).

**+ New instance** lets you start fresh, browse modpacks or import a pack link. [Launcher guide](installer/Preview.md). Pick **MCo-op only** for vanilla gameplay with one mod or **Bedrock LAN** for the bridge as well. These presets use the latest supported game, Java 26.3. **Custom** lets you select another supported loader combination. **Vanilla** creates a plain 26.4.1 instance without mods. See [launcher instructions](installer/README.md).

Search across profiles by name, version, loader or launcher. Once a launched game is identified, **Stop** requests a normal close. **Force quit** requires confirmation and can lose progress. Keep the installer open to retain control.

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

## Java co-op features

- Members with an invite keep a synchronized copy of the world. Friends joining as guests do not. Whoever is playing hosts while friends drop in and out.
- When the host quits, another player takes over without losing the world. If the host crashes, a friend takes over.
- Play offline on your own copy and your changes are merged back the next time you meet.
- Save points, admins and a shared mod list are built in.
- On 26.3, search **Co-op Worlds** by name, folder or role and **Mods** by file name, mod, version or status.
- In a hosted world, `/coop code` shows verified Java members a clickable invite. Version 0.1.4 also shows the Bedrock LAN address and port when available. Share only the LAN details with Bedrock guests. `/coop code share` keeps the Java key within verified members.

## Supported versions

| Minecraft Java Edition | Supported mod loaders | Java | Manual download |
| --- | --- | --- | --- |
| 26.3 | Fabric Loader 0.20.1+ or NeoForge 26.3.0.103+ | 25 | [26.3 jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.11) |
| 1.21.1 | Fabric Loader 0.20.1+ or NeoForge 21.1.200+ | 21 | [1.21.1 jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.1-mc1.21.1) |
| 1.20.1 | Fabric Loader 0.20.1+ or Forge 47.4.29+ | 17 | [1.20.1 jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.1-mc1.20.1) |
| 1.12.2 | Forge 14.23.5.2847+ | 8 | [1.12.2 Forge jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.1-mc1.12.2-forge) |
| 1.12.2 | Cleanroom 0.7.16-alpha | 25 | [1.12.2 Cleanroom jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.1-mc1.12.2-cleanroom) |

Choose a loader built for the exact Minecraft version in the table. Fabric also requires [Fabric API](https://modrinth.com/mod/fabric-api/versions). The two 1.12.2 jars are **different**. The Forge build bundles Mixin and may conflict with MixinBooter or UniMixins.

## Windows installation

1. Close Minecraft. If you already have a supported modded profile, keep your launcher setup. No separate mod or dependency downloads are needed.
2. Run [MCo-op-Installer.exe](https://github.com/jyoung2000/mCo-op/releases/download/installer-v0.1.29/MCo-op-Installer.exe). The Windows executable includes the .NET runtime.
3. Find your profile in **All**. The installer checks Minecraft Launcher, Prism Launcher, MultiMC, CurseForge, Modrinth and ATLauncher. For other locations, use **Add folder** to pick a folder, paste a path or **Scan drives**. Vanilla profiles show the loader required for a supported version. Set up that loader and Java in your launcher, start the profile once, close the game and click **Rescan**. Give different modded versions separate game directories.
4. Check the game version, loader and path. If prompted, click **Install** to add MCo-op and any missing Fabric API. If the installer flags e4mc, remove standalone e4mc first. MCo-op already includes its tunnel.
5. Open **Installed**, choose **Launch** on the profile you want and select **Co-op Worlds** on the title screen. The launcher handles sign-in. For launchers that open their home screen, select the named profile and press **Play**.

## Updating and managing profiles

The installer checks GitHub on startup and hourly while idle. In 0.1.2 through 0.1.28, click **Check updates** and then **Update installer 0.1.29**. If you have 0.1.1 or earlier, download the latest installer once to get automatic checks.

| Control | What it does |
| --- | --- |
| **Launch** | Starts the selected instance in Prism Launcher, MultiMC, modern Modrinth or ATLauncher. For Minecraft Launcher, CurseForge and older Modrinth profiles, finish profile selection in the launcher. |
| **••• → Remove MCo-op** | Shows the selected profile and jar. Confirm **Back up and remove** to move only MCo-op to the profile’s `MCo-op backups` folder. Worlds, settings, Fabric API and other mods stay in place. |
| **Install all** | Installs into every ready folder that lacks MCo-op, across all tabs. |
| **Update all** | Backs up and upgrades older MCo-op versions in all compatible profiles. A newer local version stays in place. |
| **Include same-version builds** | Opts different builds of the same version into Update all. Leave unchecked to keep custom builds. |
| **Update installer** | Appears for a newer installer. Downloads it, verifies it, backs up the old executable and restarts. |
| **Not compatible** | Shows unsupported Minecraft versions, missing loaders and loader versions that need updating. |

**Installed** counts profiles that pass the file checks. **Verified** means the jar also matches the published download. When a scan finds a broken MCo-op installation, it backs up the old jar before replacing it and adds missing Fabric API when needed. If Minecraft is using the profile, leave the installer open and quit the game to let repair finish. **Scan details** lists results and backup paths. [Installer details and backup recovery](installer/README.md)

**Launch** stays grey during checks, repair and startup. The progress bar and timer track startup. MCo-op 0.1.1 and later report when they add **Co-op Worlds** to the title screen. Look to the right of **Singleplayer**. Narrow windows may show **Co**. If a modpack replaces the title screen, open **Singleplayer** to find the second button.

## Manual installation

1. Choose the matching release in the table above. Download its `.jar` under **Assets**. Use only one MCo-op jar per profile.
2. Close Minecraft. Remove standalone e4mc and move any old MCo-op or DropIn jar outside `mods`. Place the new jar in the profile’s `mods` folder. On Fabric, add Fabric API for that exact game version.
3. Start the same profile and choose **Co-op Worlds**. For every co-op member, use the same game version and a compatible mod setup.

## Privacy

The installer requests public release information and selected downloads from GitHub. Scanned paths and profile names stay on your computer.

World data and player names travel between friends over the e4mc relay when a direct connection isn't possible.

## Building

The main branch builds the Minecraft 26.3 mod with JDK 25. Other mod versions live on the corresponding `port/` branches. For the Windows installer, follow the [installer build and test instructions](installer/README.md#building-and-checking).

```
./gradlew build      # jar in build/libs
./gradlew :core:test # unit tests
```

## Credits

Made by yessirski. Built on [e4mc](https://github.com/vgskye/e4mc-minecraft-architectury) by Skye (MIT); this project isn't affiliated with or endorsed by e4mc.

## License

[MIT](LICENSE)
