# Session notes

## Preflight (2026-11-16)

- `java -version`: bare PATH in the agent's Bash shell resolves to **17.0.20.1**; `JAVA_HOME` (Windows env and `.claude/settings.local.json`) is `C:\Program Files\Microsoft\jdk-25.0.5.21-hotspot`, and with `$JAVA_HOME/bin` first on PATH `java -version` reports **25.0.5**. Every command in this session is run with JAVA_HOME + PATH set to JDK 25. Treated as PASS with that workaround; the user PATH still lists JDK 17 first.
- Branch `dropin`, working tree clean at `b874fe1`: PASS.
- `CLAUDE.md` starts with `# DropIn Co-op`, no `AGENTS.md`: PASS.
- `docs/DESIGN.md`, `docs/MILESTONES.md` exist: PASS.

## M0 — DONE (2026-11-16)

Gate passed in this session: build, core tests, suite `m0` 5/5, online `tunnel-join`, jar check 9/9 (`docs/VERIFICATION.md`).
The owner ruled ("Yes, exempt them") that `io.netty.incubator.codec.quic` and `link.e4mc.iroh` are not relocated; DESIGN §5,
the gate wording in `docs/MILESTONES.md` and `scripts/jarcheck.ps1` now say so. The owner still has the M0 manual checklist to do
(real Fabric and NeoForge instances). **Next step: M1**, in a new session. The guesses listed below are still unconfirmed.

## M1 — IN PROGRESS (started 2026-11-17, same session as the M0 checklist, at the owner's request)

