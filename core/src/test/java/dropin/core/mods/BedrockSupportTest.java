package dropin.core.mods;

import dropin.core.pkarr.RendezvousRecord;
import org.junit.jupiter.api.Test;
import java.util.Arrays;
import static org.junit.jupiter.api.Assertions.*;
import static dropin.core.mods.BedrockSupport.*;

class BedrockSupportTest {
    private static ModManifest mods(String... ids) {
        return new ModManifest(Arrays.stream(ids).map(id -> new ModManifest.Entry(id + ".jar", 1, "aa", "bb",
                id, "1", ModManifest.PEER, "", "")).toList());
    }

    @Test void toolsDoNotMakeVanillaModded() {
        var status = estimate(mods("dropin", "fabric-api", "geyser-fabric", "floodgate"), "26.3", "fabric", false);
        assertEquals(World.VANILLA, status.world());
        assertEquals(Access.LIKELY, status.access());
        assertFalse(hostTool("unapproved"));
        assertTrue(bridgeId("geyser_neoforge"));
        assertFalse(bridgeId("geyser_fake"));
    }
    @Test void moddedIsNotAlwaysBlocked() {
        var ok = estimate(mods("lithium","sodium"),"26.3","fabric",false);
        assertEquals(World.MODDED, ok.world());
        assertEquals(Access.LIKELY,ok.access());
        var blocked = estimate(mods("mystery","aether"), "26.3","neoforge",false);
        assertEquals(Access.JAVA_ONLY, blocked.access());
        assertEquals("aether", blocked.details());
        assertEquals(Access.CHECK, estimate(mods("aether","hydraulic"),"26.3","fabric",false).access());
    }
    @Test void missingStaleAndUnfamiliarDataAreNotSuccesses() {
        assertEquals(Access.UNKNOWN, estimate(null,"26.3","fabric",false).access());
        assertTrue(stale(1,"aa",1,"bb"));
        assertTrue(stale(1,"aa",2,"aa"));
        assertFalse(stale(2,"aa",2,"aa"));
        assertEquals(Access.CHECK, estimate(mods(""),"26.3","fabric",false).access());
        assertEquals(Access.CHECK, estimate(mods(),"26.3","neoforge",true).access());
        assertEquals(Access.JAVA_ONLY, estimate(mods(),"1.21.1","fabric",false).access());
        assertEquals(Access.JAVA_ONLY, estimate(mods(),"26.3","forge",false).access());
    }
    @Test void sessionPortClearsOnExitAndLegacyRecordsStayReadable() {
        var old = RendezvousRecord.of("host","host","name","session",1);
        assertFalse(old.toJson().contains("\"br\""));
        assertEquals(0,RendezvousRecord.fromJson(old.toJson()).bedrockPort());
        var now = old.withBedrockPort(19132).withPolicy(2,"ab").withHead("ab",3);
        assertEquals(now,RendezvousRecord.fromJson(now.toJson()));
        assertEquals(0,now.handoffTo("other",2).bedrockPort());
        assertEquals(0,now.with("idle","","",2).bedrockPort());
        assertEquals(-1,RendezvousRecord.fromJson(old.withBedrockPort(-1).toJson()).bedrockPort());
        for (String bad : new String[]{"null","true","70000","-3","3.7","{}","[]","\"19132\""}) {
            assertEquals(0,RendezvousRecord.fromJson(now.toJson().replace("19132",bad)).bedrockPort());
        }
    }
}
