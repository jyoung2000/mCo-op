<#
.SYNOPSIS
  Gate jar check (docs/MILESTONES.md, common gate), Forge 1.12.2 port: exactly one mod jar; it contains
  mcmod.info, the @Mod class, one mixin config (manifest MixinConfigs) with its refmap, the bundled Mixin tweaker,
  and the .lang files; every class file is Java 8 (version 52 or lower); bundled libraries are relocated; netty-quic,
  iroh-java and the Netty gap classes are in the jar (DESIGN §3 rows 17 and 18); no self-test class is in the jar. Prints one line per item and exits non-zero if any item fails.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$libs = Join-Path $root 'build\libs'
$script:failures = 0

function Report([bool]$ok, [string]$name, [string]$detail) {
    if (-not $ok) { $script:failures++ }
    Write-Output ('{0}  {1}  {2}' -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $name, $detail)
}

$jars = @()
if (Test-Path $libs) { $jars = @(Get-ChildItem $libs -Filter '*.jar' -File) }
Report ($jars.Count -eq 1) 'one-jar' ('{0} jar(s) in build/libs: {1}' -f $jars.Count, (($jars | ForEach-Object { $_.Name }) -join ', '))
if ($jars.Count -ne 1) { exit 1 }

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($jars[0].FullName)
try { $names = @($zip.Entries | ForEach-Object { $_.FullName }) } finally { $zip.Dispose() }

Report ($names -ccontains 'dropin_coop.png') 'dropin-icon' 'dropin_coop.png'
foreach ($prefix in @('dropin/')) {
    foreach ($file in @('mixin/mc/TitleScreenMixin.class', 'mc/menu/CoopWorldsScreen.class')) {
        Report ($names -ccontains ($prefix + $file)) 'co-op-menu' ($prefix + $file)
    }
}

function Count-Under([string]$prefix) {
    return @($names | Where-Object { $_.StartsWith($prefix) -and -not $_.EndsWith('/') }).Count
}

