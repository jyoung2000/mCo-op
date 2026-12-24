## MCo-op Installer 0.1.8 for Windows x64

Run **MCo-op-Installer.exe**. The installer is unsigned and includes the .NET runtime, MCo-op 0.1.4 for Java 26.3, the previous game branches, matching Fabric API builds and optional Bedrock tools.

- Find profiles by name, game version, loader, folder or launcher. Clear the filter to return to all profiles.
- Select **+ New instance** to create profiles in [Prism Launcher](https://prismlauncher.org/). **MCo-op only** uses NeoForge 26.3 and the mod. **Bedrock LAN** adds the host tools without extra gameplay mods. **Custom** lets you pick a supported game and loader. **Vanilla** creates an unmodded 26.4.1 profile without co-op.
- **Stop** requests a normal game close. If the game cannot close or remains open for ten seconds, **Force quit** asks for confirmation. Force quitting can lose progress. The launcher controls only a verified game process it observed after launch.
- Run `/coop code` in a 26.3 co-op world to see join details. Keep a Java host online. Bedrock cross-play is experimental.

Prism handles sign-in and game downloads. The optional **MCo-op-Prism-source.zip** is an independent source fork for developers. It adds a shortcut to the same creator inside Prism's Add Instance window. Its upstream service credentials have been removed. It is separate from the Windows installer. No fork build is needed with standard Prism.

[Guide and limitations](https://github.com/jyoung2000/mCo-op/blob/installer-v0.1.8/installer/README.md)
