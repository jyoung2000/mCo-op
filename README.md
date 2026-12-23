# MCo-op

MCo-op turns a Minecraft Java Edition singleplayer world into a co-op world shared between friends.

**[Download the Windows x64 installer](https://github.com/jyoung2000/mCo-op/releases/download/installer-v0.1.4/MCo-op-Installer.exe)** · [Installer release notes](https://github.com/jyoung2000/mCo-op/releases/tag/installer-v0.1.4) · [Manual installation](#manual-installation)

Installer **0.1.4** lists profiles with a **Launch** button first in **All** and **Installed**. It checks GitHub for new mod and installer releases and includes the **MCo-op 0.1.0 pre-release** for offline installation. Back up important worlds before playing.

- Every friend keeps a copy of the world. Whoever is playing hosts; friends drop in and out.
- When the host quits, another player takes over without losing the world. If the host crashes, a friend takes over.
- Play offline on your own copy and your changes are merged back the next time you meet.
- Save points, admins and a shared mod list are built in.
- Every world has its own join code. In game, `/coop code` shows the code of the world you're playing (click it to copy), and `/coop code share` posts it in chat for the other players who have the mod.

## Supported versions

| Minecraft Java Edition | Supported mod loaders | Java | Manual download |
| --- | --- | --- | --- |
| 26.3 | Fabric Loader 0.20.1+ or NeoForge 26.3.0.103+ | 25 | [26.3 jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.0) |
| 1.21.1 | Fabric Loader 0.20.1+ or NeoForge 21.1.200+ | 21 | [1.21.1 jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.0-mc1.21.1) |
| 1.20.1 | Fabric Loader 0.20.1+ or Forge 47.4.29+ | 17 | [1.20.1 jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.0-mc1.20.1) |
| 1.12.2 | Forge 14.23.5.2847+ | 8 | [1.12.2 Forge jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.0-mc1.12.2-forge) |
| 1.12.2 | Cleanroom 0.7.16-alpha | 25 | [1.12.2 Cleanroom jar](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.0-mc1.12.2-cleanroom) |

Choose a loader built for the exact Minecraft version in the table. Fabric also requires [Fabric API](https://modrinth.com/mod/fabric-api/versions). The two 1.12.2 jars are **different**. The Forge build bundles Mixin and may conflict with MixinBooter or UniMixins.

## Windows installation

1. Set up a supported loader and Java version in your launcher. Start the profile once, then close Minecraft. Give different modded versions separate game directories.
2. Run [MCo-op-Installer.exe](https://github.com/jyoung2000/mCo-op/releases/download/installer-v0.1.4/MCo-op-Installer.exe). It includes the .NET runtime, all five jars and the matching Fabric API builds.
3. Find your profile in **All**. The installer checks common locations for Minecraft Launcher, Prism, MultiMC, CurseForge, Modrinth and ATLauncher. For a custom location, choose **Add folder** and browse or paste the path to your launcher or instance folder.
4. Check the game version, loader and path. Click **Install** to add MCo-op and any missing Fabric API. If the installer flags e4mc, remove standalone e4mc first. MCo-op already includes its tunnel.
5. Open **Installed**, choose **Launch** on the profile you want and select **Co-op Worlds** on the title screen. The launcher handles sign-in. For launchers that open their home screen, select the named profile and press **Play**.

## Updating and managing profiles

The installer checks GitHub on startup and hourly while idle. In 0.1.2 or 0.1.3, click **Check updates** and then **Update installer 0.1.4**. If you have 0.1.1 or earlier, download the latest installer once to get automatic checks.

| Control | What it does |
| --- | --- |
| **Launch** | Starts the selected instance in Prism Launcher, MultiMC, modern Modrinth or ATLauncher. For Minecraft Launcher, CurseForge and older Modrinth profiles, finish profile selection in the launcher. |
| **Install all** | Installs into every ready folder that lacks MCo-op, across all tabs. |
| **Update all** | Backs up and upgrades older MCo-op versions in all compatible profiles. A newer local version stays in place. |
| **Include same-version builds** | Opts different builds of the same version into Update all. Leave unchecked to keep custom builds. |
| **Update installer** | Appears for a newer installer. Downloads it, verifies it, backs up the old executable and restarts. |
| **Not compatible** | Shows unsupported Minecraft versions, missing loaders and loader versions that need updating. |

**Installed** counts profiles with a detected MCo-op jar, including other builds. **Verified** means the jar matches the published download. Use **•••** next to Launch to back up and replace a different build. Find backups in the profile’s `MCo-op backups` folder. **Scan details** lists results for each folder. Use **Rescan** after changing files outside the installer. [Installer details and backup recovery](installer/README.md)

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
