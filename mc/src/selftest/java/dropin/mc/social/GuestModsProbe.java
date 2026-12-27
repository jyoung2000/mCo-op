package dropin.mc.social;

import dropin.core.crypto.WorldKeys;
import dropin.core.mods.ModManifest;
import dropin.core.pkarr.FriendLink.Activity;
import dropin.mc.policy.WorldPolicy;
import java.nio.file.*;
import java.security.*;
import java.util.*;

final class GuestModsProbe {
    static void run(int port) {
        try {
            byte[] bytes = new byte[300001];
            new SecureRandom().nextBytes(bytes);
            String hash = HexFormat.of().formatHex(MessageDigest.getInstance("SHA-512").digest(bytes));
            String sha1 = HexFormat.of().formatHex(MessageDigest.getInstance("SHA-1").digest(bytes));
            var entry = new ModManifest.Entry("probe.jar",bytes.length,hash,sha1,"probe","1","peer","","");
            var manifest = new ModManifest(List.of(entry));
            Path dir = Files.createTempDirectory("guest-mods");
            Path file = Files.write(dir.resolve(entry.path()), bytes);
            var keys = WorldKeys.fromSeed(Arrays.copyOf(bytes,32));
            var activity = new Activity(1,"test","coop","127.0.0.1:" + port,"test","fabric",manifest.hash(),"",0);
            GuestMods.available = Map.of(HexFormat.of().formatHex(keys.sigPublicKey()),new GuestMods.Offer(keys,manifest,dir));
            try {
                var result = GuestMods.fetch(activity,keys,ModManifest.EMPTY,text -> {});
                if (!result.hash().equals(manifest.hash()) || !WorldPolicy.store().has(hash))
                    throw new AssertionError("Guest mod transfer failed");
                try {
                    GuestMods.fetch(activity,WorldKeys.fromSeed(new byte[32]),ModManifest.EMPTY,text -> {});
                    throw new AssertionError("Unpaired transfer succeeded");
                } catch (java.io.IOException expected) { }
            } finally {
                GuestMods.available = Map.of();
                Files.deleteIfExists(WorldPolicy.store().file(hash));
                Files.deleteIfExists(file);
                Files.deleteIfExists(dir);
            }
        } catch (Exception e) { throw new IllegalStateException("Guest mod probe", e); }
    }
}
