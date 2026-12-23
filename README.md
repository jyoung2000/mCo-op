# MCo-op

Turns a singleplayer world into a drop-in co-op world shared between friends, for Minecraft 26.3 on Fabric and NeoForge (one jar for both).

- Every friend keeps a copy of the world. Whoever is playing hosts; friends drop in and out.
- When the host quits, another player takes over without losing the world. If the host crashes, a friend takes over.
- Play offline on your own copy and your changes are merged back the next time you meet.
- Save points, admins and a shared mod list are built in.
- Every world has its own join code. In game, `/coop code` shows the code of the world you're playing (click it to copy), and `/coop code share` posts it in chat for the other players who have the mod.

## Install

On Windows x64 the [MCo-op Installer](installer/README.md) can find profiles and install a matching [0.1.0 pre-release](https://github.com/jyoung2000/mCo-op/releases) for 26.3, 1.21.1, 1.20.1 or 1.12.2. It includes Fabric API for Fabric profiles. Back up your worlds before playing.

For manual installation of this branch on Minecraft 26.3, use Java 25.

1. Install Fabric Loader 0.20.1 or newer with Fabric API, or NeoForge 26.3.0.103 or newer for Minecraft 26.3.
2. Put `MCo-op-<version>.jar` in your `mods` folder. The same jar works on both loaders.
3. Open the **Co-op Worlds** screen from the title menu.

Don't install e4mc next to this mod: it already contains e4mc's tunnel.

## Privacy

World data and player names travel between friends over the e4mc relay when a direct connection isn't possible.

## Building

Needs JDK 25.

```
./gradlew build      # jar in build/libs
./gradlew :core:test # unit tests
```

## Credits

Made by yessirski. Built on [e4mc](https://github.com/vgskye/e4mc-minecraft-architectury) by Skye (MIT); this project isn't affiliated with or endorsed by e4mc.

## License

[MIT](LICENSE)
