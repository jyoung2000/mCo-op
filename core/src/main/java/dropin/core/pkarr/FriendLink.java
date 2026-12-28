package dropin.core.pkarr;

import com.google.gson.Gson;
import dropin.core.crypto.Hkdf;
import dropin.core.crypto.WorldKeys;
import java.io.IOException;
import java.security.SecureRandom;
import java.util.*;

/** A pair has two independent mailboxes and no authority over either player's saves. */
public final class FriendLink {
    private static final Gson JSON = new Gson();
    private final byte[] seed;
    private final UUID self, peer;
    private final PkarrRendezvous out, in;

    public record Pack(String provider, String project, String version, String loader) {
        public boolean valid() {
            return Set.of("Modrinth","CurseForge","Feed The Beast","Technic").contains(provider)
                    && project.matches("[A-Za-z0-9_-]{1,32}") && version.matches("[^\\p{Cntrl}]{1,64}")
                    && loader.matches("[A-Za-z0-9._+-]{1,32}");
        }
    }

    public record Activity(long time, String session, String state, String address, String pack,
                           String loader, String mods, String request, long until, Pack release, String worldName) {
        public Activity(long time, String session, String state, String address, String pack,
                        String loader, String mods, String request, long until, Pack release) {
            this(time,session,state,address,pack,loader,mods,request,until,release,null);
        }
        public Activity {
            if (worldName != null) {
                worldName = worldName.replaceAll("[\\p{Cc}\\p{Zl}\\p{Zp}\\u202a-\\u202e\\u2066-\\u2069]", " ").strip();
                if (worldName.isEmpty() || !("coop".equals(state) || "solo".equals(state))) worldName = null;
                else if (worldName.codePointCount(0,worldName.length()) > 64)
                    worldName = worldName.substring(0,worldName.offsetByCodePoints(0,63)) + "…";
            }
        }
        Activity named(String name) {
            return new Activity(time,session,state,address,pack,loader,mods,request,until,release,name);
        }
        public Activity(long time, String session, String state, String address, String pack,
                        String loader, String mods, String request, long until) {
            this(time,session,state,address,pack,loader,mods,request,until,null);
        }
        public boolean live(long now) {
            return time >= now - 90 && time <= now + 10 && session != null && session.matches("[a-f0-9-]{36}")
                    && Set.of("menu","playing","solo","coop").contains(state) && pack.length() <= 64
                    && pack.chars().noneMatch(Character::isISOControl)
                    && (release == null || release.valid())
                    && loader.matches("(?i)fabric|neoforge") && mods.matches("[0-9a-f]{64}|")
                    && ("coop".equals(state) ? address.length() <= 180 &&
                       address.matches("(?:[a-z0-9-]{1,63}\\.){1,3}e4mc\\.link") : address.isEmpty())
                    && (request.isEmpty() || request.matches("[a-f0-9-]{36}") && until <= time + 90);
        }
        public boolean asks(String world, long now) {
            return live(now) && !request.isEmpty() && request.equals(world) && now < until;
        }
    }

    public static String issue(UUID from, UUID to) {
        byte[] seed = new byte[32];
        new SecureRandom().nextBytes(seed);
        return "mc1." + from + "." + to + "." + Base64.getUrlEncoder().withoutPadding().encodeToString(seed);
    }

    public FriendLink(String code, UUID self, UUID peer, PkarrClient client) {
        String[] parts = code.split("\\.", -1);
        if (parts.length != 4 || !parts[0].equals("mc1") || self.equals(peer)
                || !Set.of(parts[1],parts[2]).equals(Set.of(self.toString(),peer.toString()))
                || !parts[3].matches("[A-Za-z0-9_-]{43}")) throw new IllegalArgumentException("Wrong friend code");
        this.self = self;
        this.peer = peer;
        seed = Base64.getUrlDecoder().decode(parts[3]);
        out = new PkarrRendezvous(keys("activity", self), client);
        in = new PkarrRendezvous(keys("activity", peer), client);
    }

    private WorldKeys keys(String purpose, UUID sender) {
        return WorldKeys.fromSeed(Hkdf.derive(seed, "mcoop/friends/1/" + purpose + "/" + sender
                + "/" + (self.equals(sender) ? peer : self), 32));
    }

    public WorldKeys transfer(boolean hosting, String session) {
        return keys("mods/" + session, hosting ? self : peer);
    }

    public void publish(Activity activity) throws IOException {
        if (!activity.live(activity.time())) throw new IOException("Invalid friend activity");
        // Keep existing pack and join data intact when space is tight.
        String json = JSON.toJson(activity);
        String name = activity.worldName;
        while (name != null && json.getBytes(java.nio.charset.StandardCharsets.UTF_8).length > 630) {
            int count = name.codePointCount(0,name.length());
            name = count <= 2 ? null : name.substring(0,name.offsetByCodePoints(0,count - 2)) + "…";
            json = JSON.toJson(activity.named(name));
        }
        if (json.getBytes(java.nio.charset.StandardCharsets.UTF_8).length > 630) {
            json = JSON.toJson(new Activity(activity.time,activity.session,activity.state,activity.address,
                    "Custom mods",activity.loader,activity.mods,activity.request,activity.until));
        }
        out.publishText(json);
    }

    public Optional<Activity> read(long now) throws IOException {
        try {
            return in.readText().map(text -> JSON.fromJson(text, Activity.class)).filter(a -> a.live(now));
        } catch (RuntimeException invalid) {
            throw new IOException("Invalid friend activity", invalid);
        }
    }
}
