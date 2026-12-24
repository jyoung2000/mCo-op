package dropin.core.mods;

import java.util.Set;
import java.util.StringJoiner;

/** A forecast for stock Geyser, independent of who is online and what the viewer has installed. */
public final class BedrockSupport {
    private BedrockSupport() {}

    // Local hosting tools. Only exact, reviewed Modrinth binaries stay out of sync and swap plans.
    private static final Set<String> HOST_TOOLS = Set.of(
            "9185fc96c0f301ee0867d83065c210277062ad3d1536e9d4231263fa32ed3223d008268c48de9e00f0e9a2240a2c45c438934d01efa40b1b523b0d072eb322d5", // Floodgate-Fabric-2.2.7-b69.jar
            "6375d230ebdb937727e4f0b3afcd2d6eb75f530ceb4f87948591cbf64660825282e0311eaf9c874e46e18f2bbb923fefcf071a660882512bea75d95de58c3f73", // Floodgate-Neoforge-2.2.7-b69.jar
            "af93af473a6b3aeae0eeb8d1bf508868461b5fd9df72de6a2875c80ddc977b51dd22a906ee6cb60dab67c471182048dd559cc65dc14a7aaef3c0249d247d68bb", // Geyser-Fabric-2.12.2-b1352.jar
            "28243f7c48bbebf80df0d513348900b89c53aca753991f4486ce866dcf8a4e58861da0a3d32a31e596d8519ec3e8825adbdbe910e528cdf7fd87081943e9343d" // Geyser-Neoforge-2.12.2-b1352.jar
    );

    public static boolean hostTool(String hash) {
        return HOST_TOOLS.contains(hash);
    }

    public static boolean bridgeId(String id) {
        return id.equals("geyser-fabric") || id.equals("geyser_neoforge") || id.equals("floodgate");
    }

    public enum World { VANILLA, MODDED, UNKNOWN }
    public enum Access { LIKELY, CHECK, JAVA_ONLY, UNKNOWN }
    public enum Reason { STANDARD, MODS, CONTENT, PLATFORM, MISSING, STALE, PACKS }
    public record Estimate(World world, Access access, Reason reason, String details) {}

    private static final Set<String> OPTIONAL = Set.of("lithium", "ferritecore", "iris", "sodium");
    private static final Set<String> CLIENT_CONTENT = Set.of("aether", "mekanism", "cobblemon", "ae2", "create");

    /** Called on policy load only. An unfamiliar jar never earns a green badge by its filename. */
    public static Estimate estimate(ModManifest manifest, String game, String loader, boolean packs) {
        if (manifest == null) return unknown(Reason.MISSING);
        StringJoiner check = new StringJoiner(", ");
        StringJoiner required = new StringJoiner(", ");
        World world = World.VANILLA;
        boolean adapter = false;
        for (ModManifest.Entry file : manifest.files()) {
            String id = file.modId();
            if (id.equals("dropin") || id.equals("fabric-api") || bridgeId(id)) continue;
            world = World.MODDED;
            if (id.startsWith("hydraulic") || id.equals("polymer") || id.startsWith("polymer-")) adapter = true;
            if (CLIENT_CONTENT.contains(id)) required.add(id);
            else if (!OPTIONAL.contains(id) && check.length() < 75) check.add(file.displayName());
        }
        if (!"26.3".equals(game) || !("fabric".equals(loader) || "neoforge".equals(loader))) {
            return new Estimate(world, Access.JAVA_ONLY, Reason.PLATFORM, "");
        }
        if (required.length() != 0 && !adapter) {
            return new Estimate(world, Access.JAVA_ONLY, Reason.CONTENT, required.toString());
        }
        if (check.length() != 0) return new Estimate(world, Access.CHECK, Reason.MODS, check.toString());
        if (packs) return new Estimate(world, Access.CHECK, Reason.PACKS, "");
        return new Estimate(world, Access.LIKELY, Reason.STANDARD, "");
    }

    public static Estimate unknown(Reason reason) {
        return new Estimate(World.UNKNOWN, Access.UNKNOWN, reason, "");
    }

    /** Old, refreshed or mismatched world data must not look like a confirmed match. */
    public static boolean stale(long localVersion, String localHash, long remoteVersion, String remoteHash) {
        return remoteVersion != localVersion || !localHash.equals(remoteHash);
    }
}