M0 manual checklist: items 1 and 2 done by the agent in real Prism instances (`DropIn-M0-Fabric`, `DropIn-M0-NeoForge`, both
added to the owner's Prism Launcher); item 3 (a real join in both directions) is still open, it needs two accounts.

Done and committed:

- **Work item 1** `core/crypto`, `core/invite` (`bbea437`): 14 tests, RFC 5869 and RFC 8032 vectors pass.
- **Work item 2** `core/pkarr`: `DnsPacket`, `SignedPacket`, `HttpPkarrClient`, `RendezvousRecord`, `PkarrRendezvous`,
  `FileRendezvous`, `HostClaim`; 21 unit tests against a fake relay, plus the opt-in `RealRelayOnlineTest`
  (`-Pdropin.online=true`), which passed against the real relays on 2026-11-17.

Decisions made in M1 so far (not spelled out in the design; tell the owner):

- Invite base32 is RFC 4648, upper case, no padding, 77 characters in groups of five; decoding ignores case, dashes, spaces.
- HKDF uses an empty salt; the AEAD for the rendezvous payload uses the world id as associated data and a random 12-byte nonce.
- Wire format taken from https://pubky.github.io/pkarr/design/relays.html: `sig(64) ‖ timestamp(8, BE, µs) ‖ DNS`, signature over
  `3:seqi<ts>e1:v<len>:<dns>`. **That page does not document `If-Match`**, which DESIGN §4.3 mentions for the claim; it is not sent.
  A relay's 409 for an older timestamp is surfaced as `StaleRecordException`.
- Live public relays found: `relay.pkarr.org`, `pkarr.pubky.org`, `pkarr.pubky.app` (default list in `HttpPkarrClient`; the config
  entry for it is still to be added in the `mc` module).
- `HostClaim` makes one reading of §4.3 explicit: someone else's fresh `starting` claim (≤ 60 s old) is waited for (≤ 45 s) instead
  of hosting next to it; and if our own claim took > 1.5 s to publish, the claim starts over.
- `core` compiles against Gson (`compileOnly`, 2.11.0); Minecraft ships Gson, so nothing is bundled.

DESIGN §8 items confirmed in the 26.3 sources for M1 (2026-11-17):

- **Item 1** `WorldOpenFlows.openWorld`: `public void openWorld(String levelId, Runnable onCancel)` (`WorldOpenFlows.java:306`). Three
  callers: `WorldSelectionList.WorldListEntry.joinWorld()` (`this.minecraft.createWorldOpenFlows().openWorld(this.summary.getLevelId(), this.list::returnToScreen)`),
  `QuickPlay.java:92`, `TitleScreen.java:234` (demo). Matches the design: one entry point to hook.
- **Item 2** (from M0): `IntegratedServer.publishServer(MinecraftServer.MultiplayerScope scope, boolean allowCommands, int port)`, false when
  already published or on `IOException`.
- **Item 3** `singleplayer_uuid`: read in `PrimaryLevelData` (`input.get("singleplayer_uuid")`, getter `public @Nullable UUID getSinglePlayerUUID()`,
  also on `WorldData`); written by `MinecraftServer.java:595`
  `this.storageSource.saveDataTag(this.worldData, singleplayerProfile == null ? null : singleplayerProfile.id())`. **The design's worry is real:**
  `PlayerList.loadPlayerData(NameAndId nameAndId)` does `if (this.server.isSingleplayerOwner(nameAndId) && lastSingleplayerOwnerUUID != null) return this.playerIo.load(new NameAndId(lastSingleplayerOwnerUUID, "<singleplayer owner>"))`,
  so a new host would load the previous host's player. `IntegratedServer.selectLevelLoadFocusPos()` uses the same UUID for the spawn-chunk focus.
  **Choice: a mixin at the two read sites** (redirect `getSinglePlayerUUID()` to the local player's UUID for co-op worlds), not a `level.dat`
  rewrite: the only public writer is `LevelStorageAccess.renameAndDropPlayer(String)`, which also renames the world.
- **Item 9** (from M0): `ServerStatusPinger.pingServer(ServerData, Runnable, Runnable, EventLoopGroupHolder)`.
- **Item 10** `TitleScreen`: `protected void init()` calls `private int createNormalMenuOptions(int topPos, int spacing)` (spacing 24), which adds
  Singleplayer, Multiplayer and Realms with `this.addRenderableWidget(Button.builder(...).bounds(this.width / 2 - 100, topPos, 200, 20).build())`.
- **Item 11** `LevelStorageSource`: `findLevelCandidates()`, `loadLevelSummaries(LevelCandidates)` → `CompletableFuture<List<LevelSummary>>`,
  `levelExists(String)`, `isNewLevelIdAcceptable(String)`, `getLevelPath(String)`, `getBaseDir()`, `validateAndCreateAccess(String)`, `createAccess(String)`;
  `LevelStorageAccess.makeWorldBackup()` → `long`; `LevelSummary.getLevelId()`, `levelVersion()`, `isDowngrade()`, `requiresManualConversion()`, `isLocked()`.
- **Item 12** `Screen.onFilesDrop(List<Path> files)` (`Screen.java:467`; `PackSelectionScreen` overrides it). A native file dialog is **not confirmed**
  for 26.3: only `lwjgl-tinyfd-3.3.2` jars from older versions are in the Gradle cache. Browse is therefore left out unless it is found on the classpath.
- **Item 15** `CreateWorldScreen`: `private void onCreate()` → `private boolean createNewWorld(LayeredRegistryAccess<RegistryLayer>, LevelDataAndDimensions.WorldDataAndGenSettings, Optional<GameRules>)`,
  which takes the folder from `this.uiState.getTargetFolder()` and calls `WorldOpenFlows.createLevelFromExistingSettings(newWorldAccess.get(), ...)`.
- **Item 18** skins: `ProfileResolver.fetchById(UUID)` → `Optional<GameProfile>`; `Minecraft.playerSkinRenderCache`
  (`PlayerSkinRenderCache.getOrDefault(ResolvableProfile)`, `createLookup(ResolvableProfile)`);
  `PlayerFaceExtractor.extractRenderState(GuiGraphicsExtractor graphics, ResolvableProfile skinProfile, int x, int y, int size)`;
  `SkinManager.get(GameProfile)` → `CompletableFuture<Optional<PlayerSkin>>`. Unknown profiles fall back to the default skin.

None of these contradicts the design.

Not started: work items 3–8 (everything in `mc/`: menu, import, launch flow, `singleplayer_uuid`, owner key file, Players tab),
the §8 source confirmations for them (items 1, 2, 3, 9, 10, 11, 12, 15, 18), the `m1` self-test scenarios and the gate.

### M1 state after the first gate run (2026-11-17)

**M1 DONE (2026-11-17).** Gate passed, see docs/VERIFICATION.md. Work items 1–8 are all written.

`players-tab`: the owner chose "Move check to M2b". B showing A as owner is now gate m2b `owner-known-to-members`; M2b must carry the
owner's uuid and name to members in the signed policy and make the Players tab use it.

**Next: M2** (sync channel, full download, live checkpoints). The owner then wants M2b, and asked (2026-11-17) that any player can
connect, disconnect and take over as host while the world keeps knowing its owner (admin of mods and datapacks). Host handoff itself
is a later milestone in MILESTONES; M2b's `owner-known-to-members` and `owner-rights` cover "still knows the admin when B hosts".
Start M2 by confirming DESIGN §8 items 4–8 in the sources. The M1 manual checklist is still the owner's to run.

## M3 — DONE (2026-11-17), gate passed on `19ea3fc` (see `docs/VERIFICATION.md`)

State: `./gradlew build`, `scripts/jarcheck.ps1` and `scripts/selftest.ps1 -Suite all` (39 of 39) passed in this session.
MILESTONES lists no online smoke for M3. Nothing is pushed.

**Next step: M4** (crash failover, stale-copy warning, status HUD), in its own session. `PEERS` (number 18) is still reserved and unused.

Manual checklist (MILESTONES M3), not done:
- [ ] Three real players: the host quits; time how long the others are out of the world.

Files touched in M3: `core/.../sync/{Successor,Wire,SyncServerSession,SyncClientSession}`, `core/.../pkarr/RendezvousRecord` and
their tests (`SuccessorTest`, `SyncTest`, `PkarrTest`); `mc/.../handoff/{HostHandoff,MemberHandoff,HostChangingScreen}`,
`mc/.../host/HostSync`, `mc/.../coop/{HostSession,CoopLauncher}`, `mc/.../member/SyncClient`, `dropin/mixin/mc/MinecraftDisconnectMixin`,
`dropin.mixins.json`, `en_us.json`; `mc/src/selftest/.../{M3Scenarios,M1Scenarios,M2Scenarios,Scenarios}`; `scripts/selftest.ps1`;
`docs/VERIFICATION.md`; `CLAUDE.md` (suites).


Graceful handoff (MILESTONES M3, DESIGN §4.9 graceful, §4.3).

### M3: what was built

- `core/sync/Successor`: `choose(peers, finalSeq, hostUuid)`: a peer that applied the final checkpoint, longest connected first,
  ties to the lowest UUID; never the host itself.
- `core/sync/Wire`: `HANDOFF = 19 {str successorUuid, str finalEntryJson}`, `PROGRESS = 27 {i32 have, i32 total}`, `PROTO = 3`.
  `SyncServerSession`: `handoff(...)`, `connectedAt()`, `peerPercent()`. `SyncClientSession`: sends `PROGRESS` (at most once per
  percent), checks the handoff entry's MAC and calls `Local.handoff(successorUuid, finalEntry, applied)`.
- `core/pkarr/RendezvousRecord.handoffTo(successorUuid, ts)`: `st:"handoff"`, `next`, no address.
- `mc/handoff/HostHandoff` + `MinecraftDisconnectMixin` (HEAD of `Minecraft.disconnectFromWorld`): the host's quit with members
  connected first runs `HostSync.prepareHandoff()` (checkpoint, wait up to 30 s for acks) behind "Handing the world over to your
  friends…", then quits, or shows "Nobody else has a full copy yet (Sam 62%). Quit anyway?" (cancel returns to the game).
- `mc/host/HostSync.serverStopping`: the true final checkpoint, the wait (30 s; 10 s after "quit anyway" or with the dev switch), then
  `HANDOFF` to every sync peer and the rendezvous record (`handoff` + `next`, else `idle`) through `HostSession.announceLast`.
- `mc/handoff/MemberHandoff`: the successor leaves the session, checks that its manifest root is the final entry's root, and
  `CoopLauncher.hostAfterHandoff` opens the local copy and starts a `HostSession` (new `sess`). Everyone else gets
  `HostChangingScreen` ("Host is changing…", Cancel), which polls the rendezvous once a second until a host other than the old one
  answers a ping, then joins through the normal join gate.
- Self-tests: `M3Scenarios` (`handoff-3`, `handoff-no-full-copy`), suite `m3` in `scripts/selftest.ps1` (three clients: slots a, b, c).

### M3: decisions

Confirmed by the owner on 2026-11-17 (asked before the code was written):
1. `HANDOFF = 19` carries `{text successorUuid, text finalEntryJson}` and is sent only when there is a successor.
2. New member-to-host message `PROGRESS = 27 {i32 have, i32 total}`; the sync protocol number is now 3 (an M2b build and an M3
   build refuse each other's sync connection).
3. "Host is changing…" has a Cancel button and no time limit in M3; the 45 s failover is M4.
4. The development-only switch `dropin.dev.noHandoff`: a host with it quits without handing over. Every m1, m2 and m2b scenario
   sets it (`M1Scenarios.base`), so those scenarios keep their steps and assertions (a plain quit drops the members); the m3
   scenarios set it back to `false`. It is read through `DevSwitches`, so a production jar ignores it.

Made while building, not asked (flow, no wire or file format; tell the owner):
- The quit is in two halves, because the design's order (final checkpoint, wait, then the confirmation) cannot be followed
  literally while "cancel keeps the session alive" holds: the checkpoint and wait before the confirmation happen with the world
  running, and the stopping server takes one more (final) checkpoint and waits again before it sends `HANDOFF`.
- A quit that does not go through `disconnectFromWorld` (closing the window) still hands over at server stop if someone is fully
  synced, but shows no confirmation.
- The successor does not run the claim of DESIGN 4.3 (it was named); it publishes `starting`/`host` like any host session.
- A follower accepts any live host other than the old one, not only the one named in `next`.
- If the named successor finds its copy is not the final checkpoint it does not host; it waits on "Host is changing…" like the others.
- A member's percentage in the confirmation is capped at 99; with no name known the text says "a friend".
- Lang keys `text.dropin_coop.handoff.{preparing,nobody,a_friend,changing,taking_over}`.

Found on the way:
- `Minecraft.disconnect` calls `dropAllTasks()`. The old host closes the game connection right after `HANDOFF`, so a task queued
  with `mc.execute` on a member can be dropped; `MemberHandoff.onClient` queues it again until it has run.
- A field named `dropin` in `SyncClient` shadows the `dropin.` package in fully qualified names (again).

26.3 signatures read for M3 (NeoForm `vanilla-26.3-1-sources.jar`; DESIGN §8 has no handoff item of its own, items 1 and 2
were confirmed in M1; none of this contradicts the design):
- The host's quit: `PauseScreen.createPauseMenu()` (private, line 101) builds the disconnect button with
  `CommonComponents.disconnectButtonLabel(this.minecraft.isLocalServer())` and the action
  `this.minecraft.getReportingContext().draftReportHandled(this.minecraft, this, () -> this.minecraft.disconnectFromWorld(ClientLevel.DEFAULT_QUIT_MESSAGE), true)`.
- `Minecraft.java:2093` `public void disconnectFromWorld(Component message)`: `level.disconnect(message)`, then
  `disconnectWithSavingScreen()` for a local server (else `disconnectWithProgressScreen()`), then the title screen.
- `Minecraft.java:2132` `public void disconnect(Screen screen, boolean keepResourcePacks, boolean stopSound)`: closes the
  `ClientPacketListener`, sets `singleplayerServer = null`, `level = null`, and for a local server calls `server.halt(false)` and
  renders frames until `server.isShutdown()`, then `setScreenAndShow(screen)`.
- `IntegratedServer.java:399` `public void halt(boolean wait)`: on the server thread removes every player whose UUID is not the
  host's (`getPlayerList().remove(player)`, which saves them), then `super.halt(wait)`. So the members' player files are written
  before `stopServer` runs.
- `IntegratedServer.java:393` `public void stopServer()` = `teardownPublishedState(); super.stopServer();`
  `MinecraftServer.java:622` `protected void stopServer()`: `getConnection().stop()` (this is where the members' game
  connections are closed), `playerList.saveAll()`, `playerList.removeAll()`, then the levels are saved and closed.
- A member losing the host: `ClientCommonPacketListenerImpl.java:365` `public void onDisconnect(DisconnectionDetails details)`
  calls `this.minecraft.disconnect(this.createDisconnectScreen(details), this.isTransferring)`;
  `protected Screen createDisconnectScreen(DisconnectionDetails details)` builds a `DisconnectedScreen`.

## M2b — DONE (2026-11-17), gate passed on `f277e1c` (see `docs/VERIFICATION.md`)

State: `./gradlew build`, `scripts/jarcheck.ps1`, `scripts/selftest.ps1 -Suite all` (37 of 37) and the online smoke
(`-Suite m2b -Online`, FerriteCore 9.0.0 downloaded from Modrinth) all passed in this session. Nothing is pushed.

**Next step: M3** (not started; one milestone per session). The fifteen protocol and file-format choices listed below were made
without asking, against the brief's rule; the owner confirmed them on 2026-11-17.

Open items carried forward (details under "Not verified" in `docs/VERIFICATION.md`):
- Nothing reads `pv`/`mh` from the rendezvous record yet; a policy change is found when a join asks the host.
- A connected *member* being sent away by a newer policy is coded but has no scenario (needs a third client, or an owner who can
  change the list without restarting).
- The helper has only run from Gradle-started dev clients, never under a real launcher or with the production jar.
- The manual checklist of M2b (below) is for a person with a real modpack and a friend.

Manual checklist (MILESTONES M2b), not done:
- [ ] A real modpack of 50+ mods on the owner's PC, one loader: a friend with an empty `mods/` folder joins after one
      approve-and-restart, in the launcher they normally use.
- [ ] The owner adds a mod and removes one; the friend is kept out, updates, and gets back in.
- [ ] The title-screen button and the Co-op Worlds screen still work inside that modpack; note any mod that hides or breaks them.
- [ ] The friend's own mods are all in `mods/.dropin-disabled/`.

Files touched in M2b: `core/.../policy/Policy`, `core/.../mods/*`, `core/.../sync/{Wire,SyncServerSession,SyncClientSession,PolicyClientSession}`,
`core/.../pkarr/RendezvousRecord`, `core/.../world/CoopWorldStore` and their tests; `mc/.../policy/*`, `mc/.../mods/*`,
`mc/.../menu/{ModConsentScreen,PolicyUpdateScreen,ModsScreen,PlayersScreen,CoopWorldsScreen}`, `mc/.../host/HostSync`,
`mc/.../member/SyncClient`, `mc/.../coop/{CoopLauncher,HostSession}`, the two new mixins, `dropin.mixins.json`, `en_us.json`;
`mc/src/selftest/.../{M2bScenarios,M2Scenarios,Scenarios}`; `build-logic/.../multiloader-loader.gradle` (test mods, watchdog
property); `scripts/selftest.ps1`; `docs/VERIFICATION.md`; `CLAUDE.md` (commands).

Found on the way (one failure, fixed): the mod installer asked the host for a file before its connection had finished the
handshake, and such a request is dropped silently. It now waits for the host's policy answer first.

DESIGN §8 items confirmed for M2b (none contradicts the design):
- Item 16, Fabric (loader 0.20.1, `DirectoryModCandidateFinder`, read at tag 0.20.1 on GitHub): `findCandidates` walks the mods
  folder with `Files.walkFileTree(path, EnumSet.of(FileVisitOption.FOLLOW_LINKS), 1, ...)`, depth 1, and `isValidFile` takes only regular,
  non-hidden files whose name ends in `.jar` and does not start with `.`. A jar under `mods/.dropin-disabled/<ts>/` is not loaded.
  API: `FabricLoader.getInstance().getGameDir()`, `getAllMods()` → `ModContainer.getMetadata().getId()/getVersion()`, `getOrigin().getPaths()`.
- Item 16, NeoForge (FML `loader-12.0.12.jar`, `javap -c` of `net.neoforged.fml.loading.moddiscovery.locators.ModsFolderLocator`):
  `findCandidates(ILaunchContext, IDiscoveryPipeline)` uses `Files.list(modFolder)` (not recursive), a `.jar` suffix filter, sorted by lower-case
  name; the folder is `FMLPaths.MODSDIR.get()`. Loaded mods: `ModList.get().getMods()` → `IModInfo.getModId()/getVersion()`.
  DropIn does not call either loader API: the mods folder is `<game dir>/mods` and mod id/version are read from each jar's
  `fabric.mod.json` / `META-INF/neoforge.mods.toml`, so `core/mods` stays loader-free.
  **Proven by the spike** (`swap-spike.fabric`, `swap-spike.neoforge`): a jar the running game had loaded from `mods/` was moved to
  `mods/.dropin-disabled/<ts>/` by the helper after the game exited, a new jar was installed, and the next start loaded the new set only.
- Item 17: `PlayerList.java:590` `public boolean isOp(NameAndId nameAndId)` = `ops.contains(...)` or
  `server.isSingleplayerOwner(nameAndId) ? server.getWorldData().isAllowCommands() : false`. `IntegratedServer.java:443`
  `public boolean isSingleplayerOwner(NameAndId nameAndId)` compares the name with `getSingleplayerProfile().name()`.
  `IntegratedServer.java:317` `public LevelBasedPermissionSet getProfilePermissions(NameAndId nameAndId)`: the singleplayer owner gets
  `LevelBasedPermissionSet.OWNER` if `isOp`, everyone else `getCustomPermissionLevel()` (`GAMEMASTER` when the world allows commands and
  `guestCommandAccess` is on, else `ALL`), falling back to `MinecraftServer.getProfilePermissions` (`MinecraftServer.java:1802`).
  So operator rights are decided in `IntegratedServer.getProfilePermissions`; that is where they follow the world's owner.
- Item 19: the enabled list is in `level.dat` (`PrimaryLevelData.java:149` `tag.store(WorldDataConfiguration.MAP_CODEC, settings.dataConfiguration())`,
  field `DataPacks` = `DataPackConfig{Enabled, Disabled}`), read without a server by
  `LevelStorageSource.readDataConfig(Dynamic<?> levelData)` (`LevelStorageSource.java:134`); the packs are the folders/zips under
  `LevelResource.DATAPACK_DIR` = `"datapacks"` (`ServerPacksSource.createPackRepository(LevelStorageAccess)`, line 79), applied in
  `WorldOpenFlows.loadWorldStem` through `WorldLoader.PackConfig`. Both can be read before the integrated server boots.
- Item 20 (docs.modrinth.com, read 2026-11-17): `POST https://api.modrinth.com/v2/version_files`, JSON body
  `{"hashes": ["<hash>", ...], "algorithm": "sha1" | "sha512"}`; 200 answers a map hash → version object (`id`, `project_id`,
  `version_number`, `loaders`, `game_versions`, `files[]` with `hashes{sha512, sha1}`, `url`, `filename`, `primary`, `size`); unknown hashes
  are simply absent. A uniquely identifying `User-Agent` is required. Rate limit 300 requests/minute per IP
  (`X-Ratelimit-Limit/-Remaining/-Reset`).

### M2b: what was built

Commits on `dropin`, local only: `b2dfb27` (swap-helper spike), `3b0264b` (core), `f5ab219` (mc side), `f277e1c` (scenarios, script).

- `core/policy/Policy`: the owner-signed record, canonical bytes, `sign`, `rejection(ownerFingerprint)`, `replaces` (version wins, then timestamp).
- `core/mods`: `ModManifest` (+ `Limits`, `safeName`), `ModScan`, `ModDiff`, `ModStore` (temp file, hash check, then atomic move),
  `ModrinthClient` (hash lookup, download), `SwapPlan`, `SwapHelper`, `HelperLauncher`.
- `core/sync`: messages `POLICY`, `POLICY_REQ`, `MEMBERS`, `MOD_GET`, `MOD_DATA`; `PolicyClientSession` (the short connection a member
  makes before joining). Mod bytes are only served where records may go (`bulkAllowed`), so they obey the path policy.
- `core/pkarr/RendezvousRecord`: `pv` (policy version) and `mh` (mod manifest hash), written only when `pv > 0`.
- `core/world/CoopWorldStore`: `membersJson`, `parseMembers` (roles from peers are ignored), `mergeMembers`, `learnOwnerKey`.
- `mc/policy`: `WorldPolicy` (stored policy, keep list, datapack reading, signing), `PolicyActions` (owner's changes), `HostGate`
  (checks before the integrated server boots), `DevHooks` (faults for the self-tests, development only).
- `mc/mods`: `PolicyLink`, `JoinGate` (policy and mod check before every join), `ModInstall` (download, verify, plan, start the helper).
- Screens: `ModConsentScreen`, `PolicyUpdateScreen`, `ModsScreen` (Mods tab, "keep" marks), owner controls on `PlayersScreen`
  (members' commands on/off, ban/unban), a "Mods" button on the Co-op Worlds screen.
- Mixins: `IntegratedServerPermissionsMixin` (`getProfilePermissions`: owner → `OWNER`; others `GAMEMASTER` or `ALL` by
  `membersMayUseCommands`), `PlayerListBanMixin` (`canPlayerLogin` refuses banned UUIDs).
- `HostSync`: holds the policy, serves it and the mod files, adopts a newer one mid-session (checkpoint, send to members, kick banned
  players, end its own session if this PC's mods are behind). `SyncClient`: stores a newer policy and leaves if its mods no longer match.
- Self-tests: `M2bScenarios` (suite `m2b`), relaunch lists and `Mods` per slot in `scripts/selftest.ps1`, the game's watchdog follows a
  scenario's `TimeoutSec` (`-Pdropin.selftestTimeoutSec`).

### M2b: decisions made where the design gives no detail — CONFIRMED BY THE OWNER (2026-11-17, "They stand")

The brief says to ask instead of inventing protocol or file-format details. These were chosen without asking during M2b; the owner
confirmed all fifteen after the gate. They are now fixed parts of the protocol and file formats:

1. Wire numbers: `POLICY=22 {policyJson, manifestJson}`, `POLICY_REQ=23 {i64 myVersion}`, `MEMBERS=24 {json}`, `MOD_GET=25 {sha512}`,
   `MOD_DATA=26 {sha512, u8 flags, bytes}` with flags `LAST=1, ABSENT=2, REFUSED=4`, 256 KB pieces. Sync protocol number is now 2.
2. Policy canonical bytes: text lines starting `dropin-policy 1`, fields in a fixed order. Policy JSON carries
   `datapackHashes: {files: {path: sha256}, enabled: [...]}`; "enabled" is only the `file/` entries of `level.dat`.
3. Files: `<world>/dropin/policy.json` and `<world>/dropin/modmanifest.json`. Manifest canonical bytes: `dropin-mods 1` plus
   tab-separated lines; `modManifestHash` is SHA-256 hex of them.
4. Limits (config keys in `config/dropin/coop.json`): `modMaxFileMB` 512, `modMaxTotalMB` 8192, `modMaxFiles` 1000.
5. Keep list: `config/dropin/keepmods.json` = `{"keep": ["file.jar", ...]}`. Mod store: `config/dropin/modstore/<sha512>.jar`.
6. Rendezvous fields `pv` and `mh` (see above).
7. The loader is enforced only when the mod list is not empty (a vanilla-only world can be joined from either loader).
8. The owner's first policy (version 1) is signed without asking at the first open; a later difference shows
   "Update this world's mod list?".
9. `membersMayUseCommands` starts as **false**; in self-tests it starts as true because the scenarios drive the game with commands.
10. A member's role comes from the policy's `ownerUuid`, never from what a peer says.
11. If the policy request to a host fails (network), the join goes on with the policy stored here; if the host's policy is
    invalid (wrong key, bad signature), the join is refused.
12. The first-join policy probe creates the save folder (marked as an unfinished download) to store the policy in.
13. Modrinth is asked only in a normal game or with `dropin.dev.online`; offline self-tests never contact it. User-Agent `dropin-coop/<version>`.
14. After "Download and restart" the game closes itself 60 ticks after the helper started. It does not restart the game.
15. A host whose own mods are behind a newer policy ends its session after a checkpoint and shows the consent screen. A member in
    that position disconnects itself (honest-client enforcement; a modified client is not stopped by this).

## M2 — DONE (2026-11-17), gate passed on `c3f94a3` (see `docs/VERIFICATION.md`)

**Next step: M2b** (owner policy and mod sync), in its own session. Start with the swap-helper spike (MILESTONES M2b step 1) and
confirm DESIGN §8 items 16, 17, 19, 20. The M2 manual checklist (two PCs over the internet) is the owner's to run.

What M2 built:
- `core/manifest` (`RecordKey`, `Manifest`), `core/ledger` (`LedgerEntry`, `Ledger`, `Deltas`), `core/sync` (`Wire`, `SecureChannel`,
  `SyncServerSession`, `SyncClientSession`, `SyncState`, `Transport`, `PathInfo`) with unit tests.
- `mc/net`: `ProtocolSniffer` (wraps the captured child handler through the new tunnel hook `E4mcClient.childHandlerWrapper`, the only
  `tunnel/` change: one field and helper in `E4mcClient`, one line in `ServerConnectionListenerMixin`), `SyncPipe`, `SyncConnector`, `PathPolicy`.
- `mc/host`: `ChunkStores` + `IOWorkerMixin` (dirty tracking), `ChunkBytes`, `HostSync` (checkpoints, serving), `MinecraftServerStopMixin`.
- `mc/member`: `SyncClient`, `RecordApplier`. Wiring in `DropIn.init`, `HostSession`, `CoopLauncher`, `CoopWorlds`, `CoopWorldsScreen`, lang.
- Self-tests: `M2Scenarios`, suite `m2` and kill-and-relaunch (`Relaunch`) in `scripts/selftest.ps1`. The sniffer was reliable; the
  second-session fallback was not needed.

Decisions the design did not spell out (for the owner to confirm or change):
- Chunk bytes are hashed as binary NBT with compound keys sorted (`CompoundTag` order differs between machines).
- The root hash covers keys as well as hashes. The manifest is one file, `dropin/manifest/current.tsv`; `deltas/<seq>.bin` is text.
- `state.json` also holds `have` and `total` (for the percentage). A copy is "unfinished" iff `state.json` says `complete: false`; a whole
  world brought over by hand counts as complete while it is being updated, so it can still be hosted if the host leaves mid-update
  (it is then a mix of two checkpoints until the next sync).
- An unfinished download cannot be opened or hosted: Play joins a live host or shows "Nobody is online and your copy is N% downloaded".
- A first join creates the save folder named after the world, with the marker, before any data arrives.
- A `CHECKPOINT` lists changed keys only on a bulk-allowed path and up to 2,000 keys; otherwise the member runs a diff.
- The host waits up to 10 s at quit for members to confirm the last checkpoint (M3 raises this for handoff). No checkpoint on pause.
- Leftover dirty keys at server stop go to `dropin/dirty.txt` and are folded into the next host session's first checkpoint.
- Rendezvous `head`/`seq` are not published yet; `PEERS`, `HANDOFF`, `BRANCH_PUSH` message numbers are reserved, not used.
- `config/dropin/coop.json` keys: `bulkSyncOverRelay` (false), `relayRateKBps` (128), `checkpointSeconds` (60, minimum 5).
- Development switches: `dropin.dev.forcePath=relayed|direct`, `dropin.dev.syncDelayMs`, `dropin.dev.checkpointSeconds`.
- LAN counts as direct when the connection is a plain TCP socket channel.

Open points found:
- A periodic checkpoint uses `saveEverything(true, false, false)`, which skips chunks saved in the last 10 s (vanilla cooldown); the quit
  checkpoint flushes everything.
- Online runs end with the "Client shutdown from post-main" watchdog report in B's log (also in M1's `drop-in.online`): slow exit after
  a Dialtone connection. Not investigated.
- The iroh `debugInfo` line was never logged in a real run; "direct" online is inferred from bulk records flowing.

M2 source confirmation (2026-11-17), finished:
- Item 4 confirmed: `IOWorker.store(ChunkPos pos, CompoundTag value)` and `store(ChunkPos, Supplier<CompoundTag>)` (the first calls the
  second: hook the Supplier overload); `loadAsync(ChunkPos)` → `CompletableFuture<Optional<CompoundTag>>`; `storageInfo()` returns
  `RegionStorageInfo(String level, ResourceKey<Level> dimension, String type)` with type `"chunk"` (ChunkMap:169), `"poi"` (ChunkMap:198),
  `"entities"` (ServerLevel:249). So `(dimension, kind)` comes from `storageInfo()`.
- Item 5 confirmed: `public RegionFileStorage(RegionStorageInfo info, Path folder, boolean sync)` with `read(ChunkPos)`,
  `write(ChunkPos, @Nullable CompoundTag)`, `flush()`, `close()`; `public RegionFile(RegionStorageInfo, Path path, Path externalFileDir, boolean sync)`.
  Neither needs a server.
  Also: `protected IOWorker(RegionStorageInfo info, Path dir, boolean sync)`, built only in `SimpleRegionStorage.java:29` and
  `RecreatingSimpleRegionStorage.java:28`; `store` and `loadAsync` both queue with `Priority.FOREGROUND`, and `loadAsync` returns the
  pending write's `copyData()` before it falls back to `storage.read(pos)`, so a read after `store` returned always sees that write.
- Item 6 confirmed: `ChunkMap.java:170` `levelStorage.getDimensionPath(level.dimension()).resolve("region")`; `ChunkMap.java:198-199`
  `new RegionStorageInfo(levelStorage.getLevelId(), level.dimension(), "poi"), storageFolder.resolve("poi")`; `ServerLevel.java:249-250`
  `"entities"` at `levelStorage.getDimensionPath(dimension).resolve("entities")`. `LevelStorageAccess.getDimensionPath(ResourceKey<Level> name)`
  returns `DimensionType.getStorageFolder(name, this.levelDirectory.path())`, and
  `DimensionType.getStorageFolder(ResourceKey<Level> name, Path baseFolder)` is `name.identifier().resolveAgainst(baseFolder.resolve("dimensions"))`.
  So every dimension, the overworld included, is `dimensions/<namespace>/<path>/{region,entities,poi}`; per-dimension `data` is beside them
  (`ServerChunkCache.java:92`). The record kind is taken from the folder name (the `RegionStorageInfo` type for region files is `"chunk"`).
- Item 7 confirmed: `ServerConnectionListener.startTcpServerListener(@Nullable InetAddress address, int port)` passes
  `new ChannelInitializer<Channel>() { protected void initChannel(Channel channel) { ... } }` to `ServerBootstrap.childHandler`. It only
  uses `pipeline.addLast` (`"timeout"` `ReadTimeoutHandler(30)`, `"legacy_query"`, `Connection.configureSerialization(pipeline, PacketFlow.SERVERBOUND, false, null)`,
  `connection.configurePacketHandler(pipeline)`, `connection.setListenerForServerboundHandshake(...)`), so it works when it is added behind
  the sniffer after the first bytes. `Connection.channelActive(ctx)` only calls super and stores `ctx.channel()` / `remoteAddress()`, so
  the late `fireChannelActive` is harmless. The tunnel hands the same captured handler to `QuiclimeSession` (`.streamHandler(handler)`
  line 270 for relay streams, `.childHandler(handler)` line 361 for `DialtoneServerChannel`), so wrapping it once in
  `ServerConnectionListenerMixin.interceptHandler` covers LAN, relay and Dialtone.
- Item 8 confirmed: `e4mc$connInfo()` returns `DialtoneChannel.debugInfo()` = iroh-java `Connection.debugInfo()`, else the channel's class
  name. Upstream `vgskye/iroh-java` branch `meower`, `rust/src/lib.rs:848-915`: one line per path,
  `"path {} active {} rtt {} local {local_addr} remote {remote_addr}\n"`, an address being `ip v4 priv|lloc|loop|glob`, `ip v6 priv|lloc|glob`,
  `ip unk unk`, `relay <url>`, `custom` or `unk`. Direct = the `active true` line whose remote starts with `ip ` (`core/sync/PathInfo`).
  Read at the branch head; the jar this build uses is 0.1.2, so the format is **unconfirmed against that exact version** until the online
  smoke shows a real line.
- None of items 4–8 contradicts the design.
- Other signatures used: `MinecraftServer.saveEverything(boolean silent, boolean flush, boolean force)`; `protected void stopServer()`
  (`IntegratedServer` overrides it as `public` and calls super); `getAverageTickTimeNanos()`; `BlockableEventLoop.submit(Runnable)`;
  `NbtIo.read(DataInput, NbtAccounter)`, `NbtAccounter.unlimitedHeap()`; `record ChunkPos(int x, int z)`;
  `ResourceKey.create(Registries.DIMENSION, Identifier.parse(...))`; `ServerNameResolver.DEFAULT.resolveAddress(ServerAddress)`;
  `ChatComponent.addClientSystemMessage(Component)`; `AlertScreen(Runnable, Component, Component)`.
- Found in M1: upstream `DialtoneAmbientSession.start()` is not thread-safe. `SyncClient` must not start it concurrently with a ping or a game connect.

Files added since the core half:
- `core/world/ImportCheck`, `WorldArchive` (+ tests); `CoopWorldStore.exportOwnerKey`.
- `mc/coop/`: `CoopWorlds` (store, `isCoopServer`, `rendezvous`, `coop.json`: `pkarrRelays`, `titleButton`), `StatusPing`, `CoopLauncher`, `HostSession`.
- `mc/menu/`: `CoopActions` (all menu logic, also used by the self-tests), `CoopStatus`, `CoopWorldsScreen`, `ImportScreen`, `InviteScreen`, `JoinInviteScreen`, `PlayersScreen`.
- `dropin/mixin/mc/`: `WorldOpenFlowsMixin`, `PlayerListOwnDataMixin`, `IntegratedServerFocusMixin`, `IntegratedServerNewCoopMixin`, `TitleScreenMixin`, `SelectWorldScreenMixin`, `PauseScreenMixin`, `WorldListEntryMixin`.
- `assets/dropin_coop/lang/en_us.json` (own namespace, so `tunnel/` resources stay untouched).
- `mc/src/selftest/.../M1Scenarios.java`; suite `m1` and online `drop-in.online` in `scripts/selftest.ps1` (which now also wipes `backups` and `config/dropin` per slot).

Decisions made while building (tell the owner; none changes a file format in DESIGN):
- §4.8 is a mixin at the two read sites of `singleplayer_uuid` (`PlayerList.loadPlayerData`, `IntegratedServer.selectLevelLoadFocusPos`), not a `level.dat` rewrite: no file of the world is touched and Remove needs no undo.
- The world list is rows of buttons with paging, not the vanilla list widget (less 26.x API surface).
- Title button: right of Singleplayer, shrinks to a 20px "Co" button with a tooltip when the window is too narrow.
- "Make co-op" imports in place without a backup (the world is open) and starts hosting at once.
- "New" sets a flag; `IntegratedServer.initServer` HEAD registers the world before its level loads.
- Export owner key writes `<game dir>/dropin-owner-key-<8 chars>.key` (no native file dialog; Browse is likewise left out).
- A dropped folder/zip that is a copy of a world this PC has the invite for is listed as is ("copy attached").
- A joined world is named "Co-op world <6 chars>": the invite carries no name.
- Host publishes `starting` (not `host`) until the e4mc domain arrives, for at most 30 s, so a remote friend waits instead of starting a second session. With the tunnel disabled it publishes `host` at once.
- `dropin.dev.online` (dev only) drops the LAN hint so the online smoke must use the relay.
- LAN is opened with commands on only in self-tests.
- `StatusPing.answers` is synchronized: upstream's `DialtoneAmbientSession.start()` is not thread-safe. A vanilla connect racing our first ping could still hit it; a guard there would be a `tunnel/` change outside the named hooks, so it was not made.

More 26.3 signatures used (all read in the sources):
`TitleScreen.createNormalMenuOptions(int topPos, int spacing)` (private, returns int); `SelectWorldScreen.init()` / `repositionElements()`;
`PauseScreen.init()`, field `private final boolean showPauseMenu`; `WorldSelectionList.WorldListEntry.<init>` calls `summary.getLevelName()`;
`IntegratedServer.initServer()`; `Screen.extractRenderState(GuiGraphicsExtractor, int, int, float)`, `onFilesDrop(List<Path>)`, `rebuildWidgets()`;
`GuiGraphicsExtractor.text/centeredText(Font, Component, int, int, int)`; `Checkbox.builder(Component, Font).pos().selected().onValueChange()`;
`LevelStorageSource.loadLevelSummaries(LevelCandidates)` (background executor), `LevelCandidates(List<LevelDirectory>)`, `LevelDirectory(Path)`, `getBackupPath()`;
`LevelSummary.levelVersion().minecraftVersion().version()`, `isLocked()`; `SharedConstants.getCurrentVersion().dataVersion().version()`;
`Minecraft.disconnectFromWorld(Component)`, `gameDirectory`, `keyboardHandler.setClipboard(String)`; `Button.onPress(InputWithModifiers)`, `KeyEvent(int, int, int)`;
`AlertScreen(Runnable, Component, Component)`, `ConfirmScreen(BooleanConsumer, Component, Component)`; `CreateWorldScreen.openFresh(Minecraft, Runnable)`.
Vanilla opens Create World by itself when the Singleplayer list is empty (found by the `menu` self-test).

### Design change after M0 (2026-11-17, docs only, no code)

The owner asked for: world owner as admin of mods and datapacks, automatic mod download for members, a mod list and a player list
with skins per world. Ruling on mod sync: **"Own sync, MIT"** (no AutoModpack code; it is LGPL-3.0). Written into DESIGN §1, §2
(limits 5–7 new; the old limit 5 is now 8), §4.1 (invite carries the owner-key fingerprint), §4.2, §4.4, new §4.13–4.15, §6, §7,
§8 items 16–20. MILESTONES: M1 gained work items 7–8 and gates `owner-invite`, `players-tab`; new milestone **M2b** after M2.
The owner approved these sections on 2026-11-17 ("Yes, looks right"). Unproven and flagged in the text: the
swap-helper mechanism (M2b step 1 is a spike). **Next step is still M1.**

### History: state before the ruling

State at `b5c639a` (2026-11-16), details in `docs/VERIFICATION.md`:

- Work list steps 1–8 done and committed locally (`115d599`, `e9948e1`, `66989d9`, `ebb37d2`, `b5c639a`). Nothing pushed.
- Gate: build PASS, core tests PASS (10), suite `m0` PASS (5/5), online smoke `tunnel-join` PASS, jar check **FAIL** on
  "bundled libraries are relocated" for `io.netty.incubator.codec.quic` and `link.e4mc.iroh` (see the design conflict in the log below;
  now confirmed against the cached native DLLs, which contain those class names).
- **Next step (start of next session): get the owner's ruling.** Options: (a) amend DESIGN §5 and the gate to exempt the two JNI-bound
  libraries, then change `scripts/jarcheck.ps1` to expect them at their original names and re-run only the jar check; (b) anything else
  the owner decides. Do not mark M0 DONE and do not start M1 before that.
- Open guesses for the owner to confirm: copyright name `jyoung2000`, version `0.1.0`, `/e4mc` command and upstream class names kept,
  icon and README still upstream's, native cache folder is still upstream's (`%LOCALAPPDATA%\e4mc\e4mc\cache`, set inside `tunnel/`).
- Deviations to know about: preflight `java -version` is 17 on the bare PATH (JDK 25 used through `JAVA_HOME`); the "build as is"
  step needed placeholder publishing tokens.
- Files touched: everything under `build-logic/`, `core/`, `tunnel/` (moved from `common/`), `mc/`, `fabric/`, `neoforge/`, `scripts/`;
  root `build.gradle`, `settings.gradle`, `gradle.properties`, `gradle/wrapper`, `.gitignore`, `LICENSE`, `CLAUDE.md`,
  `docs/VERIFICATION.md`; `forge/` and `PoisonPill.java` deleted.

### DESIGN §8 items confirmed in the 26.3 sources (NeoForm `vanilla-26.3-1-sources.jar`)

- **Item 13 (where the integrated server turns authentication on).** `net.minecraft.client.server.IntegratedServer`:
  `protected boolean initServer()` calls `this.setUsesAuthentication(true);` as its second statement, before `this.initializeKeyPair(); this.loadLevel();`.
  The flag lives on `MinecraftServer`: `public boolean usesAuthentication()` / `public void setUsesAuthentication(boolean onlineMode)`.
  It is read at login in `ServerLoginPacketListenerImpl.handleHello`: `if (this.server.usesAuthentication() && !this.connection.isMemoryConnection())`.
  Matches the design (no contradiction).
- **Item 14 (create a world from code with a fixed seed and preset).** `net.minecraft.client.gui.screens.worldselection.WorldOpenFlows`:
  `public void createFreshLevel(String levelId, LevelSettings levelSettings, WorldOptions options, Function<HolderLookup.Provider, WorldDimensions> dimensionsProvider, Screen parentScreen)`.
  `public record LevelSettings(String levelName, GameType gameType, LevelSettings.DifficultySettings difficultySettings, boolean allowCommands, WorldDataConfiguration dataConfiguration)`,
  `public record DifficultySettings(Difficulty difficulty, boolean hardcore, boolean locked)`,
  `public WorldOptions(long seed, boolean generateStructures, boolean generateBonusChest)`,
  presets: `WorldPresets.FLAT` (`ResourceKey<WorldPreset>`), `WorldPreset.createWorldDimensions()`, `WorldPresets.createNormalWorldDimensions(HolderLookup.Provider)`.
  Vanilla callers: `TitleScreen.java:238`, `SelectWorldScreen.java:134`. Matches the design.
- Seen on the way (not an M0 item, relevant to §8 item 2 in M1): `IntegratedServer.publishServer(MinecraftServer.MultiplayerScope scope, boolean allowCommands, int port)` and
  `publishServer(MultiplayerScope scope, int port)`; both return `false` when already published or when `startTcpServerListener` throws `IOException`. `MultiplayerScope` is `OFF`, `LAN`.

### Log

- Step 1 (build as is): `./gradlew build` on `b874fe1` FAILED at configuration: `Could not get unknown property 'curseforgeApiToken' for project ':fabric'`
  (upstream's publishing block needs tokens that only exist on upstream's machine). Re-run with `-PcurseforgeApiToken=none -PmodrinthApiToken=none`
  and no repo change: `BUILD SUCCESSFUL in 5m 53s`. So the baseline code is healthy; the publishing block is removed in step 6 anyway.
  Logs: `build-logs/m0-step1-build-as-is.log`, `build-logs/m0-step1-build-as-is-2.log`.
- Step 2 route decision: **MultiLoader-Template 26.3** (Fabric Loom 1.18.1 + ModDevGradle 2.0.147, Gradle 9.7.1), not Architectury Loom.
  Why: the Architectury pieces the current build relies on (`@ExpectPlatform`, `transformProduction*`, `remapJar`, the intermediary→named remap for the 26.x Fabric jar)
  all have to go for a single non-remapped jar with runtime loader detection, so either route rewrites every build file; the template is a
  known-good 26.3 no-remap setup. Versions used (newest on the mavens today): Fabric Loader 0.20.1, Fabric API 0.166.2+26.3, NeoForge 26.3.0.103, NeoForm 26.3-1.
- **Design conflict found (needs the owner's ruling): relocation of bundled libraries.** DESIGN §5 and the gate's jar check say all four
  bundled libraries are shaded *and relocated*. Two of them cannot be: `iroh-java` (`link.e4mc.iroh.Native`, 27 `native` methods) and
  the netty-quic build (`io.netty.incubator.codec.quic.Quiche`, 79 `native` methods) bind prebuilt JNI libraries, downloaded at runtime
  from `natives.e4mc.link`, to those exact class names. Relocating the Java side breaks the binding, and CLAUDE.md forbids rebuilding
  `iroh-java`. Upstream itself only relocates `dev.dirs`. What the jar does now: `dev.dirs` → `dropin.shadow.dirs`,
  `folk.sisby.kaleido` → `dropin.shadow.kaleido`; `io.netty.incubator.codec.quic` and `link.e4mc.iroh` shaded at their original names.
  Consequence: a clash is only possible with a mod that ships the same two packages, i.e. e4mc itself, which is declared incompatible.
- Layout (DESIGN §6): Gradle modules `core` (plain Java + JUnit), `tunnel` (upstream code, package `dropin.tunnel`, NeoForm),
  `mc` (package `dropin.mc`, NeoForm, extra dev-only source set `selftest`), `fabric`, `neoforge`. The loader modules compile the sources
  of `core`, `tunnel` and `mc` (template mechanism), so dev runs need no special classpath wiring. Root task `modJar` = Fabric module's
  classes/resources + what only NeoForge has + shaded libraries, minus `dropin/mc/selftest/**`.
- One mixin config `dropin.mixins.json` (in `mc/src/main/resources`), package `dropin.mixin`: `tunnel.*` (upstream mixins, moved from
  `link.e4mc.mixin`) and `mc.dev.*` (dev-only; `DropInMixinPlugin.shouldApplyMixin` returns false for them outside a dev environment).
- Kept upstream names where the milestone did not ask for a rename: classes `E4mcClient`, `QuiclimeSession`…, the `/e4mc` command,
  `e4mc$` mixin member prefixes, thread names. Renamed: mod id, packages, config (`config/dropin/dropin.toml`), lang keys (`text.dropin.*`,
  assets namespace `dropin`), mixin config, icon file name (art is still upstream's).
- Owner's copyright line uses the repo's `git config user.name` (`jyoung2000`); version set to `0.1.0`. Both are guesses to confirm.
- Upstream source needed only 6 compile fixes for 26.3: `E4mcClient` (`src.hasPermission(4)` → `Commands.hasPermission(Commands.LEVEL_OWNERS).test(src)`),
  `Mirror` (`ClickEvent`/`HoverEvent` are interfaces with records `RunCommand`, `CopyToClipboard`, `ShowText`; chat is `Minecraft.gui.hud.getChat().addClientSystemMessage`),
  and the Fabric entry point (command API v1 fallback removed).

## After M3: performance test and online handoff (2026-11-17)

Asked by the owner in chat ("make it seamless and performance test"). Numbers and runs: docs/VERIFICATION.md.

- `HostSync.Perf` / `takePerf()`: per-checkpoint cost (server thread held by the save; work off it). The checkpoint log line now shows `save N ms`.
- `PerfScenarios` + `-Suite perf` (in `$measureSuites`: runs by name only, never by `all`).
- `handoff-3.online` in the online suites (`-Suite m3 -Online`). `handoff-3`: B takes its own LAN port before taking over; C joins after B has its copy (`joinB(..., go)`).
- `HostSession`: an announce refused as stale (`PkarrClient.StaleRecordException`) is tried again after 2 s, at most 15 times, then every 60 s. Not from the design (DESIGN 4.3 gives 60 s for relays that are down); told the owner.
- Signatures used (26.3): `MinecraftServer.getTickCount()` (1413), `getTickTimesNanos()` (1798), `saveEverything(boolean silent, boolean flush, boolean force)` (605), `ServerChunkCache.hasChunk(int x, int z)` (256), `CommandSourceStack.withSuppressedOutput()` (242), `WorldPresets.NORMAL`.
- Left alone: `HttpPkarrClient.put` and `get` wait for every relay, so one slow relay slows each announce and each lookup. Returning early would change behaviour `PkarrTest` asserts; needs the owner's word.

## M3b: save points (DESIGN 4.16), in progress

Decided by the owner on 2026-11-17: owner only; smallest storage; ten per world, the eleventh replaces the oldest; export, import and "make single-player world"; player data included; commands `/dropin savepoint create|list|restore <name>` plus menu buttons; folder buttons Backups, Datapacks and (owner only) Mods; members rejoin by themselves after a restore (HANDOFF naming the host itself).
Mine, told to the owner: storage layout, `.dropinsave` file, automatic `before-restore` save point, import only from the same world, save points only on the owner's PC and commands only while the owner hosts.

State when the session stopped (usage limit, 2026-11-17):
- Done and committed: `core/savepoint/SavePoints` + `SavePointsTest` (unit tests pass); `mc/savepoint/SavePointActions`, `SavePointCommands`, `CommandsMixin`, `menu/SavePointsScreen`, the four new buttons in `CoopWorldsScreen`, the return-to-same-host path (`HostSync.returning`, `HostHandoff.quitToReturn`, `HostChangingScreen` with `endedSess`), `dropin/rescan` marker. This mc code COMPILES ONLY: nothing of it was run in the game.
- Not done: self-test scenarios `savepoint-rollback` and `savepoint-files` (MILESTONES M3b), suite entry in `scripts/selftest.ps1`, the `menu` scenario re-run (the Co-op Worlds layout changed: a new button row), the gate, docs/VERIFICATION.md entry, DESIGN 4.2 line for `dropin/rescan` and the note that restoring `before-restore` makes no new automatic save point.

## M3b: save points, gate passed (2026-11-17)

- Gate: `./gradlew build` exit 0, `scripts/jarcheck.ps1` exit 0, `-Suite all` 42/42. Record in `docs/VERIFICATION.md`.
- New: `mc/src/selftest/java/dropin/mc/selftest/SavePointScenarios.java` (`savepoint-rollback` a/b, `savepoint-files` solo),
  suite `m3b` in `scripts/selftest.ps1` (part of `all`), wired in `Scenarios.build`. `M2Scenarios.quitAndReportRoot/verifyRoot`
  and `M3Scenarios.Mark/MARK_A/MARK_B/mark/marked/markedOnServer/players` are now package-private so the new scenarios reuse them.
- Docs: DESIGN §4.2 lists `dropin/rescan`; §4.16 says restoring `before-restore` makes no new automatic save point; CLAUDE.md
  suites line.
- Observed, not a fault: a restore reports about 1390 changed records in a 1000-record flat world, because every loaded chunk
  is rewritten by the game at each save (time fields), so nearly all chunk records differ from the save point.
- Choices that were mine and wait for the owner's word: announce retry of 2 s up to 15 times after a refused announce; the store
  layout and the `.dropinsave` file; the automatic `before-restore`; import only from the same world; save points only on the
  owner's PC and commands only while the owner hosts; HANDOFF naming the host itself for the rejoin; the `dropin/rescan` marker;
  `HttpPkarrClient` still waits for all relays.
- Manual checklist (not run): open Co-op Worlds as owner and as member (Mods folder button only for the owner); Backups,
  Datapacks, Mods folder open the right folders; Save points screen: create, restore, delete, export, import, Solo world.
- Next: M4 only when the owner asks.

## Menu rework, admins, online heads, chat (2026-11-17, in progress, gate NOT run)

- Owner's decisions: admins get commands + kick/ban; green heads for everyone connected (player list in the announcement);
  an info button per world for everyone and a wrench for the owner; chat keeps errors only.
- Done and unit-tested: `Policy.admins` (signed `admin <uuid>` lines), `RendezvousRecord.pl` (12 players, fits one packet).
- Done, compiled: `HostSync.permissions` (admin level), `PolicyActions.setAdmin`, `HostSession` announces connected players,
  `CoopStatus.Status.isOnline`, new `CoopWorldsScreen` (Join/Create/Import, world rows with preview, heads, role sort),
  `WorldInfoScreen`, `WorldSettingsScreen`, admin button in `PlayersScreen`, tunnel notices to the log (`Mirror.addNotice`).
- Run alone: `-Suite ui` (`admin-online`) PASS 34.6 s. `menu` failed on my own new assertions (world joined by invite is not
  owned); assertions corrected, re-run of `menu` and `import-saves` was started but its result was not read.
- Left: read that result; look at the screenshots `fabric/runs/*/screenshots/dropin-coop-menu*.png` and adjust the look;
  gate (`build`, `jarcheck`, `-Suite all`; add `ui` to what `all` runs if wanted); VERIFICATION entry; MILESTONES entry.
- Network audit (grep): the mod sets no system properties, proxy, DNS, default SSL or authenticator; its only process launch
  is the mod-swap helper. Not tested at runtime.

## Menu rework finished, PvP and realtime checks (2026-11-17, gate 46/46)

- Top buttons Create, Join, Import. Join screen previews host and players from the status ping (`StatusPing.players`, `CoopStatus.Status.online`, `CoopActions.previewInvite`). Export world in the wrench menu (`WorldArchive.exportZip`, `CoopActions.exportWorld`).
- New ui scenarios: `menu-flows`, `pvp`, `realtime`. The mod has no mixin on entities, damage or animation packets.
- My choices awaiting the owner's word: "mc link" read as the invite code; export zip name and place; realtime limit of 1000 ms in the test.
- Next: the owner's hit-animation report needs their steps (which player, which loader, relay or LAN); not reproduced here.

## Relay PvP/realtime, status ping second try (2026-11-18, gate 46/46)

- `pvp.online`, `realtime.online` added to the online `ui` suite (`-Suite ui -Online`); 3 of 3 passes each.
- `StatusPing.players`: second status connection after 2 s, same 5 s limit; logs "No status answer…" and "The first status ping … got no answer; the second did". Root cause of unanswered status connections unknown; watch the logs for those lines.
- Self-test world is kept between runs: scenarios that spawn entities must clear old ones and identify theirs by id (`UiScenarios.spawnPig`).
- Open: owner's missing hit animation (Fabric, relay) not reproduced. Ask what they see on which screen (victim's own first-person view only tilts the camera; "Damage Tilt" at 0 turns that off).

## Integrity session, 2026-11-18: state when the usage limit was reached (NOT committed)

All changes are in the working tree, nothing committed. Untracked `AGENTS.md` and `.codex/` are not ours.

Done and run on this machine:
- Full gate on the tree BEFORE the motion work: `./gradlew build` 0, `scripts/jarcheck.ps1` 0, `selftest.ps1 -Suite all` 47 of 47 PASS (logs `build/logs/gate-*`). Jar: `build/libs/dropin-0.1.0+mc26.3.jar`.
- `integrity` PASS (LAN, C on NeoForge); `integrity.pack` and `first-download-root-match.pack` PASS with 15 real Fabric mods.
- Fixes: `SyncClient.reconcileLeftover` (former host's leftover records), C2ME full-scan fallback (`ChunkStores.unseenWriter`, `rescan` marker), Krypton (`@WrapOperation`, owner approved, DESIGN §3 row 15 added).
- New `motion` scenario (`MotionScenarios.java`, suite `ui`, roles a, b, c with C on NeoForge): PASS on LAN (69.4 s, `build/logs/motion-2.log`). Minecart 25.4 blocks, cow led by wheat 6.9 blocks, cow fleeing 12 blocks: every screen within 0.31 / 0.04 / 0.54 blocks of the server's path, about 150 ms behind (vanilla smoothing), at rest within 0.0001 blocks; health, baby, glow and name equal within 70 ms.

Not done:
- `motion.online` (relay): one run FAILED on `cow-fleeing`, 0.926 blocks off the path on the host's own screen and on B's alike. Hypothesis (not proven): the server's path is sampled on the host's client tick, a late tick leaves a hole. `compare` now measures against the line between samples (`toSegment`) and logs `longestGap`; this version compiles in my head only: it has NOT been compiled or run. Run `selftest.ps1 -Suite ui -Online -Only motion.online`, then `-Suite ui -Only motion` again.
- The full gate must be rerun on the final tree (the `ui` suite now has `motion`, so 48 scenarios), then `docs/VERIFICATION.md`, then a local commit.
- 26.3 signatures used by the motion test (seen in the sources): `EntityType.spawn(ServerLevel, BlockPos, EntitySpawnReason)`, `LivingEntity.hurtServer(ServerLevel, DamageSource, float)`, `DamageSources.playerAttack(Player)`, `Entity.setGlowingTag(boolean)`, `ClientLevel.entitiesForRendering()`, `ServerLevel.getEntity(UUID)`, `net.minecraft.world.entity.animal.cow.Cow`, `net.minecraft.world.entity.vehicle.minecart.Minecart`.
- Open for the owner: wire compression of records; mod folders in a world's root are not replicated; no bandwidth cap on direct paths; `SyncServerSession` closes silently on errors; modded blocks/entities/dimensions were never placed in a test.

## Integrity session, 2026-11-18: final state (replaces the "usage limit" section above)

Committed. Gate on the final tree: build 0, jarcheck 0, `-Suite all` 48 of 48 (logs `build/logs/gate2-*`). `motion` and `motion.online` PASS; the earlier relay failures were the test's measurement (the server's path lacked its starting point), shown by the logged worst samples, all 0 to 50 ms after the start. Details and the not-verified list: `docs/VERIFICATION.md`, last entry. Next: owner decisions listed there under "Open".

## 2026-11-18, later: owner's four sync decisions (committed)

Owner asked for and decided: mod folders of the world root are replicated (`RecordKey.fileAllowed`, 64 MB limit for mod files via `fileAllowed(path, size)` in both scans); `SyncServerSession.Host.sessionError` logged by `HostSync`; records stay uncompressed; `directRateKBps` (default 2048, 0 = off, home network not capped, `PathPolicy.local`); successor = fastest upload step, then longest connected (`Successor.speedStep`, upload test `SPEED_REQ`/`SPEED_DATA`, `Wire.PROTO` 4). Dev switches added: `dropin.dev.forcePath=internet`, `dropin.dev.directRateKBps`, `dropin.dev.speedDelayMs`. Gate 49 of 49 (logs `build/logs/gate3-*`). Not verified list: `docs/VERIFICATION.md`, last entry. Next: M4 crash failover (should use the same speed order; DESIGN 4.9 crash paragraph still says highest syncedSeq, lowest UUID).

## M4: crash failover, stale-copy warning, status line (2026-11-18)

State: built; the three `m4` scenarios pass one by one (logs `build/logs/m4-*`); gate result and "Not verified" list in `docs/VERIFICATION.md`, entry "M4".

Decisions (mine unless marked; the owner may change any of them):

- Election order (decided by the session that started this one, flagged for the owner): highest `syncedSeq`, then fastest upload step (`Successor.speedStep`), then lowest UUID. `Election.order` in `core`; DESIGN 4.9 crash paragraph rewritten to match.
- `PEERS` body: `i32 count`, then per member `str uuid, i64 syncedSeq, i32 uploadKBps`. Sent at every checkpoint and whenever the list changes. `Wire.PROTO` stays 4: an older member ignores the message.
- Turn of place n in the order: n x 45 s after the loss (`Election.STEP_MS`). A member with `syncedSeq` 0 or an incomplete copy is never in the order.
- After the 5 s ping of the old address fails: an `idle` record means a plain quit, so the vanilla "disconnected" screen is shown and nobody takes over (the m1/m2/m2b scenarios keep proving that a plain quit drops members). A `handoff` record to someone else moves every turn back by 45 s.
- No takeover while the rendezvous cannot be reached. The member that takes over runs `HostClaim.claim` first.
- The failover only starts when the connection that ended is the one to the co-op host (address compared), the player did not leave and no handoff was announced.
- The host now writes `head` (first 16 bytes of the newest ledger hash, hex) and `seq` into its record (DESIGN 4.3 said so, the code did not). Only at state changes and the heartbeat, so after a crash the stale warning can miss the newest checkpoints.
- Stale warning: shown before anything is claimed or opened; "Play anyway" hosts the older copy (merge is M5).
- Status line: in the pause menu (y = 24), not a HUD. A member sees host name, own copy %, direct/relayed, checkpoint age; the host sees the slowest member's %.
- Script: `Kill = @{ Marker; Index = @(...) }` per scenario; killed roles never report and are left out of the result. In `crash-fallthrough` A and B are killed on the same marker, so B never acts.

26.3 signatures read (`mc/build/moddev/artifacts/vanilla-26.3-1-sources.jar`; same names in the NeoForge-patched sources):

- `ClientCommonPacketListenerImpl`: `public void onDisconnect(DisconnectionDetails details)` (calls `this.minecraft.disconnect(this.createDisconnectScreen(details), this.isTransferring)`), `protected Screen createDisconnectScreen(DisconnectionDetails details)`, `protected final Minecraft minecraft;`, `protected final @Nullable ServerData serverData;`
- `ServerData`: `public String ip;`
- `PauseScreen`: `private final boolean showPauseMenu;`, `protected void init()`, `public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float a)`
- `ConfirmScreen(BooleanConsumer callback, Component title, Component message, Component yesButtonComponent, Component noButtonComponent)`
- `GuiGraphicsExtractor`: `public void centeredText(Font font, Component text, int x, int y, int color)`
- `Screen`: `public boolean shouldCloseOnEsc()`, `public void removed()`, `protected void repositionElements()`
- `DisconnectedScreen(Screen parent, Component title, DisconnectionDetails details)`

Files touched: core `sync/Election.java` (new), `sync/Wire.java` (comment), `sync/SyncServerSession.java`, `sync/SyncClientSession.java`, `ledger/Ledger.java`, `pkarr/RendezvousRecord.java` and tests `ElectionTest` (new), `SyncTest`, `LedgerTest`, `PkarrTest`; mc `handoff/CrashFailover.java`, `handoff/HostLostScreen.java`, `menu/SessionLine.java`, `mixin/mc/ClientCommonPacketListenerImplMixin.java` (all new), `host/HostSync.java`, `coop/HostSession.java`, `coop/CoopLauncher.java`, `member/SyncClient.java`, `handoff/HostChangingScreen.java`, `menu/CoopWorldsScreen.java`, `mixin/mc/MinecraftDisconnectMixin.java`, `mixin/mc/PauseScreenMixin.java`, `dropin.mixins.json`, `en_us.json`; selftest `M4Scenarios.java` (new), `Scenarios.java`; `scripts/selftest.ps1`; docs.

Next: M5 (divergence and merge), which "Play anyway" relies on. Open points for the owner: the election order; whether `head` should be re-announced at every checkpoint; a HUD line besides the pause menu; the manual cable-pull check of M4.

## M5: divergence and merge (2026-11-18/19, GATE PASSED 55/55, committed)

Read this section to resume. Work items follow `docs/MILESTONES.md` M5. State is updated after each item.

### State

- [x] Item 1, `core/merge` + protocol in `core/sync`: done, unit tests pass (`:core:test` for `merge`, `sync`, `ledger`: MergeTest 16, SyncTest 25, LedgerTest 8; log `build/logs/m5-core-1.log`).
- [x] Item 2, mc side of branch preservation: `SyncClient.split` (+ `branches`, `branchWanted`, `beforeUpload`, `lastSplit()`), `HostSync` branch store, relay to the other members (`branchReceived`), base column in the host's deltas, `deltaKeepDays` pruning at host start. WRITTEN AND COMPILES on both loaders (`build/logs/m5-compile-2.log`), NOT RUN in a game yet.
- [x] Item 3, cold merge: `mc/src/main/java/dropin/mc/merge/ColdMerge.java` (`run`, `reports()`, `saveSeparate`), called from `CoopLauncher.launch` (host branch) and `CoopLauncher.openAsHost` (handoff, crash, restore). Backups: `dropin/backups/conflicts/<yyyyMMdd-HHmmss>-<player>/` (branch records main won over) and `dropin/backups/merged/<same>/` (main records the merge replaced), each with `files/<path>` and `chunks/<ns>/<dim>/<kind>/c.<cx>.<cz>.nbt`. Chat lines `text.dropin_coop.merge.*` in `en_us.json`. WRITTEN AND COMPILES, NOT RUN yet.
- [x] "Too old" → `ColdMerge.saveSeparate` (world "<name> (<player>'s branch)", `LevelName` set in its `level.dat`), called from `SyncClient.split` when the deltas do not reach the ancestor or there is no common ancestor. WRITTEN, NOT RUN yet.
- `Wire.PROTO` is 5 now.
- 26.3 signatures read for this (`mc/build/moddev/artifacts/vanilla-26.3-1-sources.jar`): `NbtIo.readCompressed(Path file, NbtAccounter accounter)`, `NbtIo.writeCompressed(CompoundTag tag, Path file)`, `NbtAccounter.unlimitedHeap()`, `CompoundTag.getCompoundOrEmpty(String name)`, `CompoundTag.putString(String name, String value)`, level name = `Data.LevelName` (`LevelStorageSource`: `tag.putString("LevelName", newName.trim())` on `root.getCompoundOrEmpty("Data")`), `ChatComponent.addClientSystemMessage(Component message)`, `PlayerList.broadcastSystemMessage(Component message, boolean overlay)`.
- [x] Gate suite `m5` written: `mc/src/selftest/java/dropin/mc/selftest/M5Scenarios.java` (roles a, b; flow in its class comment), dispatch in `Scenarios.java`, suite `m5` in `scripts/selftest.ps1` (in `all`). `ColdMerge.shown()` counts reports put in chat.
- [x] First `merge-clean` run (`build/logs/m5-clean-1.log`) FAILED usefully: 81 chunks "kept". Diff of the NBT (scratchpad script) showed they differed only in `LastUpdate` (68) or `LastUpdate` + `InhabitedTime` (12): the game rewrites every loaded chunk. Fix: content hashes (decision below). Core tests 86/0 after it (`build/logs/m5-core-4.log`).
- [x] Single runs, all PASS: `merge-clean` (`build/logs/m5-clean-2.log`: 25 chunks applied, 0 kept, 1046 records hash to A's root), `merge-conflict` (`m5-conflict-1.log`: 1 chunk kept, B's `c.0.0.nbt` under `backups/conflicts/`), `merge-too-old` (`m5-tooold-1.log`: separate world "Co-op world … (DevB's branch)").
- In every merge, DevB's own 3 player files are "kept from the main world" (B joined main before the merge): the known gap below, now seen. Chat line got a variant `merge.report_kept_files` ("…, N kept from the main world, M files kept (backup saved).") so it no longer says "0 kept … (backup saved)".
- [x] Full gate: build exit 0, jarcheck exit 0, `-Suite all` 55/55 PASS (`build/logs/m5-gate-*.log`); VERIFICATION entry written; one local commit (hash in git log, message starts "M5:").
- Next steps: ask the owner about the diverged player's own player files (they land in `backups/conflicts/`); manual two-PC check; M6 is not planned.
- [x] `CLAUDE.md` suites line has `m5`.
- [x] DESIGN 4.10 "As built in M5" paragraph written (update it if the content-hash decision changes).
- [x] Final: `./gradlew build`, `scripts/jarcheck.ps1`, `selftest.ps1 -Suite all`, `docs/VERIFICATION.md`, `CLAUDE.md` suites line, DESIGN 4.10 "as built", one local commit.

### Decisions (mine, the design gives no detail; the owner may change any of them)

- **Conflicts are found by content, not by main's deltas.** A branch carries, per key, the hash at the common ancestor (`base`) and the hash on the branch. At merge time a key "changed on main" iff the merger's manifest hash differs from `base`. Reason: only a host writes `deltas/`, so the PC that merges usually has no deltas of the main lineage. A record main already holds exactly as the branch has it is neither applied nor a conflict (makes a cut-short merge repeatable).
- **`deltas/<seq>.bin` gained a base column.** New files start with the line `#2`, then `key<TAB>hash<TAB>base`. Old two-column files still read (`Deltas.readFull(...).base() == null`); a branch cannot be made from them, so they count as "too old". `Deltas.write(dir, seq, changed)` (old format) is kept for the existing test only.
- **Branch on disk** (`core/merge/BranchStore`): `branches/<head>/branch.json` `{head, ancestor, entry}` (entry = the branch's last ledger entry as JSON; written last = "complete"), `keys.tsv` (`key<TAB>hash<TAB>base`), `records/<hash>.bin`. In progress: `branches/<head>.part/`.
- **A branch lists the three records of every changed chunk**, the unchanged ones with hash = base, so the merge can apply "the three records move together": if main changed any of the three, the whole chunk stays main's.
- **World-level = `level.dat`, `data/**`, `dimensions/**/data/**`**: never in a branch. Other files (datapacks, icon, mod folders) follow the generic rule. A player's files (`players/<kind>/<uuid>.*`) are decided together per player.
- **`BRANCH_PUSH` body**: `u8 part` then OFFER `{strs heads}`, WANT `{str head}`, BEGIN `{str head, str ancestor, str entryJson}`, KEYS `{i32 n, n x (str key, str hash, str base)}`, DATA `{u8 last, bytes piece}`, END `{str head}` (`Wire.BRANCH_*`). Same code on both ends (`core/sync/BranchLink`): each side offers the complete branches it holds, the other asks for those it lacks and has not merged. Only where bulk data may flow. An M4 host closes the connection on a `BRANCH_PUSH`, so `Wire.PROTO` goes to 5 (TODO, not done yet when this was written: check for tests that name 4).
- **Any ledger that does not continue mine is a branch**, also when the live host plays an OLDER copy (my head is ahead of theirs): main = the lineage with a live host. The member asks for the host's whole ledger (`LEDGER_REQ 0`), finds the last shared entry, and calls `Local.split(ancestor)`; the session then continues as an ordinary fast-forward. `split` is only called while bulk may flow (over a relay the copy is left alone and the phase is WAITING_DIRECT).
- **No common ancestor at all** is handled like "too old": the copy is saved as a separate world, then follows main.
- `Local.split` returning false keeps the old behaviour (phase DIVERGED, copy untouched); the old unit test `divergedCopyIsLeftAlone` still passes unchanged.
- Delta pruning: `Deltas.prune` is called at HostSync start (config `deltaKeepDays`, default 30).
- **Content hashes for chunk region records** (`core/merge/ChunkContent`): SHA-256 prefix of the chunk NBT without the root fields `LastUpdate` and `InhabitedTime`. The merge decides "changed" by content where it knows the content at the ancestor, by record hash otherwise. Kept in `dropin/manifest/content.tsv` (host: changed chunks at each checkpoint; member: every applied chunk), written as a 4th delta column (content hash before the change, only for region chunk keys), carried in `keys.tsv` (5 columns, `?` = unknown) and in BRANCH_PUSH KEYS (5 strings). The merger computes main's content from the record on disk. Without it, every chunk both players walked through was a conflict.

### Known gaps to list under "Not verified" / "Open" at the end

- A branch is made from this PC's own `deltas/`. Checkpoints this PC received as a member (someone else hosted on the forked lineage) have no delta here, so such a fork is "too old" and becomes a separate world.
- By the letter of DESIGN 4.10 a player's files come from the branch only if main did not change them. The diverged member joins main (and so changes its own player file there) before any merge can run, so its own inventory from the offline session normally ends up in `backups/conflicts/`, not in the world. Ask the owner whether that is wanted.

### Files touched so far

core: `ledger/Deltas.java`, `ledger/Ledger.java` (`entries`, `hasMerged`, `truncate`), `ledger/LedgerEntry.java` (`createMerge`), `merge/Branches.java`, `merge/MergePlanner.java`, `merge/BranchStore.java` (new), `sync/BranchLink.java` (new), `sync/Wire.java`, `sync/SyncClientSession.java`, `sync/SyncServerSession.java`; tests `merge/MergeTest.java` (new), `sync/SyncTest.java`.

## M5 follow-up (2026-11-19): offline player's own files land in the world

- Owner decided: the forked player's own player files always come from the branch (`MergePlanner.plan` 4-arg overload, owner = `branch.entry().host()`, called from `ColdMerge.mergeOne`). Main's copy goes to `backups/merged/` as a replaced record. DESIGN 4.10 updated.
- New unit test `theBranchOwnersFilesComeFromTheBranchEvenIfMainChangedThem`; `M5Scenarios` now requires `filesKept == 0` and `filesApplied >= 1` in merge-clean and merge-conflict, and no `files/players` in the conflict backup.
- merge-clean and merge-conflict PASS; full `-Suite all` not rerun.
- Files: `core/.../merge/MergePlanner.java`, `mc/.../merge/ColdMerge.java`, `mc/src/selftest/.../M5Scenarios.java`, `core/src/test/.../merge/MergeTest.java`, `docs/DESIGN.md`, `docs/VERIFICATION.md`, `session-notes.md`.

## Post-M5 review fixes (2026-11-19)

- Fixed review findings 1–4 (see VERIFICATION "Robustness fixes from the post-M5 review"). Gate: build, jarcheck, `-Suite all` 55/55.
- Still open from that review: (5) two hosts after a false failover — the live host's heartbeat should check the record before overwriting it; (6) server shutdown can wait behind a full scan (`HostSync` scan ignores `stopping`); (7) is covered by the rescan marker of fix 1 in practice.
- Files: `core/.../manifest/RecordKey.java`, `core/.../ledger/Ledger.java`, `core/.../ledger/Deltas.java`, `mc/.../merge/ColdMerge.java`, `mc/.../member/RecordApplier.java`, `mc/.../member/SyncClient.java`, `mc/.../net/SyncPipe.java`, `mc/.../coop/CoopLauncher.java`, `mc/.../handoff/MemberHandoff.java`, `mc/.../handoff/HostLostScreen.java`, `en_us.json`, tests `ManifestTest`, `LedgerTest`.

## Review findings 5 and 6 (2026-11-19)

- (5) `HostRival` + `HostSession.yieldsToRival`: a host never overwrites a rival session's newer record; tells its players; does not close the world (owner may want an automatic step-down instead).
- (6) `HostSync.checkpoint(save, last)`: background full scan aborts on stop; final checkpoint defers an owed full scan via `dropin/rescan` and skips the handoff; not with C2ME-style unseen writes.
- Gate: build, jarcheck, `-Suite all` 54/55 with `crash-failover` failing on a Gradle loom-cache lock at client start; rerun alone PASS. The review list is now done (7 was covered by fix 1).
- Files: `core/.../pkarr/HostRival.java` (new), `core/src/test/.../pkarr/HostRivalTest.java` (new), `mc/.../coop/HostSession.java`, `mc/.../host/HostSync.java`, `en_us.json`.

## Second host closes the first one's world (2026-11-19)

- Owner asked for it. `HostSession` checks for a rival every 60 s (`dropin.dev.rivalCheckSeconds` in dev) and before publishes; on a rival it broadcasts `text.dropin_coop.host.rival` and runs `HostHandoff.quitForRival` (no handoff via `HostSync.yieldToRival`, alert `host.rival_closed`).
- New m4 scenario `second-host` (one client). Gate 55/56 with `handoff-no-full-copy` flaking (host fell into the void); rerun alone PASS.
- Files: `mc/.../coop/HostSession.java`, `mc/.../handoff/HostHandoff.java`, `mc/.../host/HostSync.java`, `en_us.json`, `mc/src/selftest/.../M4Scenarios.java`, `scripts/selftest.ps1`, `CLAUDE.md`, docs.

## Credit on the Co-op Worlds screen (2026-11-19)

- Owner asked for "made by yessirski" with the Discord icon on the co-op menu: bottom-left corner of `CoopWorldsScreen` (top-left when the page arrows would overlap), the logo drawn as pixels in Discord blurple, text from `menu.dropin_coop.credit`. Checked with `-Suite m1 -Only menu` (PASS) and its screenshot `run/a/screenshots/dropin-coop-menu.png`. Full gate not rerun (drawing only).

## Join code commands (2026-11-23)
- Each world already had its own join code (new seed per import/create, `CoopWorldStore.importWorld`).
- New `/coop code` and `/coop code share` (also `/dropin code`): `mc/.../coop/JoinCodeCommands.java`, registered in `CommandsMixin`. Only key holders see the code: `HostSync.holdsWorldKey(uuid)`.
- DESIGN §4.4 "Join code in chat"; lang `text.dropin_coop.code.*`; self-test `ui` / `join-code`.
- Unverified: guest (no mod) path; on screen in a real game.

## Faster join from another network (2026-11-23)
- `StatusPing.reachable`: a plain ip:port must accept TCP within 1 s before the game's status ping (which blocks up to 30 s on connect).
- `CoopLauncher.Env`: a `lan` that failed is not pinged again in the same launch.
- `HttpPkarrClient.get`: returns 1 s after the first relay answers (newest wins), DESIGN 4.3 "read until one answers".
- Dev switch `dropin.dev.foreignLan` (with `dropin.dev.online`): the host announces an unanswered LAN address; scenario `drop-in.foreign-lan` (m1 online).

## Damaged ledger from a file-sync tool (2026-11-24)
- `Ledger.load` drops an entry already in the chain (same hash, verifies) and rewrites the file.
- `HostSync.start` failure: red chat line to the host (`text.dropin_coop.sync.start_failed`), `HostSync.unsyncedWorld(server)`; `/coop code` shows the host the code anyway, others get `code.sync_failed`.
- The owner's Modrinth profile is synced by Syncthing; told to exclude saves.

## Creative mode, nobody online, slow friend joins (2026-11-24)
- Owner's log (Modrinth profile `launcher_log.txt`): friend's join reached the host 30-90 s late; the host got a direct (Dialtone) connection and never answered it (once: "Sending unknown packet clientbound/minecraft:disconnect"); the friend retried about 30 s later and got in.
- Cause (inferred from the code, Netty 4.2.16 `AbstractChannel`): `DialtoneServerChannel` fired the child's `channelActive` from the iroh dispatcher thread, racing the child's registration. Fix: `DialtoneChannel.activateWhenRegistered()`; `isActive()` of an accepted child waits for it. Owner approved the tunnel change: DESIGN §3 row 16.
- Creative: `IntegratedServer.getForcedGameType()` = `forceGameMode && isPublished && !hardcore ? worldData.getGameType() : null`; `public void setForceGameMode(boolean)`. `HostSession.openToLan` calls `setForceGameMode(false)` before `publishServer`. DESIGN §4.4 "Game modes". Self-test: `pvp` step "the host forces no game mode on members".
- Menu: worlds not showing someone playing are looked up again every 5 s (`CoopWorldsScreen.tick`), one lookup per world at a time (`CoopStatus.IN_FLIGHT`).
- Not fixed here: a player whose saved mode already became creative stays creative until `/gamemode survival`.
- Files: `tunnel/.../dialtone/DialtoneChannel.java`, `DialtoneServerChannel.java`, `mc/.../coop/HostSession.java`, `mc/.../menu/CoopStatus.java`, `CoopWorldsScreen.java`, `mc/src/selftest/.../UiScenarios.java`, docs, CLAUDE.md.

## Windows GUI installer (2026-12-23)
- Local `dropin` started at `9dafba6`, the head of `jyoung2000/mCo-op` main. Added `installer/`, updated the manual install requirements in README and recorded evidence in docs/VERIFICATION.md. No Minecraft API calls, mod source changes, world edits or remote writes.
- The WPF installer includes the five pinned GitHub 0.1.0 pre-release jars and Fabric API for the three Fabric targets. It discovers launcher profiles, handles gameDir, checks installed jar contents, and backs up a different build only after confirmation. Custom search paths last for the session.
- A local launcher log showed a ledger sequence error in a build with a different hash. The release jars include the repeated-entry fix. Tests on each published jar passed, including repeated entries. The cause of the particular log entry remains unconfirmed.
- Cleanroom's official MultiMC archive uses net.minecraftforge with a Cleanroom patch. CurseForge can use fabric-<version>. Both formats are exercised in the GUI check. Existing 1.12.2 packs may supply their own Mixin.
- Build with `.\installer\build.ps1`, then use `.\installer\Checks\GuiSmoke.ps1` in an interactive session. The local executable is in `installer/publish`. The next release needs a fresh catalog and loader metadata check. Real gameplay with a newly installed profile remains unverified.

## Installer 0.1.1 and GitHub release (2026-12-23)
- User authorized pushing the installer and README to `jyoung2000/mCo-op` and releasing the executable. Use `mcoop` main and `installer-v0.1.1`. The five embedded mod builds remain 0.1.0 pre-releases.
- In `installer/Engine` and `installer/App`, count recognized active jars once per profile, label different builds, and recheck the target after writing. The replacement dialog names the original and new files. Updated `installer/Checks`, the installer version and both READMEs.
- The read-only scan counted three existing builds. All 84 installer checks passed. The packaged UI replaced copies of the three older jars and installed into eight other temporary profiles. Details are in docs/VERIFICATION.md. Do not infer live game compatibility from file installation.

## Installer 0.1.2 — GitHub updates and bulk actions (2026-12-23)
- User approved publishing this update to `jyoung2000/mCo-op`. Release tag `installer-v0.1.2` targets the installer. The bundled mod remains 0.1.0.
- Updated installer/Engine, App, Checks, version metadata, READMEs and docs/VERIFICATION.md. GitHub checks run on launch, hourly while idle and manually. Downloads require an action. Install all handles ready folders. Update all covers known older builds and optionally different builds of the same version. Not compatible includes unsupported game versions, snapshots and missing or outdated loaders.
- For future releases, keep the tag and filename patterns in installer/catalog.json and version the installer assembly to match the release. See installer/README.md for the isolated GUI tests and live release check. The 0.1.1 installer predates self-update, so users need to get 0.1.2 once manually.

## Installer 0.1.3 — Launch (2026-12-23)
- User approved publishing 0.1.3 after testing. Added installer/Engine/ClientLauncher.cs, instance IDs and launch eligibility, a primary Launch button in App and launch checks in Checks. Alternate builds retain a separate backup and replace control. Updated version metadata and both READMEs.
- Prism and MultiMC use the application root and instance folder ID. Modrinth uses the instance ID from its read-only launcher index. The existing launchers own login and Java startup. No game credentials are needed by the installer.
- Both Prism and Modrinth started the correct local 26.3 Fabric clients through Launch. The Modrinth pack showed Co-op Worlds. The early Prism M0 build did not. Original jars were left in place. See docs/VERIFICATION.md for the remaining launcher limits.

## Installer 0.1.4 — Launchable profiles first (2026-12-23)
- Scanner orders profiles by CanLaunch first, then by the existing state and name order. All and Installed inherit the same order. Ready still lists profiles eligible for a new installation.
- User approved publishing 0.1.4 after testing. Updated installer version metadata, both READMEs, scanner and GUI checks. Verified the packaged build on disposable profiles and the real profile list. See docs/VERIFICATION.md for results.

## Installer 0.1.5 — Removal and profile discovery (2026-12-23)
- User approved publishing 0.1.5 after testing and requested installation into existing modded profiles only. Detect vanilla and modded versions, explain loader requirements, and keep launcher settings unchanged. The three-dot menu backs up a verified target before removing it and retains replacement for alternate builds.
- Changed installer/App, Engine, Checks, version metadata, both READMEs and docs/VERIFICATION.md. Added an optional drive scan and automatic detection of portable Prism packs. The local wide scan exposed Modrinth metadata caches and a development fixture that are now excluded. A known jar for another game or loader no longer enables Launch.
- No Minecraft code or release jars changed. Tested the five matching release artifacts, forced core tests, M0 and one two-client co-op join per build. See docs/VERIFICATION.md for the first Cleanroom FreeType failure, passing retries and test limits. If the startup failure recurs, collect LWJGL debug loader output from the failing process before changing game code.

## MCo-op 0.1.1 release checks for 26.3 Fabric and NeoForge (2026-12-23)

- The 26.3 patched TitleScreen source has "protected void init()" and "private int createNormalMenuOptions(int topPos, int spacing)". The development Test World button takes the right side of Singleplayer. The first NeoForge menu run detected an overlap with TW. Moving Co-op Worlds to the left resolved it.
- The requested menu is always enabled on the standard title screen, including profiles with the former titleButton setting. Updated the design, CoopWorlds, TitleScreenMixin, DropIn, loader metadata, packaged icon, version and release checks. The loader logs menu readiness once after attaching the button.
- The user approved publication after testing. See docs/VERIFICATION.md for the artifact, forced tests and development client checks. Keep the existing loader and Java requirements.
- The 0.1.6 installer checks the Minecraft build, loader registration, menu classes and mixins before counting a profile. Automatic repairs run on scan and at Launch, preserve backups, protect open games and retry locked profiles. The UI disables Launch while busy and waits for a new button-ready log line. Updated Engine, App, Checks, catalog, version, READMEs and verification notes.
- The two affected Prism jars shared a version label with later builds but were missing the entire screen. A first 26.3 development run also caught a Test World overlap. Preserve the left-hand placement and run the secondary loader menu checks when the title UI changes.

## 26.3 right-side menu and MCo-op 0.1.2 (2026-12-23)

- The user requested right-side placement and approved publishing the 26.3 mod and updating all three local 26.3 profiles after testing. This supersedes the previous left-side placement. Installer 0.1.6 can fetch the new release through Check updates. Its offline payload remains at 0.1.1.
- Checked the NeoForge 26.3.0.103 patched TitleScreen source. In `private int createNormalMenuOptions(int topPos, int spacing)`, Singleplayer uses `.bounds(this.width / 2 - 100, topPos, 200, 20)`. Under `SharedConstants.IS_RUNNING_IN_IDE`, Test World uses `.bounds(singleplayerButton.getX() + singleplayerButton.getWidth() + 2, topPos, 20, 20)`. Reserve that extra 22 pixels only when it appears.
- Changed TitleScreenMixin, the M1 menu scenario, gradle.properties, both READMEs and the verification notes. Keep the direct placement assertion and both menu runs in future checks.

## Bedrock LAN preview for Java 26.3, 2026-12-24

- Inspected Minecraft 26.3 client e877b6a07acd633fb3bb475002175cec036e7b87 with javap. The existing public boolean publishServer(MinecraftServer.MultiplayerScope, boolean, int) delegates to public boolean publishServer(MinecraftServer.MultiplayerScope, int). That overload is the Geyser mod mixin target. GuiGraphicsExtractor has setTooltipForNextFrame(Font, List<? extends FormattedCharSequence>, int, int), and Font has plainSubstrByWidth(String, int).
- Added UI compatibility estimates, an optional session status field, an observer of the local Geyser/Floodgate listener and optional Windows LAN discovery. Use the separate source archive for the advertiser and refresh its pinned digest if rebuilding. No change to Java login or guest key permissions.
- See docs/bedrock/README.md for test results, build method and remaining live two-device tests.

## Installer 0.1.7 and MCo-op 0.1.3, 2026-12-24

- Updated the 26.3 catalog and added a per-profile Bedrock LAN option with verified offline payloads. Older game lines keep their previous releases. A recognized mod for another game version can be repaired even when it has a higher release number.
- Publish the mod and host tools with v0.1.3 and the self-contained Windows x64 installer with installer-v0.1.7. Keep new host tool versions in sync with the Java fingerprints, installer payload, backup receipt handling and documentation.
- Run Windows UI smoke tests and a real two-device LAN test before treating the Bedrock preview as verified.

## Installer 0.1.8 and mod 0.1.4, 2026-12-24

- Minecraft 26.3 javap confirmed EditBox(Font,int,int,int,int,Component), void setHint(Component), void setResponder(java.util.function.Consumer<String>), protected void Screen.removeWidget(GuiEventListener), void CommandSourceStack.sendSuccess(java.util.function.Supplier<Component>, boolean) and static MutableComponent Component.literal(String). FloodgateApi has static getInstance() and boolean isFloodgatePlayer(java.util.UUID).
- Keep bridge settings out of the Java save key. The host worker records a verified local IPv4 address and the live port. Confirmed Floodgate players receive only the LAN information. The Mods and Co-op Worlds search boxes replace result widgets without losing the search cursor.
- Windows now tracks a new Java log owner by PID and creation time with a retained process handle. The game and launcher are separate processes. The installer creates ordinary Prism profiles directly. The optional companion source fork based on Prism commit 40dc36e340238f6966c5f343d2ecd05712079fbc has its own upstream licensing and configuration.

## Integrated launcher preview, 2026-12-24

- Test branch and build artifacts only. No release tag or live updater changes. The signed-out Windows test covers the editor and game handoff. It does not attempt a Microsoft login.
- The fork uses the source asset from installer-v0.1.8, pinned submodules and the editor.patch in installer/Companion. [Windows build](https://github.com/jyoung2000/mCo-op/actions/runs/51647743239) compiled the native editor with Qt 6.11.2 and MSVC. All 23 native tests passed. The resulting Editor.zip SHA-256 is 402d8f156be158c1121eaaa75f620d320e9d4adc02c47a7771fbdd6bd08ab751.
- Application.cpp in the fork registers -d, --show and -l. The native editor listens to --show with MCOOP_EDITOR set and redirects the instance directory to ../Library/instances. It has its own data directory. Official portable Prism 12.0.0 is a separate unmodified executable for sign-in, downloads and game launch. No client credentials were added to the fork.
- 368 checks passed locally with the official play archive and without the native editor. The Windows packaging job also requires the exact editor archive. To reproduce a new build, run Companion/Build.ps1 and use its output for installer/payload/Editor.zip. Both runtime archives are embedded and installer/build.ps1 verifies the official play download.

## Integrated launcher preview 2, 2026-12-24

- Work stays on test/integrated-prism-windows with Windows build artifacts only. The signed-out launch test on [Windows](https://github.com/jyoung2000/mCo-op/actions/runs/51659567069) checked the editor and official setup as child windows of MCo-op, including close, return and reopen. First-run scanning now recognizes the managed library before the runtime writes its settings.
- Fresh settings use a local MCo-op palette and stylesheet. The unmodified portable runtime controls Microsoft authorization, accounts and Java downloads. Windows attaches the native panels when they appear. Browser consent and the actual game remain separate. No real sign-in or Minecraft gameplay was attempted.
- Added visual cards, provider and version selection, verified pack staging and automatic MCo-op setup. Explicit Vanilla, external profiles, running games and profiles with removal backups are excluded from first-time automatic installs on rescan.
- 400 local checks passed with both runtime archives, including isolated Modrinth and Feed The Beast fixtures, loader selection, rollback and removal. A live Simply Optimized Reloaded 1.21.1 NeoForge import with MCo-op passed the launcher scan. Feed The Beast search, version lookup and sample files on all three CDN hosts were checked live. A full live FTB install and compatibility inside a world remain unverified.

## Integrated launcher preview 3, 2026-12-25

- User approved pushing the installer changes to GitHub and installing MCo-op automatically into existing compatible profiles from other launchers. Test branch and artifacts only. The stable release and updater are unchanged.
- Added link parsing, version selection, public catalog adapters, archive validation and themed controls in installer/Engine and installer/App. Supported Technic Solder packages use the instance's Forge component. CurseForge imports resolve published file IDs against the pack manifest. Restricted downloads can offer the bundled runtime's import dialog.
- The default scan now includes first installations across launchers. Vanilla, blocked, running, disabled and prior removal profiles are excluded. Installer removals leave a backup directory. The optional --manual-install mode preserves individual and batch installation controls and is exercised by GuiSmoke. LibrarySmoke checks default installation in a new external fixture.
- Local WPF compilation and 434 checks passed. Live Tekkit 2 1.2.6, Tekkit SMP 1.0.5 and Simply Optimized Continued file 8665375 installed into disposable profiles with verified MCo-op. Both Tekkit profiles flag possible Mixin conflicts. Modrinth and pinned FTB links resolved. The restricted-file dialog and signed-in Minecraft gameplay still need interactive validation.

## Integrated launcher preview 4, 2026-12-25

- Installer/App adds a Check updates results window and a per-card content browser. Engine/GitHubUpdates tracks the latest verified stable installer separately from an available upgrade. Previews can now advance to the same-number stable version.
- ContentCatalog and ContentInstall handle version matching, required dependencies, staging, verification and scoped installation. Modrinth supports all categories. CurseForge mods use the public Modpacks.ch index. Planet Minecraft and other site downloads use WebView2 or an external browser with explicit file review. The browser does not sign in for users. App includes the WebView2 SDK package notices.
- Local WPF compilation passed with 461 checks. Live 1.21.1 Fabric trials added Iris with its required Sodium version, AppleSkin, Complementary Reimagined and Faithful 32x to disposable instances. GitHub returned stable installer 0.1.8 and correctly declined a downgrade. Planet Minecraft returned a browser challenge to HTTP requests. Manual validation remains for website downloads, shader rendering, gameplay and an actual newer installer restart.
- Windows test branch and Actions artifacts only. The live release and updater feed are unchanged.

## Combined instance picker

- Based on integrated Windows preview 4 at 86c5070. MainWindow opens InstancePicker for fresh presets, catalog browsing and link import. PackBrowser still handles the direct search shortcut. Add folder still locates existing installations.
- Updated the preview and installer instructions and the GameSmoke and LibrarySmoke scripts. Run both full scripts on a disposable Windows Actions runner before release. Local verification is recorded in docs/VERIFICATION.md.

## Java 26.3 friends preview

- The owner selected a self-hosted service, mutual friends, session-only guest hosting, no save conversion, and approved a seventh menu button with navigation checks. Built from the integrated preview worktree with Gradle -Pversion=0.1.5-friends.1. Stable release and installer payloads are unchanged.
- Inspected 26.3 NeoForm sources including IntegratedServer: `public boolean publishServer(MinecraftServer.MultiplayerScope scope, boolean allowCommands, int port)`, `public boolean unpublishServer()`, `public boolean isPublished()`. Unpublish stops TCP, disconnects every non-owner, and resets published state. MinecraftServer has `public boolean usesAuthentication()` and `public void setUsesAuthentication(boolean onlineMode)`. PlayerList has `public Component canPlayerLogin(SocketAddress address, NameAndId nameAndId)`. Login and configuration both check it. Integrated login can use an offline UUID when verification fails, so temporary admission uses verified UUIDs only.
- Minecraft has `public void tick()`, `public boolean friendsEnabled()`, `public boolean allowsMultiplayer()`, `public boolean allowFriendRequests()`, `public boolean isBlocked(UUID uuid)`, `public Services services()` and `public User getUser()`. ClientHandshakePacketListenerImpl calls sessionService().joinServer with profile ID, access token and digest. ChatScreen has `public ChatScreen(String initial, boolean isDraft)` and `public void handleChatInput(String msg, boolean addToRecent)`. Open the friend screen on the next tick because submitting chat closes the screen.
- Changed mc/social, chat/tick and player-list mixins, world menu, friends/server.py, self-tests, jar packaging and docs. Next verify two signed-in clients using a shared trusted HTTPS service and real e4mc. Preserve the guest-only boundary.

## Friends mod 0.1.5 and Windows launcher 0.1.9

- The user requested GitHub publication of both builds. Used numeric tags for existing updater compatibility. Kept the Windows binary name, product metadata and 256 MiB maximum. Launcher code is at 041cf9a, mod code at 81e481e. No Minecraft API changes since the Friends preview.
- The library uses a two-ninths sidebar and seven-ninths content area with minimum widths, a golden-ratio header split, and a 61.8% contrast stop on the landscape cards. The main navigation separates filters and tools from each instance's actions. Friends opens a per-instance URL editor. Keep the manual-install switch, opt-in consent, file backups and locked-profile checks.
- Changes cover gradle.properties, launcher UI, FriendSettings, release catalog and checks, Windows workflow and user guides. See docs/VERIFICATION.md. Two signed-in friends using a shared server remain the next live check.

## Java Friends on 26.3

Inspected the 26.3 NeoForm merged sources and authlib 10.0.77 before using the social API.

- PlayerSocialManager exposes `public List<PlayerSocialManager.PlayerData> getFriends()`, `getIncomingRequests()`, `getOutgoingRequests()`, `public boolean isFriendListEnabled()`, `public boolean isAllowFriendRequests()`, `public RemoteFriendListUpdateHandler.State getFriendListState()` and `public PresenceHandler getPresenceHandler()`. Presence uses `getLatestPresence().presence()` and each entry's `profileId()` and `status()`.
- Social actions return `public CompletableFuture<ResultCode> sendFriendRequest(String name)`, with the same return type for `acceptIncomingFriendRequest(UUID id)`, `declineIncomingFriendRequest(UUID id)`, `revokeOutgoingFriendRequest(UUID id)` and `removeFriend(UUID id)`. Authlib's `Optional<NameAndId> findProfileByName(String)` exposes `id()` and `name()`.
- Checked `PlayerFaceExtractor.public static void extractRenderState(GuiGraphicsExtractor graphics, ResolvableProfile skinProfile, int x, int y, int size)`, `ResolvableProfile.createUnresolved(UUID id)` and `Gui.overlay()` returning a nullable Overlay.
- Native Java Friends is the default. Explicit private directories keep their separate social graph. The approved 10-minute selection opens a screen only. Guest address sharing and the proposed join flow are documented in docs/FRIEND-EXCHANGE.md.

### Running-game connection and launcher menu

The user approved a protected local connection for sending and accepting in either window. FriendBridge and LocalFriends use a local session capability and the native social actions already listed above. User account fields use the existing getUser().getProfileId() and getUser().getName() calls. JavaFriends is now an inline menu with a separate search popup. Advanced settings are inline. Confirm the correct instance and account before sending. See docs/DESIGN.md for trust boundaries.

### Paired activity and session-only guest mods

User approved encrypted per-friend pkarr exchange with a one-time code, automatic Modrinth lookup and eligible host fallback, and an explicit click before running downloaded code. See docs/FRIEND-EXCHANGE.md. Changes cover FriendLink, SecureChannel visibility, PkarrRendezvous text envelopes, ProtocolSniffer, SyncConnector, PairedFriends, GuestMods, launcher Activity and GuestInstance, plus tests. No tunnel source changes. Verified the integrated server signature `public int getPort()` in 26.3 IntegratedServer (returns publishedPort) for the isolated guest transfer probe. The launcher uses the supported loader pin. The mod list covers jars only. Next live test needs two signed-in Java accounts and a trusted modded host.

Published v0.1.6 and installer-v0.1.10 to jyoung2000/mCo-op. Verified links, hashes, upgrade offers and Actions run 52067945946. See docs/VERIFICATION.md for local and CI results and outstanding two-account coverage.

### Friends cards and separate downloads

Launcher 0.1.11 and mod 0.1.7. Use the existing mcoop-pack.json fields to include optional release information in the approved encrypted activity. No new Minecraft API calls. Only a unique provider project, release name, game and loader match can install a published pack. Custom hosting falls back to mod jars. The launcher separates installing a pack from matching active mods to join. Changes cover FriendLink, PairedFriends, UI activity cards, FriendPacks, launcher and core tests, release pins and guides.

Published v0.1.7 and installer-v0.1.11. GitHub Actions and updater compatibility passed. See docs/VERIFICATION.md.

## Launcher 0.1.12 - Tweaks
Approved opt-in local preset, version overrides, per-instance backups and confirmed shader loader installation. Changes are in installer/App (TweakPage, MenuArt, MainWindow, Friends and ContentBrowser), Engine (Tweaks and content validation), Checks and release metadata. Mod stays at 0.1.7.
26.3 source inspected before implementing option mappings. KeyMapping has `public String getName()` and `public String saveString()` returning the key name for persistence. Options uses `access.process("key_" + keyMapping.getName(), currentValue)`, `access.process("mouseSensitivity", this.sensitivity)`, FOV encoded as (degrees - 70) / 40.0 and JSON resource pack names. 1.12.2 GameSettings uses numeric key codes and swapHands. Verified Iris and Oculus shaderPack and enableShaders configuration names.

Published installer-v0.1.12 from 6298440 after Windows CI 52071133717. Prior launcher 0.1.11 offers 0.1.12 and mod 0.1.7. Next live checks are in-game rendering and paired accounts.

## Pack previews and dropdowns - launcher 0.1.13
Local launcher 0.1.13. Added PackGallery, extended ContentBrowser, ContentCatalog and Tweaks, styled version and installed pack choices across App.xaml, instance creation, PackBrowser and TweakPage. Creator galleries use the existing Modrinth project endpoint. Cached PNGs use the installed ZIP hash. Verification in docs/VERIFICATION.md. No Java changes or publication.

## Minecraft version checkboxes - launcher 0.1.14
Launcher 0.1.14 local. User selected all three checkbox scopes. Updated library and bulk filtering, Custom creation, Tweaks and ContentBrowser, release labels, compatibility lookup, tests and Windows build metadata. Uses the existing per-version preset and Modrinth APIs. One reference profile per game for downloads, separate loader instances for creation. No game code or publishing. Next test rendering in game.

Published installer-v0.1.14 from 77d53b5 to jyoung2000/mCo-op. Updated release links and user guides. Windows CI and live updater passed. No change to the bundled Java 26.3 mod 0.1.7.

## Unified launcher search - 0.1.15
Local Windows launcher 0.1.15, unified search. Updated PackCatalog, ContentCatalog, PackProviders, UnifiedSearch, both WPF browsers, SearchResults, library Enter handling, installer docs, release metadata and catalog checks. Reuses existing catalog endpoints, web views and loader validation. No Java changes. Next step on release request is Windows CI and publishing.

Published installer-v0.1.15 from 181fa36 to jyoung2000/mCo-op. Updated download links and unified search guides. Windows CI and live updater passed. Bundled mod stays at 0.1.7 for Java 26.3.

## Live catalog filters - launcher 0.1.16
Local 0.1.16 adds live search, checkbox filters and cross-version content selection to both WPF catalogs. Changed CatalogFilters, SearchResults, PackBrowser, ContentBrowser, TweakPage, UnifiedSearch, ContentCatalog, checks, docs and version metadata. Library filtering stays local until Enter. Existing provider web views keep site filters. No Java or protocol changes. Next release requires a publication request.

## Launcher 0.1.17 Tweaks
Changed installer Engine/Tweaks.cs, App/TweakPage.xaml.cs, Checks/TweakChecks.cs, launcher guide and version metadata. Show real profile settings, review shader loaders per version and report skipped targets. A demo run changed renderDistance from 4 to 16. In the merged 26.3 source, Minecraft.java:569 calls options.applyGraphicsPreset after load. Options.java has public void applyGraphicsPreset(GraphicsPreset value) and public void loadSelectedResourcePacks(PackRepository repository). GraphicsPreset.java has public void apply(Minecraft minecraft) and selects distances 8, 16 or 32. Write graphicsPreset as "custom" only for managed 26.3 distance. Options uses (value.intValue() - 70.0) / 40.0 for FOV. No Java or preset format changes. Local build only. Next release awaits user request.

## Launcher 0.1.18
Changed ClientLauncher, MainWindow, TweakPage, GameSettings, Tweaks, MenuArt, tests, workflow metadata and release guides. A Windows dump from the failed 26.3 Iris run had shaderc.dll on the failing stack. 26.3 sources show ShaderManager.private static CompletableFuture<List<@Nullable CompiledRenderPipeline>> compilePipelines(GpuDevice device, ShaderSource shaderSource, List<RenderPipeline> pipelines, Executor taskExecutor, Executor reloadExecutor) using device.compilePipeline(pipeline, shaderSource, taskExecutor). Util.public static int maxAllowedExecutorThreads() reads max.bg.threads. Use the child process JDK_JAVA_OPTIONS for direct 26.3 Iris starts. Prism 12.0 JavaUtils.cpp preserves it. Shared preset schema unchanged. 77 settings and separate keybinds. Published installer-v0.1.18 at 9ed62ca on mcoop after Windows CI. Both public links and the upgrade offer from 0.1.15 were verified. The next step is monitoring hardware-specific startup reports.

## Client HUD preview 0.1.8 / launcher 0.1.19
Local preview. Eight live widgets, F7 drag editor, reticles and hold zoom in mc/client plus four client mixins. Installer catalog, resources, smoke fixtures, Tweaks guide and launcher metadata updated. User approval requested for a new shared config file. No new storage format introduced. Layout applies for the running session. No publication requested. Before publishing, supply the exact 0.1.8 JAR from build/libs for the catalog.

Inspected real 26.3 NeoForm merged sources and patched NeoForge 26.3.0.103. Hud has public void extractRenderState(GuiGraphicsExtractor graphics, DeltaTracker deltaTracker), private void extractCrosshair(GuiGraphicsExtractor graphics, DeltaTracker deltaTracker), public boolean isHidden(). NeoForge dispatches separate layers so the shared hook uses the tail. GuiGraphicsExtractor has public void blitSprite(RenderPipeline renderPipeline, Identifier location, int x, int y, int width, int height), public void fill(int x0, int y0, int x1, int y1, int col) and public void text(Font font, @Nullable String str, int x, int y, int color, boolean dropShadow). Camera has private float calculateFov(float partialTicks). MouseHandler has private void turnPlayer(double mousea) and public void onButton(long handle, MouseButtonInfo rawButtonInfo, @MouseButtonInfo.Action int action). KeyboardHandler has public void keyPress(long handle, @KeyEvent.Action int action, KeyEvent event). Entity has public void turn(double xo, double yo). Minecraft has public int getFps() and public boolean showOnlyReducedInfo(). KeyMapping has public boolean isDown() and public Component getTranslatedKeyMessage(). Screen uses public void extractRenderState(GuiGraphicsExtractor graphics, int mouseX, int mouseY, float a) and GuiEventListener uses mouseClicked(MouseButtonEvent event, boolean doubleClick), mouseDragged(MouseButtonEvent event, double dx, double dy), mouseReleased(MouseButtonEvent event).


## Launcher 0.1.20 — display modes and world datapacks

Extended the existing opt-in fullscreenModeEnabled preset value with windowed, borderless and exclusive. Legacy booleans still work. The 26.3 Options source has access.process("exclusiveFullscreen", this.exclusiveFullscreen). Window uses private boolean applyBorderlessFullscreenWindow() and private boolean applyBorderlessFullscreen(). The Windows path calls setWindowSizeAndPosition with SDL_Rect.w() + 1. Older Java versions use the verified game window for borderless and vanilla fullscreen for exclusive. Managed 26.3 launches use the existing process-local graphics safeguard.

Changed installer App, Engine, Checks, version and CI metadata and installer guide. The Content browser now targets saved Java worlds and validates data ZIP formats and locks. No game mod changes or publication. See docs/VERIFICATION.md for coverage and remaining live checks.


## Paired world names — launcher 0.1.21 and mod 0.1.9

Approved optional worldName on encrypted activity and local view for solo and co-op. Read the 26.3 vanilla source jar. Minecraft has public @Nullable IntegratedServer getSingleplayerServer(), MinecraftServer has public WorldData getWorldData(), WorldData has String getLevelName() and Font has public String plainSubstrByWidth(String str, int width). Changed FriendLink, PairedFriends, FriendsScreen, launcher Friends cards and activity mapping, PkarrTest, packaging, catalog and docs. Existing clients can omit the field. Next live check is two signed-in paired accounts.


## Launcher 0.1.22 — Friends menu layout

Applied hierarchy, contrast, proximity and consistent target sizing from [Laws of UI](https://www.uilaws.com/) to JavaFriends.xaml and its main and activity code. Separate incoming requests from the roster. Show join requests and co-op hosts first, group world details, align actions, and reserve pairing management for the overflow control. Updated launcher version, workflow and catalog user agent. No activity protocol or mod changes. See docs/VERIFICATION.md for fixture coverage.

## Published launcher 0.1.22 and Java mod 0.1.9

Published 7c1c6b5 on jyoung2000/mCo-op main and test/integrated-prism-windows. Updated release links in both READMEs and installer/Preview.md. The launcher is Latest and the standalone mod follows the Java prerelease convention. See docs/VERIFICATION.md for public download checks.


## Visual Tweaks — launcher 0.1.23 and mod 0.1.10

Approved per-instance HUD JSON and independent opt-out for saved keys. The merged Apply to menu selects a reference instance and version overrides. Changed TweakPage, Tweaks, HUD editors, checks, packaging and guide. Demo assets are 16 silent recordings and still frames captured in Java 26.3 demo mode using a disposable Fabric client with Iris, Sodium and Complementary Reimagined r5.10.1. No capture helper or external mods are bundled in the JAR.

Read vanilla-26.3-1-sources.jar. Minecraft exposes public final File gameDirectory and public static Minecraft getInstance(). For capture only, Gui has public void setScreen(@Nullable Screen screen), Hud has public void toggle(), KeyMapping has public void setDown(boolean down), OptionInstance has public void set(T value), and Entity has public void setYRot(float yRot) and public void setXRot(float xRot).

The previous launcher was running. Output is installer/publish/0.1.23/MCo-op-Installer.exe. Local commit only. Publish mod first for CI payload acquisition if requested later.

### Launcher 0.1.26 and MCo-op 0.1.11 • Client HUD and client mods
Approved extending the instance HUD and updating the original eight-widget test to 24. Preserve the eight original widgets and add disabled tiles on load. The launcher and F7 editor share fractions of free space. The tab keeps a 16 by 9 view and a full-screen editing mode. Settings wrap at both ends. Client mods opens optional projects by their Modrinth IDs with the existing release check and installer. No new network protocol or automatic third-party installation.

Read vanilla-26.3-1-sources.jar before using Minecraft calls. Minecraft has public @Nullable HitResult hitResult and public PackRepository getResourcePackRepository(). BlockHitResult has public BlockPos getBlockPos(), EntityHitResult has public Entity getEntity(), HitResult has public abstract HitResult.Type getType(). LivingEntity has public ItemStack getItemBySlot(EquipmentSlot slot), public ItemStack getMainHandItem(), public float getHealth(), public final float getMaxHealth(), public Collection<MobEffectInstance> getActiveEffects() and public boolean hasLineOfSight(Entity target). Player has public Optional<GlobalPos> getLastDeathLocation(), public float getAttackStrengthScale(float a), public Inventory getInventory() and public FoodData getFoodData(). Container has default int countItem(Item item). Entity has public Vec3 getDeltaMovement(), public Level level(), public BlockPos blockPosition() and public final AABB getBoundingBox(). LevelReader has default int getMaxLocalRawBrightness(BlockPos pos). Level has public BlockState getBlockState(BlockPos pos). BlockBehaviour has public Block getBlock() and Block has public MutableComponent getName(). EntityGetter has default <T extends Entity> List<T> getEntitiesOfClass(Class<T> baseClass, AABB bb). PrimedTnt has public int getFuse(). AABB has public AABB inflate(double amountToAddInAllDirections). Vec3 has public double horizontalDistance(). ItemStack has public boolean isEmpty(), public Item getItem(), public boolean isDamageableItem(), public int getMaxDamage() and public int getDamageValue(). FoodData has public float getSaturationLevel(). MobEffectInstance has public Holder<MobEffect> getEffect(), public boolean isInfiniteDuration() and public int getDuration(). MobEffect has public Component getDisplayName(). PackRepository has public Collection<Pack> getSelectedPacks(). Pack has public String getId() and public Component getTitle(). FolderRepositorySource creates IDs with the file/ prefix. Component has default String getString(int limit).

Changed launcher TweakPage, ContentBrowser, HudPreferences, installer payload metadata and checks, ClientHud, HudEditor, HudFile, HudLayout, tests and guides. Verification in docs/VERIFICATION.md. Local builds only. Follow up on standalone JDK native failures and run NeoForge in-world coverage before public release.

### Launcher 0.1.28 • inline HUD and one-click client mods
Changed MainWindow and TweakPage to edit in the launcher window and check multiple HUD targets. Other tabs use one reference profile and keep their existing version rules. The 1600 by 900 hud-world.png is an F2 capture of a disposable 26.3 demo world with the HUD hidden. Client mods uses project media from the existing catalog, shows matching releases and toggles checksum-matched jars with .disabled. Changed ContentBrowser, PackGallery, ContentCatalog, ContentInstall, HudPreferences, checks, version metadata and docs. Local only. No change to MCo-op 0.1.11. Future checks could cover NeoForge client-mod toggles and manual renames.

### 0.1.29 release
Client mods uses one switch per card including its preview. Stable versions are preferred and beta-only builds are labeled. HUD and Client mods take the full launcher content area. The HUD shows a proportionally scaled 16 by 9 screen with larger text. Updated TweakPage, Engine ContentInstall and checks, guides, workflow and version metadata. Approved lossless BED1 packing in installer/pack-bedrock.py removes repeated Geyser bytes to preserve the existing 256 MiB automatic updater limit. The installer reconstructs the original ZIP through Catalog.cs. BedrockHost checks the original digest before use. Tag v0.1.11 matches the 26.3 payload.
