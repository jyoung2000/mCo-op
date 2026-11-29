# DropIn Co-op

Fork of e4mc (MIT, © 2024 Skye) that turns a singleplayer world into a drop-in co-op world shared between friends. Target: Minecraft 26.3, Fabric + NeoForge, one jar.

The design is in `docs/DESIGN.md`. It is the source of truth. If the code and the design disagree, stop and say so; do not silently pick one. Milestone work lists and gates are in `docs/MILESTONES.md`; proof of each passed gate goes in `docs/VERIFICATION.md`.

## Rules for this repo

- **Read the real 26.3 sources before coding against Minecraft.** 26.x is unobfuscated. Every Minecraft class or method name in `docs/DESIGN.md` §8 is unconfirmed until you have looked at it. Quote the signature you found in `session-notes.md`.
- **`core/` has no Minecraft, Fabric or NeoForge imports.** Everything in it has unit tests. Run only the tests for the package you changed until the final check.
- **`tunnel/` is upstream code.** Change it only where the design names a hook (DESIGN §3 rows 6–9, 14, 15, 16 and 17). Keep diffs there small so upstream fixes can still be merged.
- **Do not fork or rebuild `iroh-java`.** Its native library is downloaded from upstream's host at runtime (DESIGN §3 row 5).
- **Bulk world data never goes over a relayed path unless `bulkSyncOverRelay` is on** (DESIGN §2 limit 3).
- **Never read or write `.mca` files of a world that is open on this machine.** Go through the game's storage objects (DESIGN §4.5).
- **Self-test code and every `dropin.dev.*` / `dropin.selftest` switch work only in a development environment** (DESIGN §4.12). A production jar must ignore them.
- **Never weaken, skip or delete a test to get a pass.** If a test is wrong, say why and ask.
- **"Works" means a gate passed on this machine in this session.** Do not claim behaviour you did not run; list what is unverified.
- **Commit locally. Do not push, publish or open pull requests unless asked.** Never open one upstream: upstream does not accept AI-assisted contributions.
- Keep `LICENSE` intact, including Skye's copyright line.

## Working style

- Grep/Glob first, then read only the matching range. Read each file once.
- Edit over Write. Never dump a whole file through the shell.
- Cap shell output: `2>&1 | Select-Object -Last 40`, or log to a file and search the log. Never print full Gradle output.
- One verification pass at the end of a session, with the smallest check that proves the change.
- One milestone per session. Read `session-notes.md` first if it exists; update it before stopping (decisions, state, next steps, files touched).
- If a step needs a decision the design does not cover, ask. Do not invent protocol or file-format details.

## Commands

1.12.2 port for regular Forge (branch port/1.12.2-forge): Forge 1.12.2 (14.23.5.2847 in dev) via RetroFuturaGradle 2.0.6.
The game runs on Java 8; our sources are compiled for Java 21 and downgraded to Java 8 class files with JvmDowngrader.

```
./gradlew build                 # full build + unit tests, one jar: build/libs/MCo-op-<version>+mc1.12.2-forge.jar
./gradlew modJar                # the jar only
./gradlew :core:test            # core unit tests, no game needed (add --tests "dropin.core.<pkg>.*" for one package)
./gradlew :forge:test           # unit tests of the self-test step runner
./gradlew :forge:prepareDevRuns # Java 8 dev class path (build/dev-j8) and test mods
./gradlew :forge:runClientA     # dev client (Java 8), game folder run/a (also B, C)
powershell -ExecutionPolicy Bypass -File scripts/selftest.ps1 -Suite m0          # multi-client self-test for one milestone
powershell -ExecutionPolicy Bypass -File scripts/selftest.ps1 -Suite all         # every suite up to the current milestone
powershell -ExecutionPolicy Bypass -File scripts/jarcheck.ps1                    # gate jar check on build/libs (after a build)
```

Gradle must run on JDK 25 (`JAVA_HOME`); the dev clients run on a JDK 8 (RFG toolchain). `scripts/selftest.ps1` finds a JDK by itself.
Self-test logs: `build/selftest-logs/`; game folders `run/a`, `run/b`, `run/c`.
Suites are those of the 26.x/1.21.1 ports (m0 ... m5, m3b, ui, integrity, perf); every role runs on Forge, and the
variants that differed only by loader run once, named `...forge-forge`. m2b test mods: `:forge:testmodJars` writes
`build/testmods/forge/`. The `-Online` suites still name Fabric mods of later versions and cannot run on 1.12.2.
Modules: `core` (pure Java), and `forge`, which compiles the sources of `tunnel/` (upstream e4mc) and `mc/`
(Minecraft-facing, plus the dev-only `selftest` source set). The root `modJar` task shades the reobfuscated forge jar,
core, the patched netty-quic and iroh-java (DESIGN §3 row 17), Mixin (row 18), Bouncy Castle and SLF4J, then
downgrades the whole jar once and relocates JvmDowngrader's stubs under `dropin/jvmdg`.
The Cleanroom build is on branch port/1.12.2.

Keep this section current.