# Forge 1.12.2 port: one loader. The jar is MCo-op-<version>+mc1.12.2-forge.jar, Forge reads mcmod.info and the
# @Mod class, FML runs the manifest's TweakClass (the bundled MixinTweaker), which takes the one mixin config from
# the manifest's MixinConfigs (DESIGN §3 row 18).
function Read-Entry([string]$entry) {
    $z = [System.IO.Compression.ZipFile]::OpenRead($jars[0].FullName)
    try {
        $e = $z.GetEntry($entry)
        if ($null -eq $e) { return '' }
        $r = New-Object System.IO.StreamReader($e.Open())
        try { return $r.ReadToEnd() } finally { $r.Dispose() }
    } finally { $z.Dispose() }
}
Report ($jars[0].Name -match '^MCo-op-.+\+mc1\.12\.2-forge\.jar$') 'jar-name' $jars[0].Name
$modInfo = Read-Entry 'mcmod.info'
Report ($modInfo -match '"modid"\s*:\s*"dropin"' -and $modInfo -notmatch '\$\{') 'forge-metadata' 'mcmod.info (modid dropin, expanded)'
Report ($names -contains 'dropin/forge/DropInForge.class') 'mod-class' 'dropin/forge/DropInForge.class'
$manifest = Read-Entry 'META-INF/MANIFEST.MF'
$tweak = [regex]::Match($manifest, 'TweakClass:\s*(\S+)').Groups[1].Value
Report ($tweak -eq 'org.spongepowered.asm.launch.MixinTweaker' -and ($names -contains 'org/spongepowered/asm/launch/MixinTweaker.class') -and $manifest -match 'ForceLoadAsMod:\s*true') 'mixin-tweaker' ("manifest TweakClass '$tweak', ForceLoadAsMod, tweaker class in the jar")
$mxeLeft = Count-Under 'com/llamalad7/mixinextras/'
$mxeMoved = Count-Under 'dropin/shadow/mixinextras/'
Report ($mxeLeft -eq 0 -and $mxeMoved -gt 0) 'relocated mixinextras' ('{0} classes left at com/llamalad7/mixinextras/, {1} under dropin/shadow/mixinextras/' -f $mxeLeft, $mxeMoved)
$declared = @([regex]::Matches($manifest, 'MixinConfigs:\s*(\S+)') | ForEach-Object { $_.Groups[1].Value -split ',' })
Report ($declared.Count -eq 1 -and ($names -contains $declared[0])) 'one-mixin-config' ('manifest MixinConfigs: ' + ($declared -join ', '))
$mixinConfigs = @($names | Where-Object { $_ -like '*.mixins.json' })
$extra = @($mixinConfigs | Where-Object { $declared -notcontains $_ })
Report ($extra.Count -eq 0) 'no-other-mixin-config' ('in jar: ' + ($mixinConfigs -join ', '))
$config = if ($declared.Count -eq 1) { Read-Entry $declared[0] } else { '' }
$refmap = [regex]::Match($config, '"refmap"\s*:\s*"([^"]+)"').Groups[1].Value
Report ($refmap -ne '' -and ($names -contains $refmap)) 'refmap' ("refmap '$refmap' named by the config and in the jar")
# Mixins must survive reobfuscation. The mixin classes are written so that they need no remapping of their own
# members (written for Cleanroom, whose reobf did not remap them; kept so for Forge, where they share sources): a
# remapped @Shadow/@Overwrite member, or a mixin calling one of its own members by an MCP name, keeps a name that the
# SRG-named game does not have. Members of the target are reached by casting to it (renamed by reobfJar) or through
# @Accessor/@Invoker (refmap). This fails on any remapped @Shadow/@Overwrite and on any MCP name a mixin class
# references on itself.
# RetroFuturaGradle's MCP -> SRG table for the mappings in gradle.properties (SRG format: FD/MD lines)
$props = Get-Content (Join-Path $root 'gradle.properties') -Raw
$mcpChannel = [regex]::Match($props, 'mcp_mappings_channel=(\S+)').Groups[1].Value
$mcpVersion = [regex]::Match($props, 'mcp_mappings_version=(\S+)').Groups[1].Value
$gradleHome = if ($env:GRADLE_USER_HOME) { $env:GRADLE_USER_HOME } else { Join-Path $env:USERPROFILE '.gradle' }
$mcp2srg = Join-Path $gradleHome "caches\minecraft\de\oceanlabs\mcp\mcp_$mcpChannel\$mcpVersion\rfg_srgs\mcp-srg.srg"
$javap = if ($env:JAVA_HOME -and (Test-Path (Join-Path $env:JAVA_HOME 'bin\javap.exe'))) { Join-Path $env:JAVA_HOME 'bin\javap.exe' } else { 'javap' }
if (-not (Test-Path $mcp2srg)) {
    Report $false 'mixin-reobf' "missing $mcp2srg (run the build first)"
} else {
    $mcpNames = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($line in [System.IO.File]::ReadLines($mcp2srg)) {
        $p = $line -split '\s+'
        if ($p[0] -eq 'FD:' -and $p.Count -ge 3) { $mcp = $p[1].Substring($p[1].LastIndexOf('/') + 1); $srg = $p[2].Substring($p[2].LastIndexOf('/') + 1) }
        elseif ($p[0] -eq 'MD:' -and $p.Count -ge 5) { $mcp = $p[1].Substring($p[1].LastIndexOf('/') + 1); $srg = $p[3].Substring($p[3].LastIndexOf('/') + 1) }
        else { continue }
        if ($mcp -ne $srg) { [void]$mcpNames.Add($mcp) }
    }
    $tmp = Join-Path ([System.IO.Path]::GetTempPath()) ('dropin-jarcheck-' + [guid]::NewGuid())
    $mixinClasses = @($names | Where-Object { $_.StartsWith('dropin/mixin/') -and $_.EndsWith('.class') })
    $z = [System.IO.Compression.ZipFile]::OpenRead($jars[0].FullName)
    try {
        foreach ($entry in $mixinClasses) {
            $target = Join-Path $tmp $entry
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($z.GetEntry($entry), $target)
        }
    } finally { $z.Dispose() }
    $problems = @()
    try {
        foreach ($entry in $mixinClasses) {
            $internal = $entry.Substring(0, $entry.Length - 6)
            $lines = @(& $javap -v -p -c -cp $tmp ($internal.Replace('/', '.')))
            $member = ''
            for ($i = 0; $i -lt $lines.Count; $i++) {
                $l = $lines[$i]
                if ($l -match '^  \S.*[;)]$' -or $l -match '^  \S.*\) throws .*;$') { $member = $l.Trim() }
                if ($l -match '^\s+org\.spongepowered\.asm\.mixin\.(Shadow|Overwrite)(\(|$)') {
                    $kind = $Matches[1]
                    $annotationArgs = ''
                    for ($j = $i + 1; $j -lt $lines.Count -and $lines[$j] -notmatch '^\s+\d+: #' -and $lines[$j] -notmatch '^\s*$' -and $lines[$j] -notmatch '^  \S'; $j++) { $annotationArgs += $lines[$j] }
                    if ($annotationArgs -notmatch 'remap=false') { $problems += "$internal @$kind $member" }
                }
                foreach ($m in [regex]::Matches($l, '// (?:Field|Method|InterfaceMethod) (?:([\w$/]+)\.)?([\w$]+):')) {
                    $owner = $m.Groups[1].Value
                    if (($owner -eq '' -or $owner -eq $internal) -and $mcpNames.Contains($m.Groups[2].Value)) {
                        $problems += "$internal references its own MCP-named member $($m.Groups[2].Value)"
                    }
                }
            }
        }
    } finally { Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue }
    $problems = @($problems | Select-Object -Unique)
    Report ($problems.Count -eq 0) 'mixin-reobf' ("{0} mixin classes; {1}" -f $mixinClasses.Count, $(if ($problems.Count -eq 0) { 'no remapped @Shadow/@Overwrite, no MCP self-references' } else { $problems -join '; ' }))
}

