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

    public record Activity(long time, String session, String state, String address, String pack,
                           String loader, String mods, String request, long until) {
        public boolean live(long now) {
            return time >= now - 90 && time <= now + 10 && session != null && session.matches("[a-f0-9-]{36}")
                    && Set.of("menu","playing","solo","coop").contains(state) && pack.length() <= 64
                    && pack.chars().noneMatch(Character::isISOControl)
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
        out.publishText(JSON.toJson(activity));
    }

    public Optional<Activity> read(long now) throws IOException {
        try {
            return in.readText().map(text -> JSON.fromJson(text, Activity.class)).filter(a -> a.live(now));
        } catch (RuntimeException invalid) {
            throw new IOException("Invalid friend activity", invalid);
        }
    }
}
