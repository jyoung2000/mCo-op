# MCo-op Bedrock preview for Minecraft Java 26.3

This preview lets a Java host offer the current co-op world to Bedrock guests on the same local network. Geyser handles protocol translation. Floodgate lets guests use their Bedrock account. An optional Windows x64 helper advertises the world in the Bedrock LAN list.

A Bedrock guest can play while the Java host is away from the keyboard. Keep the Java world open and the computer awake. When the last eligible Java host closes the world, Bedrock guests disconnect. They cannot run MCo-op, receive Java save replicas, or take over hosting. If another synced Java player takes over with the bridge installed, guests should rejoin that host. Inventory and position should follow the player data in the latest synced Java save when the same account and linking settings are used. Verify this on a test world.

## Install on a Java host

1. Back up the world. Use a separate test profile with Minecraft Java 26.3 and Java 25. Close the game. Use Fabric Loader 0.20.1+ or NeoForge 26.3.0.103+ for this game version.
2. On Windows x64, use [installer 0.1.8](../../installer/README.md) to install or update MCo-op. Open the profile's **…** menu, choose **Enable Bedrock LAN** and confirm the folder. Existing Geyser settings stay in place. For manual setup, install [MCo-op 0.1.4](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.4) and the [unchanged optional Bedrock tools archive](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.3). Fabric also needs Fabric API. Copy the mods and config folders for just one loader into the profile, keeping existing settings and avoiding duplicate jars.
3. The installer includes discovery. For manual LAN discovery setup on Windows x64, copy the config folder from Windows-discovery into the same profile. It adds a self-contained unsigned .NET program under config/dropin/bedrock. MCo-op checks its SHA-256 before running it. Leave that file out to use direct join alone. No separate .NET installation is needed.
4. Launch the Java profile. Choose Co-op Worlds and create or import a disposable vanilla world. The host opens the LAN world through the normal MCo-op flow. Geyser can also listen when other singleplayer worlds in this profile are opened to LAN. Only the MCo-op host session launches this discovery helper.
5. On another device on the same home network, sign in to Bedrock with multiplayer enabled. Open the LAN games list, select the advertised world and join. A first-use trust prompt may appear. Verify the host before accepting. No MCo-op mod, helper, Java license, or co-op invite code is needed on this device.
6. If discovery fails, try Servers → Add Server on Windows or mobile. Use the private IPv4 address and Bedrock port shown by `/coop code` on the host. The default port is 19132. The Java LAN port and the e4mc domain are for Java. Consoles may lack manual entry. Keep console support experimental until tested.

Use a trusted local network. Geyser's built-in signaling uses TCP and UDP 19132 by default. The optional helper uses UDP 7551 for discovery and WebRTC for joining. Local firewall rules and Wi-Fi client isolation can prevent joins. No router forwarding is needed. This preview leaves MCo-op's existing Java relay and world-sync features intact. It does not establish a remote Bedrock tunnel. Bedrock account services may require internet. Do not send a guest a world key.

## Get join details

The cleanest starting point in installer 0.1.8 is **New instance → Bedrock LAN**. It has no extra gameplay mods. **MCo-op only** omits the bridge and can enable it later.

In 0.1.4, use `/coop code` inside the hosted world. Verified members can click the Java invite, private Bedrock address or port individually. Only give the Java code to trusted people who should be able to sync and host the save. Bedrock guests see the LAN details alone. Bedrock cannot redeem a Java save key. When the bridge is off, still starting, or lacks a verified private address, the message explains what is available. The address and port may change after host migration.

## Read the Co-op Worlds row

The labels use the verified world policy cached on this PC. Hover over them for details. The world type excludes MCo-op, loader infrastructure and the bridge. Data packs can affect compatibility even when a world has no extra mod jars.