Report ($names -contains 'assets/dropin_coop/lang/en_us.lang' -and $names -contains 'assets/dropin/lang/en_us.lang') 'legacy-lang' 'assets/*/lang/en_us.lang'
# Forge 1.12.2 wraps a mod's resources in LegacyV2Adapter (which asks for en_US.lang) unless pack.mcmeta says format 3
$packFormat = [regex]::Match((Read-Entry 'pack.mcmeta'), '"pack_format"\s*:\s*(\d+)').Groups[1].Value
Report ($packFormat -eq '3') 'pack-format-3' ("pack.mcmeta pack_format '$packFormat'")

foreach ($prefix in @('dropin/mc/selftest/')) {
    $selftest = Count-Under $prefix
    Report ($selftest -eq 0) 'no-selftest-classes' ("$selftest entries under $prefix")
}

# Bundled libraries that must be relocated: original package -> relocated package (DESIGN 5).
$bundled = [ordered]@{
    'dev/dirs/'           = 'dropin/shadow/dirs/'
    'folk/sisby/kaleido/' = 'dropin/shadow/kaleido/'
    'org/slf4j/'          = 'dropin/shadow/slf4j/'
    'org/bouncycastle/'   = 'dropin/shadow/bouncycastle/'
}
foreach ($original in $bundled.Keys) {
    $left = Count-Under $original
    $moved = Count-Under $bundled[$original]
    $detail = '{0} classes left at {1}, {2} under {3}' -f $left, $original, $moved, $bundled[$original]
    Report ($left -eq 0 -and $moved -gt 0) ('relocated ' + $original.TrimEnd('/').Replace('/', '.')) $detail
}

# JNI-bound libraries: their native libraries bind to these class names, so they keep their original packages
# (DESIGN 5). Forge 1.12.2: netty-quic runs on Minecraft's Netty, loaded by FML's LaunchClassLoader from the mod jar.
$present = Count-Under 'link/e4mc/iroh/'
$moved = Count-Under 'dropin/shadow/link/e4mc/iroh/'
Report ($present -gt 0 -and $moved -eq 0) 'unrelocated link.e4mc.iroh' ('{0} classes at link/e4mc/iroh/, {1} relocated copies' -f $present, $moved)
$quic = Count-Under 'io/netty/incubator/codec/quic/'
$quicMoved = Count-Under 'dropin/shadow/io/netty/'
Report ($quic -gt 0 -and $quicMoved -eq 0 -and -not ($names -contains 'dropin/libs/netty-quic.jar')) 'unrelocated netty-quic' ("$quic classes at io/netty/incubator/codec/quic/, $quicMoved relocated, not nested")
# The Netty classes 4.1.9 lacks (DESIGN §3 row 17) and the stand-ins the patched call sites go to
$gap = @('io/netty/channel/epoll/SegmentedDatagramPacket', 'io/netty/channel/unix/SegmentedDatagramPacket',
        'io/netty/channel/socket/ChannelOutputShutdownException', 'io/netty/channel/socket/DuplexChannelConfig',
        'io/netty/handler/ssl/SniCompletionEvent', 'io/netty/handler/ssl/SslContextOption',
        'io/netty/handler/ssl/util/KeyManagerFactoryWrapper', 'io/netty/handler/ssl/util/LazyJavaxX509Certificate',
        'io/netty/handler/ssl/util/LazyX509Certificate', 'io/netty/handler/ssl/util/SimpleKeyManagerFactory',
        'io/netty/handler/ssl/util/TrustManagerFactoryWrapper', 'io/netty/handler/ssl/util/X509KeyManagerWrapper',
        'io/netty/util/internal/ClassInitializerUtil', 'dropin/compat/NettyCompat')
