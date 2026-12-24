## MCo-op Installer 0.1.7 for Windows x64

Close Minecraft and back up important worlds before installing. The unsigned, self-contained executable includes MCo-op 0.1.3 for Java 26.3, the existing four 0.1.1 builds for older Minecraft versions and the required Fabric API builds.

- On an installed 26.3 Fabric or NeoForge profile choose **••• → Enable Bedrock LAN** to add the experimental bridge. The extra files are bundled, so the executable is larger. Normal and bulk installs leave this feature off.
- Geyser can listen on any world opened to LAN in that profile. Use a trusted private network. Keep the Java host online. Bedrock gameplay, consoles and the Windows discovery helper still need testing on real devices.
- Disable Bedrock LAN from the same menu to back up managed tools and retain settings, keys and saves. The installer checks file locks and recognizes misplaced releases from other supported game versions.

The Windows x64 installer passed automated checks on disposable profiles. For live cross-play testing, use a separate profile and a backed-up world.

[Setup guide](https://github.com/jyoung2000/mCo-op/blob/installer-v0.1.7/installer/README.md) · [Mod, optional tools, helper source and licenses](https://github.com/jyoung2000/mCo-op/releases/tag/v0.1.3)