| Label | Meaning |
| --- | --- |
| Vanilla or Modded | The world's declared mod list has no extra mods or has at least one. |
| Bedrock likely | No known client requirement in the manifest. Actual login and game behavior still need testing. |
| Bedrock untested | Extra content needs checking. Try an unmodified Java client, then a Bedrock guest. |
| Java only | A known content mod usually needs client support, or this preview does not support the platform. |
| Unknown or Bedrock ? | No verified policy or the current host has a different policy. |
| LAN on | The host reported active built-in Geyser signaling with Floodgate. Discovery and client compatibility are separate. |
| Bridge off | Java is hosting without the detected bridge. |
| No host | No live Java host was found. A Bedrock guest cannot launch this save. |
| Checking or Host ? | The host is being checked or has no verified availability report. |

The predictions are intentionally limited. They use mod IDs and a short list of known cases. They do not inspect every registry, network channel, mod configuration, or custom mapping. The labels are advisory and cannot block an otherwise valid guest. Optional host tools with the four pinned file hashes stay out of mod synchronization. An updated bridge build needs a fresh compatibility check and matching hashes.

## Verify before relying on a world

- Test one signed-in Bedrock account alongside the Java owner. Place and break blocks, craft, interact with a chest, change dimensions, then leave and rejoin.
- Try a second Bedrock account. Confirm separate inventories, positions and online indicators. Confirm that a guest cannot retrieve the world invite or become a successor.
- Repeat with a server-side mod and then a client-required pack. Check custom menus and interactions individually. A successful login alone does not prove a pack works.
- With a fully synced second Java host, hand off the world, then rejoin it from Bedrock. Close the last Java world and verify the listing disappears. Test a port conflict and a profile with no Geyser or Floodgate.
- To disable installer-managed tools, close Minecraft and use **… → Disable Bedrock LAN**. For manual setup, remove only the files you added. For rollback, return to the original profile and backed-up world.

## Build and test record

Version 0.1.4 updates the verified 0.1.3 JAR with the command and search changes, English translations and new version metadata. The changed classes were compiled directly with JDK 25 against Minecraft 26.3. See [the verification log](../VERIFICATION.md).

The original 0.1.3 preview is based on MCo-op main at 67b4f1ec4c2dd624b060961696b63b4255c4f361. The project release JAR for 0.1.2 matched the GitHub SHA-256. Gradle could not resolve the Foojay plugin here, so the changed Java sources were compiled directly with JDK 25 against the official Minecraft 26.3 client, libraries and the verified MCo-op 0.1.2 release. The preview replaces those classes, English translations and version metadata in the base JAR. Minecraft itself is not included.

Of 213 core JUnit tests, 212 passed and the opt-in online test was skipped. The packaged UI was checked with Minecraft's language API and simulated status data for 20 combinations. Additional checks covered Java-only fallback, private target filtering, and two Floodgate-style UUIDs. The helper was built for Windows x64. A separate Linux build in a local process test opened UDP 7551 and exited when the parent pipe closed. No full Minecraft client session, actual Windows helper run, live Bedrock gameplay, console join, or host migration was tested. Treat this as a development preview.

## Source and dependencies

- [MCo-op](https://github.com/jyoung2000/mCo-op) uses the existing guest and host-session path. Check out tag v0.1.4 and build with a JDK 25 install using the project's Gradle wrapper.
- [Geyser](https://modrinth.com/plugin/geyser/versions) 2.12.2-b1352 and [Floodgate](https://modrinth.com/mod/floodgate/versions) 2.2.7-b69 are loader-specific official builds. The Windows installer supplies Fabric API 0.166.2+26.3 when missing. See [supported versions](https://geysermc.org/wiki/geyser/supported-versions/) before updating either side.
- [BedrockLAN](https://github.com/DanTheMan827/BedrockLAN/tree/aabd56500b8582690cee3e4dde03c212526dcf88) supplies the optional LAN advertiser. The source archive in this pack includes the modified program that watches its parent's input pipe. For a new build, publish src/BedrockLanAdvertiser for win-x64 with .NET SDK 10.0.405 and update the digest in BedrockBridge.java before rebuilding the mod. The advertiser uses the built-in protocol definitions and has RakNet advertising disabled in this preview.
- [Geyser's LAN discovery issue](https://github.com/GeyserMC/Geyser/issues/6853) explains why direct connections can work when no LAN game appears. Older or newer clients may require different builds.
