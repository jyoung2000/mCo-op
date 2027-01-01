# MCo-op Installer for Windows

See the [launcher guide](Preview.md) for installer update checks and per-instance mods, shaders and resource packs. The launcher supports Modrinth, CurseForge and Planet Minecraft alongside the modpack browser. On startup the launcher installs MCo-op in compatible existing profiles across launchers. Use `--manual-install` to review first-time installs yourself.

Run [MCo-op Launcher 0.1.29](https://github.com/jyoung2000/mCo-op/releases/download/installer-v0.1.29/MCo-op-Installer.exe) on Windows 10 or 11 x64. It includes the .NET runtime, [MCo-op 0.1.11 for 26.3 and 0.1.1 for older versions](https://github.com/jyoung2000/mCo-op/releases) and matching Fabric API builds. Bundled installation works offline. Java Friends requires an internet connection. The mod itself can download native libraries when first used.

1. Close Minecraft and back up your worlds. An existing supported modded profile is enough. For vanilla, follow the listed loader requirements in your launcher, start the profile once and rescan after closing Minecraft.
2. Check the profile, game version, loader, and game directory. Use **Add folder** to browse or paste a path if your profile is missing. A custom location is remembered until the window closes.
3. If prompted, click **Install**. Fabric profiles also get Fabric API when missing. **Installed** counts profiles that pass the game, loader, client menu and dependency checks. **Verified** means the jar also matches the published release.
4. Profiles with **Launch** appear first in **All** and **Installed**. Click **Launch** and choose **Co-op Worlds** on the title screen. Profiles that need setup appear below the playable ones.

**Launch** rechecks the profile and uses your own launcher and account. Standard Prism and MultiMC instances launch by folder ID. Modern Modrinth uses its instance ID and ATLauncher uses the instance name. If prompted, locate your trusted launcher executable. For Minecraft Launcher, CurseForge, older Modrinth profiles or folders without a usable instance ID, choose the displayed profile inside the launcher and press **Play**.

## Live search and filters in 0.1.16

In **Modpacks** and **+ Content**, typing or changing a checkbox refreshes results after a 375 ms pause. Search or Enter runs immediately. Online providers receive your query as you type. Keep private information out of online searches.

Open **Minecraft**, **Loaders** or **Sources** below the search field. Check multiple choices in any group. For example, Minecraft 1.20.1 with Fabric and Forge shows releases for either loader on that game version. **Reset** restores all available choices. Source buttons are shortcuts for one catalog or all catalogs. Direct modpack links resolve against their original provider.

### Display modes and datapacks

Open **Tweaks → Game settings → Basics → Display mode**. Choose Windowed, Borderless fullscreen or Exclusive fullscreen, save the preset and enable automatic Tweaks. Launch the instance through MCo-op. For Java 1.12.2, 1.20.1 and 1.21.1, leave the launcher open until it detects the game and fits its window to the monitor. Java 26.x uses Minecraft’s native modes. Direct 26.3 launches with a managed mode use the same background thread limit as Iris unless you already specified one.

Open **+ Content → Datapacks** on a supported Java instance with a saved world. Search Modrinth or browse CurseForge and Planet Minecraft. You can also import a local ZIP. Back up the world and close Minecraft first. Choose **Add to world…**, select the world folder and check the destination and files before confirming. Datapacks can run commands and modify saves. Only install packs you trust. Check **Installed** to see the files for a world. Java 1.12.2 and Bedrock are excluded.

**+ Content** starts on the current game version. Check other installed versions to find releases for eligible instances. When choosing a different target, review the version, loader, instance name and file before confirming. Tweaks downloads keep their chosen destinations. Website tabs use each site's own filters and compatibility information.

## Tweaks in launcher 0.1.29

Use **Apply to** to choose an instance and edit shared defaults or selected versions. For switches, the checkbox and ON/OFF button show the same value. Mixed means the selected versions disagree. Reset removes your saved override. **Auto-apply saved keybinds** is on by default for new presets, independently of settings and packs. Older disabled presets keep keybinds off until you enable them.

Settings show silent, automatic previews recorded in Minecraft Java 26.3 demo mode with Iris and Complementary Reimagined r5.10.1. Some settings share a category clip. Point to a row or focus it with the keyboard to change the scene. Pack previews use creator images, local artwork or a matching recording when available. Sample scenes do not represent an unknown pack.

In **Game settings**, scroll over the category strip or focus it and press Left or Right to wrap between the first and last categories. Clear a search first.

In **Client mods**, filter optional Modrinth projects by name or group. Cards automatically show gallery images or labeled project icons. The entire card acts as a single switch. **Install** adds the newest matching stable release and required dependencies to the selected instance. Only install code you trust. When only a compatible beta is available, the switch reads **Install beta**. **Disable** keeps the verified file as a .jar.disabled file. **Enable** restores it. Other mods can require a disabled mod. Check dependencies before launching. The controls match compatible published files by filename and checksum, so renamed or modified JARs may require manual review. Availability varies by loader and version. Voice, cross-server chat and other network features may need separate services or server support. This catalog does not connect to Feather accounts or implement the Feather server API.

In **Tweaks → Client HUD**, try **Starter layout** or select from 24 widgets across Widgets, Combat and Stats. Drag or nudge a widget with the arrow keys. Under **Apply to**, check one or more compatible instances. The first checked layout supplies the preview. Saving copies it to all checked instances and backs up existing layouts. **Expand preview** fills the launcher window with the editor without opening another window. Done or Escape returns to the tab with the draft intact. Adjust Crosshair or Style & zoom and choose **Save HUD** with Minecraft closed. The preview uses example values. MCo-op 0.1.11 on Java 26.3 Fabric and NeoForge reads the same instance layout. In game, press **F7** to edit, click HUD to cycle the three groups, and press F7 again to save. Escape cancels. F1 hides the HUD with the rest of Minecraft.

- **Widgets** toggles FPS, XYZ, compass direction, ping, armor points, local time, left/right clicks per second and keystrokes. Drag a widget by its text or keycaps. Switch the toolbar between top and bottom to reach covered widgets. Coordinates and direction respect reduced debug information.
- **Style** changes scale, color, panel backgrounds and zoom. Choose 2×, 4× or 8× and hold Z while playing. Click the key button and press an unused letter to rebind. Release to restore normal FOV and sensitivity.
- **Aim** cycles between vanilla, plus, dot, ring and corners. Adjust radius, gap, outline and shared accent. The vanilla cooldown indicator remains separate.

[Feather](https://feathermc.com/) advertises an editable HUD, FPS and keystrokes. The [client comparison](https://microcontrollersdev.github.io/Alternatives/latest/feather/) also lists zoom, coordinates, crosshairs and additional combat and server-specific modules. This preview implements the HUD features above. It does not include Feather's full mod collection, server automation or voice chat.

## New in 0.1.29

- Select a Client mods card once to install a matching release with dependencies, disable it or enable it. Beta-only installs are labeled. Only install mods you trust.
- Client HUD shows the whole game frame inside the launcher. Check compatible instances, arrange 24 widgets and save. F7 edits the same layout in Minecraft.
- Tweaks includes automatic previews, category wraparound and a separate switch for applying saved keybinds.

## New in 0.1.22

- Friends shows paired players’ singleplayer and co-op world names. Pairing shares your world display name with that friend.
- Press F7 in Java 26.3 to customize your HUD. The mod adds zoom, crosshairs, FPS, keystrokes and coordinates.
- Choose windowed, borderless or exclusive fullscreen in Tweaks. Use **+ Content → Datapacks** to add compatible packs to a closed Java world. Back up your save first.

## Changes in 0.1.18

Search **Tweaks** for 77 game settings across Basics, Controls, Video, HUD, Chat, Sound and Skin. Keybinds and packs have their own tabs. Choose shared defaults or check Minecraft versions for overrides. Enable **Auto-apply game settings and packs** and save to apply managed settings. Version-specific options are skipped on unsupported versions. Minecraft 26.3 switches to Custom when you manage a setting controlled by a graphics preset.

For direct 26.3 launches with Iris, MCo-op passes `-Dmax.bg.threads=1` through the new launcher process to reduce simultaneous shader compilation. This may slow background loading. If another launcher is already open or ignores inherited Java options, close it first or set the same argument in that instance's Java settings. Explicit thread limits take precedence.

Modpack and content catalogs now update as you type. Combine multiple Minecraft versions, loaders and sources with checkboxes. The instance library still filters locally until you submit a search.

## Search across sources in 0.1.15

Typing in the library filters installed instances locally. Press **Enter** to send the term to online modpack catalogs or open a supported modpack link. Pasted project and version links go to their provider directly. Search terms can be visible to the providers, so keep private codes out of the search field.

- **Modpacks** starts on **All sources**. Modrinth, CurseForge, Feed The Beast and Technic results arrive together. Use the provider buttons to narrow the search. Exact names rank first and different catalogs retain separate release lists. Counts and unavailable sources appear above the results.
- **+ Content** combines Modrinth and CurseForge mod results. For a submitted search, Planet Minecraft runs in a web tab. Shaders and texture packs use Modrinth galleries with CurseForge and Planet Minecraft web tabs. Web tabs require Edge WebView2 and may ask for site verification. Multi-version installs from Tweaks use the compatible Modrinth files.
- Mod results include loaders available in eligible instances for selected Minecraft versions. The current loader takes priority. Choosing another loader in the release menu targets an existing matching instance. Check the instance name, loader and files in the confirmation before installing. Local imports stay with the original instance.

## Minecraft version checkboxes in 0.1.14

- **Library** shows checked Minecraft versions. Search and bulk install/update actions use the same version filter. **Clear** resets both.
- **New instance → Start fresh → Custom** creates one instance per checked Minecraft and loader combination. Multiple names get the game and loader suffix. Check all names before retrying a partially completed batch.
- **Tweaks** lets you edit shared defaults or check versions for subsequent changes. Pick a reference instance first. With multiple instances of the same game version, downloads target the reference instance or the first eligible profile shown for that version. Version presets apply to other compatible instances of that version on launch when automatic application is on.
- **Game settings** reads the reference profile when there is no saved override or shared default. Set the values you want to manage, enable **Auto-apply game settings and packs**, then choose **Save tweaks**. Managing render distance on Minecraft 26.3 also selects Custom graphics so the game keeps the chosen distance.
- **Shaders** shows which checked versions need Iris or Oculus. Review and install each required loader before playing. If a loader is missing, the launcher skips shader changes for that instance and reports it on save.
- **Shaders** and **Texture packs** show the primary release alongside its Minecraft version. For multiple versions, Modrinth downloads prefer the same release ID, then the same version label, then the first compatible release. Review the file and release for every target before confirming. A missing match stops the batch before downloading. Completed installations are kept if a later download fails.
- From **+ Content**, use **Also install for** to add other Minecraft versions to the current instance's Modrinth shader or resource pack download. Local imports, other providers and executable mods use a single instance.

## Pack previews in 0.1.13

Open **Tweaks**, choose **Shaders** or **Texture packs**, then open downloads. Pick a Modrinth project and browse its screenshots with the arrows or **Enlarge** before installing. These are creator images for the project. The selected version and your own hardware may look different.

The launcher can save a screenshot alongside its local Tweaks cache after installation. Pick an installed ZIP in the dropdown to inspect it before choosing **Use**. For uncached ZIPs the launcher checks for an embedded preview, labels pack icons separately and indicates when no image is available.

## Shared Tweaks

Open **Tweaks** and choose a closed instance. Pick **Shared defaults** for common settings, keybinds and shaders, or check one or more Minecraft versions to override them. Click a keycap and press a key, or use its arrow for mouse buttons. Unchecked settings keep their current values unless inherited from a shared preset.

In **Shaders** or **Texture packs**, download a compatible ZIP or select one already installed. Texture choices apply to the selected Minecraft version and replace external packs in the active list. Review Iris or Oculus and any required dependencies before installing. Without a supported loader the launcher leaves shader settings alone.

Enable **Auto-apply game settings and packs** and click **Save tweaks** to apply the selection now and on subsequent launches through MCo-op. The preset and cached packs stay under `%LOCALAPPDATA%\MCo-op\Tweaks`. Existing settings files are backed up under `mcoop-tweaks-backups` inside each changed instance. Turning automatic application off stops future changes and leaves existing settings in place.

## New instances and search

Select **+ New instance** and choose **Start fresh**, **Modpacks** or **Import link**. You can also paste a pack link into the library search box and press Enter.

For a fresh instance, enter a unique name, choose the library folder and click **Create instance**. For a portable Prism installation, select its own data folder. Existing instances are left alone. Add a custom folder again if it is outside the default launcher search locations. [Prism Launcher](https://prismlauncher.org/) handles Microsoft sign-in, Java and game downloads. Restart Prism if its instance list was already open.

| Preset | Contents |
| --- | --- |
| MCo-op only | NeoForge 26.3 with MCo-op as the only mod |
| Bedrock LAN | The same game plus Geyser, Floodgate and Windows LAN discovery |
| Custom | A supported game and loader selected from the menu, with MCo-op and Fabric API where required |
| Vanilla | Plain 26.4.1, the latest Java release at build time, without MCo-op or the Bedrock bridge |

The creator uses Prism's instance format. Cleanroom still requires the existing launcher setup. The [optional companion source fork](https://github.com/jyoung2000/mCo-op/releases/tag/installer-v0.1.8) adds a Windows shortcut inside Prism's own instance dialog. A normal Prism installation works with the installer. The separate fork has no upstream service credentials.

Profile search matches all typed words across name, loader, version, launcher and folder. **Clear** resets it. The bulk controls use the search across tabs and skip profiles the installer is currently tracking.

## Automatic repair and launch status

Scans and pre-launch checks look for missing loader code, an incorrect game build, missing Co-op Worlds screens or menu hooks, and missing Fabric API. With a single identifiable broken MCo-op jar, the installer backs it up in the profile’s `MCo-op backups` folder, restores a compatible build and checks the result. A truncated archive can be recovered under the exact release filename. If only Fabric API is missing, the installer adds it without replacing the mod. Use `--manual-install` to review new installations first.

Grey **Launch** means the installer is busy or the profile needs attention. Close Minecraft and leave the installer open to retry a locked repair automatically. If a profile stays grey, check **All** and **Scan details** for duplicates, shared folders, a newer incompatible build or conflicting dependencies. Resolve the conflict and click **Rescan**. Green means the files passed inspection. Other mods and your launcher's Java settings can still affect startup.

The installer watches the profile log for up to five minutes after launch, including when the launcher asks you to press Play manually. **Cancel wait** ends tracking and leaves Minecraft open. When a new Java process owns that log and the game window or Co-op Worlds menu is recognized, **Stop** asks Minecraft to close normally. Give the world time to save. If the window is unavailable or the process is still running ten seconds later, **Force quit** requires explicit confirmation. It can damage unsaved worlds and disconnect guests. The installer never force quits automatically.

Tracking continues across rescans in the same installer session. Closing the installer leaves games running. An ambiguous log owner, an older process or an inaccessible game stays outside these controls. Use Minecraft's own quit option in that case.

For Minecraft 26.3, use **Check updates** and **Update** to get MCo-op **0.1.11**. Look for **Co-op Worlds** to the right of **Singleplayer**. Narrow windows may show **Co**.

## Optional Bedrock LAN preview

After installation, open **… → Enable Bedrock LAN** on a verified 26.3 Fabric or NeoForge profile. Confirm the profile path. Use a separate test profile on a trusted network. This installs Geyser, Floodgate and an unsigned Windows x64 LAN advertiser. Geyser can listen whenever any world in this profile is opened to LAN. Existing settings are preserved. Check them if direct join on port 19132 fails. Keep a Java host online.

The installer refuses duplicate bridge mods. **Disable Bedrock LAN** moves unmodified managed tools to the profile's backups and leaves settings, account keys and saves intact. Disable it before removing MCo-op. The installer tracks installation separately from the in-game live status. See the [Bedrock guide](../docs/bedrock/README.md) for supported guests, test steps and known limitations.

### Removing or replacing MCo-op

Close Minecraft, open **Installed** and click **••• → Remove MCo-op**. Check the profile and full path, then select **Back up and remove**. The installer rechecks the file, moves it to `MCo-op backups` inside that game directory and refreshes the counts. Other mods, Fabric API, settings and worlds stay in place. Removal is disabled for ambiguous duplicates and shared modded folders. Resolve the conflict in the launcher and rescan.

To reinstall, click **Install** on the profile in **All**. For a different build, **••• → Replace** backs up the old jar and installs the published build. To restore an original build, close Minecraft and move any replacement out of `mods`. Use the original path in **Scan details** and copy the backup there under its original name without the timestamp, identifier or `.bak` suffix.

| Game | Loader | Java | Fabric API included if needed |
| --- | --- | --- | --- |
| 26.3 | Fabric 0.20.1+ or NeoForge 26.3.0.103+ | 25 | 0.166.2+26.3 |
| 1.21.1 | Fabric 0.20.1+ or NeoForge 21.1.200+ | 21 | 0.116.7+1.21.1 |
| 1.20.1 | Fabric 0.20.1+ or Forge 47.4.29+ | 17 | 0.92.6+1.20.1 |
| 1.12.2 | Forge 14.23.5.2847+ | 8 | — |
| 1.12.2 | Cleanroom 0.7.16-alpha | 25 | — |

These are the installer’s accepted combinations for this release. Keep each loader on the correct game version. The Java column lists requirements. Check the actual runtime in your launcher. The installer leaves Java, loaders, launcher settings, and worlds alone. Forge 1.12.2 includes Mixin and can conflict with MixinBooter or UniMixins. Remove standalone e4mc before installing.

## Updates and bulk installation

The installer checks the public GitHub releases on startup, hourly when idle and when you choose **Check updates**. A failed check leaves the bundled catalog or the last successful check available. Restart offline to use only bundled builds. The installer never sends your profile list to GitHub.

- **Install all** targets every ready folder without MCo-op, even when another tab is selected. **Update all** upgrades every compatible older build. Hover over either button for its target list. **Include same-version builds** also replaces recognized alternate builds of the same version. Unknown versions require individual review. A detected newer version stays installed.
- Each destination is checked again before writing. The installer verifies the download size, SHA-256 and mod metadata, stages and verifies the files, preserves the old jar, then checks the result. See **Scan details** for per-profile outcomes and backup paths. An error in one folder does not prevent other eligible profiles from being processed.
- **Update installer** appears when a newer stable installer is available. Keep the executable in a writable folder. The installer saves the previous executable beside it as a `.bak` file and restarts after verification. If needed, close the installer and restore that backup under the original executable name.
- **Not compatible** shows the detected game and loader requirements. A supported profile with conflicting mods can instead show **Needs setup** under **All**. Neither case permits a bulk install or update.

## Finding profiles

The installer searches known Minecraft Launcher, Prism Launcher, MultiMC, CurseForge, Modrinth and ATLauncher locations, including common portable locations on fixed drives. It reads launcher metadata, including the Modrinth profile index through the Windows SQLite library in read-only mode. It checks jar manifests and hashes locally. No launcher passwords or account files are required.

**Add folder → Scan drives** searches fixed local drives for launcher metadata, including vanilla versions, snapshots and custom modpacks. The search skips links, offline files, system folders, game saves and common cache and development folders. Cancel keeps the previous results. Add a specific folder to check a skipped or portable location. Installation is limited to compatible modded profiles.

Choose the launcher or instance directory if a bare `mods` folder has no version metadata nearby. A manually selected tree is searched up to seven levels and 12,000 subdirectories. Saves, linked directories, and bulky content folders are excluded. **Scan details** lists locations and errors. If two different modded game versions or loaders share one directory, give them separate game directories in the launcher.

## Building and checking

Use the .NET 10 SDK on Windows with PowerShell 7. From the repository root run

```powershell
.\installer\build.ps1
.\installer\Checks\GuiSmoke.ps1
.\installer\Checks\GuiSmoke.ps1 -Bulk
dotnet run --project installer/Checks -c Release -- --check-releases
```

The build verifies the files pinned in [catalog.json](catalog.json) and [bedrock.json](bedrock.json), fetching missing files from GitHub Releases and Fabric Maven. It runs the disposable profile checks and builds `installer/publish/MCo-op-Installer.exe`. The GUI tests use temporary profiles. The bulk test launches the installer with `--folder <directory>` to restrict scanning to its fixtures. The last command validates the live feed and downloads each pinned mod through the updater for verification. For a read-only inventory, run `dotnet run --project installer/Checks -c Release -- --scan`.

Publish installer releases as `installer-vX.Y.Z` with the asset `MCo-op-Installer.exe` and a matching file version. Only stable installer releases qualify. Mod releases may be pre-releases. Keep the tag and asset suffixes in [catalog.json](catalog.json), changing the three-part mod version in both. The updater chooses the highest compatible version number for each release line. New Minecraft versions, naming conventions or changed loader requirements need a catalog and installer update. Keep the version, game and loader markers in the mod manifest and jar. Check prerequisites and the published SHA-256 before changing bundled builds.

MCo-op is [MIT licensed](../LICENSE) and includes e4mc by Skye. The embedded Bedrock tools archive contains third-party licenses and the modified BedrockLAN helper source. The same archive is available on the [mod release](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.3). See the [Forge 1.12.2 release notes](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.1-mc1.12.2-forge) for additional library licenses. Fabric API is Apache-2.0 licensed and includes its license in each jar.
