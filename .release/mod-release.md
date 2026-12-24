## MCo-op 0.1.3 for Minecraft Java 26.3

Use the same JAR for Fabric Loader 0.20.1+ or NeoForge 26.3.0.103+ on Java 25. Fabric requires Fabric API. The older game versions keep their existing downloads.

- Co-op Worlds shows whether a world is vanilla or modded, estimated Bedrock compatibility and live Java host status.
- Java hosts can optionally run Geyser and Floodgate. Bedrock guests on the same trusted LAN can try joining without installing a mod or running a dedicated server.
- The Java host must keep the world open. Bedrock guests cannot take over a Java save. Client-required content mods, consoles and automatic discovery need real-device testing.

Back up your world and use a separate test profile. Windows x64 users can install MCo-op, open the profile’s **•••** menu and choose **Enable Bedrock LAN** in installer 0.1.7. The optional tools ZIP is for manual setup or installer builds. It includes licenses and the modified discovery helper source. Geyser can listen for any world opened to LAN in that profile.

See the [Bedrock guide](https://github.com/jyoung2000/mCo-op/blob/v0.1.3/docs/bedrock/README.md) for manual setup, the direct join fallback, unverified scenarios and how this preview was built. The changed classes were compiled against Minecraft 26.3 and packaged with the verified 0.1.2 release.