$gapMissing = @($gap | Where-Object { $names -notcontains "$_.class" })
Report ($gapMissing.Count -eq 0) 'netty-gap' $(if ($gapMissing.Count -eq 0) { "$($gap.Count) classes" } else { 'missing: ' + ($gapMissing -join ', ') })
# No other Netty class: Minecraft's own Netty 4.1.9 must stay the one copy
$nettyOther = @($names | Where-Object { $_.StartsWith('io/netty/') -and $_.EndsWith('.class') -and -not $_.StartsWith('io/netty/incubator/codec/quic/') } |
        Where-Object { $n = $_; -not ($gap | Where-Object { $n -eq "$_.class" -or $n.StartsWith("$_`$") }) })
Report ($nettyOther.Count -eq 0) 'no-other-netty' ("{0} other io/netty classes {1}" -f $nettyOther.Count, (($nettyOther | Select-Object -First 5) -join ', '))

# Java 8: Forge 1.12.2 runs on Java 8, so no class file may be newer than version 52 (JvmDowngrader, DESIGN §3 row 17)
$tooNew = @()
$z = [System.IO.Compression.ZipFile]::OpenRead($jars[0].FullName)
try {
    foreach ($e in $z.Entries) {
        if (-not $e.FullName.EndsWith('.class')) { continue }
        $st = $e.Open()
        try { $h = New-Object byte[] 8; [void]$st.Read($h, 0, 8) } finally { $st.Dispose() }
        $major = $h[6] * 256 + $h[7]
        if ($major -gt 52) { $tooNew += "$($e.FullName) ($major)" }
    }
} finally { $z.Dispose() }
Report ($tooNew.Count -eq 0) 'java-8-classes' ("{0} class files newer than 52 {1}" -f $tooNew.Count, (($tooNew | Select-Object -First 5) -join ', '))
Report ($names -contains 'LICENSE_jvmdowngrader' -and (Count-Under 'dropin/jvmdg/') -gt 0) 'jvmdg-stubs' ('LICENSE_jvmdowngrader; {0} entries under dropin/jvmdg/' -f (Count-Under 'dropin/jvmdg/'))
# Every name of JvmDowngrader's classes points at the relocated copy: an xyz/wagyourtail name not under dropin/jvmdg/
# would load (or fail to load) a class another mod may also ship
$unrelocated = @()
$swapRefs = @()
$z = [System.IO.Compression.ZipFile]::OpenRead($jars[0].FullName)
try {
    foreach ($e in $z.Entries) {
        if (-not $e.FullName.EndsWith('.class')) { continue }
        $st = $e.Open()
        try { $ms = New-Object System.IO.MemoryStream; $st.CopyTo($ms) } finally { $st.Dispose() }
        $text = [System.Text.Encoding]::GetEncoding(28591).GetString($ms.ToArray())
        if ($e.FullName.StartsWith('xyz/') -or ([regex]::Matches($text, '(?<!dropin/jvmdg/)xyz[/.]wagyourtail').Count -gt 0)) { $unrelocated += $e.FullName }
        # DESIGN 4.14: SwapHelper is copied alone to a temp folder and run there, so it may name no other class of the jar
        if ($e.FullName -eq 'dropin/core/mods/SwapHelper.class') {
            $swapRefs = @([regex]::Matches($text, '(dropin|xyz|io/netty|org/bouncycastle|com/google)/[\w/$]+') | ForEach-Object { $_.Value } |
                    Where-Object { $_ -ne 'dropin/core/mods/SwapHelper' } | Select-Object -Unique)
        }
    }
} finally { $z.Dispose() }
Report ($unrelocated.Count -eq 0) 'jvmdg-relocated' ("{0} class files name xyz/wagyourtail outside dropin/jvmdg/ {1}" -f $unrelocated.Count, (($unrelocated | Select-Object -First 5) -join ', '))
Report (($names -contains 'dropin/core/mods/SwapHelper.class') -and $swapRefs.Count -eq 0) 'swap-helper-alone' $(if ($swapRefs.Count -eq 0) { 'SwapHelper.class names only JDK classes' } else { 'names ' + ($swapRefs -join ', ') })

if ($script:failures -gt 0) { exit 1 }
exit 0
