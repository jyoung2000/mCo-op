package dropin.mc.social;

import com.google.gson.JsonParser;
import dropin.core.mods.ModManifest;
import dropin.core.pkarr.*;
import dropin.core.pkarr.FriendLink.Activity;
import dropin.mc.coop.CoopWorlds;
import dropin.mc.policy.WorldPolicy;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.ConnectScreen;
import net.minecraft.client.multiplayer.ServerData;
import net.minecraft.client.multiplayer.resolver.ServerAddress;
import java.nio.file.*;
import java.time.Duration;
import java.util.*;
import java.util.concurrent.*;

final class PairedFriends {
    record View(UUID id, String state, String pack, String loader, String session, boolean asks,
                String progress, String ready, String hash, FriendLink.Pack release, String game, String worldName) {}
    private static final Map<UUID, Pair> pairs = new HashMap<>();
    private static final ExecutorService pool = Executors.newFixedThreadPool(6, Thread.ofPlatform().daemon().factory());
    private static final class Relay {
        static final HttpPkarrClient client = new HttpPkarrClient(CoopWorlds.relays(), Duration.ofSeconds(8));
    }
    private static final class Pair {
        final String code;
        final FriendLink link;
        Activity remote, sent;
        String request = "", ready = "", accepted = "";
        volatile String progress = "";
        long until, next;
        boolean busy, downloading;
        GuestMods.Offer offer;
        String hosted = "";
        Pair(String code, UUID self, UUID peer) {
            this.code = code;
            this.link = new FriendLink(code,self,peer,Relay.client);
        }
    }
    private static Path folder;
    private static UUID account;
    private static String pack = "Minecraft 26.3";
    private static FriendLink.Pack release;
    private static ModManifest local;
    private static boolean scanning;
    private static long now() { return System.currentTimeMillis()/1000; }
    private static String world() { return Friends.HOST.world(); }
    private static boolean live(Pair pair) { return pair.remote != null && pair.remote.live(now()); }
    static boolean active() { return folder != null && (Files.isDirectory(folder) || !pairs.isEmpty()); }

    static void init(Minecraft mc) {
        if (account != null || System.getenv("LOCALAPPDATA") == null) return;
        account = mc.getUser().getProfileId();
        folder = Path.of(System.getenv("LOCALAPPDATA"),"MCo-op-Friends","pairs",account.toString());
    }

    static void clear() {
        pairs.clear();
        GuestMods.available = Map.of();
    }

    static void tick(Minecraft mc) {
        if (folder == null) return;
        var allowed = new HashSet<UUID>();
        for (var row : Friends.rows) if (row.mutual()) {
            UUID peer = row.id();
            allowed.add(peer);
            if (!pairs.containsKey(peer)) try {
                var file = folder.resolve(peer.toString());
                if (Files.isRegularFile(file,LinkOption.NOFOLLOW_LINKS) && Files.size(file) < 256)
                    pairs.put(peer,new Pair(Files.readString(file),account,peer));
            } catch (Exception ignored) { }
        }
        for (var peer : List.copyOf(pairs.keySet())) if (!allowed.contains(peer)) {
            pairs.remove(peer);
            try { Files.deleteIfExists(folder.resolve(peer.toString())); } catch (Exception ignored) { }
        }
        if (pairs.isEmpty()) { GuestMods.available = Map.of(); return; }
        if (local == null && !scanning) {
            scanning = true;
            Path info = mc.gameDirectory.toPath().toAbsolutePath().normalize().resolveSibling("mcoop-pack.json");
            pool.execute(() -> {
                try {
                    var manifest = new ModManifest(WorldPolicy.localMods());
                    manifest.validate(WorldPolicy.limits());
                    String name = "Custom • " + manifest.files().size() + " mods";
                    FriendLink.Pack found = null;
                    try {
                        if (Files.size(info) < 16384) {
                            var data = JsonParser.parseString(Files.readString(info)).getAsJsonObject();
                            String title = data.get("pack").getAsString().strip();
                            var candidate = new FriendLink.Pack(data.get("provider").getAsString(),
                                    data.get("project").getAsString(),data.get("version").getAsString(),
                                    data.get("loader").getAsString());
                            if (candidate.valid() && !title.isEmpty() && title.chars().noneMatch(Character::isISOControl)) {
                                name = title.length() <= 64 ? title : title.substring(0,61) + "…";
                                found = candidate;
                            }
                        }
                    } catch (Exception ignored) { }
                    String display = name;
                    var source = found;
                    mc.execute(() -> { local = manifest; pack = display; release = source; });
                } catch (Exception failed) { mc.execute(() -> Friends.notice("Cannot verify the mods folder.")); }
            });
        }
        var offers = new HashMap<String,GuestMods.Offer>();
        String address = Friends.HOST.address();
        String state = !address.isEmpty() ? "coop" : Friends.HOST.solo() ? "solo" : mc.level == null ? "menu" : "playing";
        var server = mc.getSingleplayerServer();
        String displayName = server != null && (state.equals("solo") || state.equals("coop"))
                ? server.getWorldData().getLevelName() : null;
        long time = now();
        for (var entry : pairs.entrySet()) {
            UUID peer = entry.getKey();
            Pair pair = entry.getValue();
            if (!address.isEmpty() && local != null) {
                if (!world().equals(pair.hosted)) {
                    pair.offer = new GuestMods.Offer(pair.link.transfer(true,world()),local,WorldPolicy.modsDir());
                    pair.hosted = world();
                }
                offers.put(HexFormat.of().formatHex(pair.offer.keys().sigPublicKey()),pair.offer);
            }
            if (pair.busy || time < pair.next) continue;
            if (time >= pair.until) { pair.request = ""; pair.until = 0; }
            var send = new Activity(time,world(),state,address,pack,WorldPolicy.loader(),
                    local == null ? "" : local.hash(),pair.request,pair.until,release,displayName);
            var old = pair.sent;
            boolean update = old == null || time - old.time() >= 40 || !old.session().equals(world())
                    || !java.util.Objects.equals(old.worldName(),send.worldName())
                    || !old.state().equals(state) || !old.address().equals(address)
                    || !old.request().equals(pair.request) || !old.mods().equals(send.mods());
            pair.busy = true;
            pair.next = time + 12;
            pool.execute(() -> {
                try {
                    if (update) {
                        pair.link.publish(send);
                        mc.execute(() -> pair.sent = send);
                    }
                    var value = pair.link.read(now()).orElse(null);
                    mc.execute(() -> {
                        if (pairs.get(peer) != pair) return;
                        if (value != null && value.asks(world(), now()) && Friends.HOST.solo()
                                && (pair.remote == null || pair.remote.until() != value.until()))
                            Friends.notice(Friends.rows.stream().filter(r -> r.id().equals(peer)).findFirst()
                                .map(Friends.Row::name).orElse("A friend") + " wants to join. Open launcher Friends.");
                        pair.remote = value;
                    });
                } catch (Exception unavailable) {
                    mc.execute(() -> pair.next = now() + 25);
                } finally { mc.execute(() -> pair.busy = false); }
            });
        }
        GuestMods.available = Map.copyOf(offers);
    }

    static String worldName(UUID id) {
        Pair pair = pairs.get(id);
        return pair != null && live(pair) ? pair.remote.worldName() : null;
    }

    static List<View> views() {
        List<View> result = new ArrayList<>();
        pairs.forEach((id,p) -> {
            Activity a = live(p) ? p.remote : null;
            result.add(new View(id, a == null ? "paired" : a.state(), a == null ? "" : a.pack(),
                    a == null ? "" : a.loader(), a == null ? "" : a.session(),
                    a != null && a.asks(world(), now()) && Friends.HOST.solo() && !p.accepted.equals(world()),
                    p.progress,p.ready,a == null ? "" : a.mods(),a == null ? null : a.release(),"26.3",a == null ? null : a.worldName()));
        });
        return result;
    }

    static String act(Minecraft mc, FriendBridge.Request r) {
        UUID peer = r.id();
        if (folder == null || Friends.rows.stream().noneMatch(row -> row.mutual() && row.id().equals(peer)
                && row.name().equals(r.name()))) return "Check your Java friendship first.";
        Pair p = pairs.get(peer);
        if ("pair".equals(r.op()) || "paste".equals(r.op())) {
            if (p != null) return "Already linked. Unlink before replacing the code.";
            try {
                String code = "pair".equals(r.op()) ? FriendLink.issue(account,peer) : r.value();
                if (!code.startsWith("mc1." + ("pair".equals(r.op()) ? account : peer) + ".")) return "Wrong friend code.";
                var next = new Pair(code,account,peer);
                Files.createDirectories(folder);
                Files.writeString(folder.resolve(peer.toString()),code,StandardOpenOption.CREATE_NEW);
                pairs.put(peer,next);
                return "pair".equals(r.op()) ? code : "Linked to " + r.name() + ". Checking activity…";
            } catch (Exception invalid) { return "Could not link. Check the private code and account."; }
        }
        if (p == null) return "Link this friend first.";
        if ("unlink".equals(r.op())) {
            try { Files.deleteIfExists(folder.resolve(peer.toString())); }
            catch (Exception failed) { return "Could not remove the local link."; }
            pairs.remove(peer);
            GuestMods.available = Map.of();
            return "Link removed.";
        }
        if ("copy".equals(r.op())) return p.code;
        if (!live(p) || !p.remote.session().equals(r.value())) return "Activity changed. Refresh Friends.";
        Activity a = p.remote;
        if ("ask".equals(r.op()) && "solo".equals(a.state())) {
            p.request = a.session();
            p.until = now()+90;
            p.next = 0;
            return "Request queued for " + r.name() + ".";
        }
        if ("allow".equals(r.op()) && a.asks(world(),now()) && Friends.HOST.solo()) {
            p.next = 0;
            String result = Friends.HOST.enable();
            if (Friends.HOST.temporary()) p.accepted = world();
            return result;
        }
        if (!"coop".equals(a.state()) || local == null || a.mods().isEmpty()) return "Waiting for the host and mod list.";
        if (p.downloading) return p.progress;
        if ("join".equals(r.op()) && local.hash().equals(a.mods()) &&
                (local.isEmpty() || a.loader().equals(WorldPolicy.loader()))) {
            if (mc.level != null || mc.gui.overlay() != null ||
                    !(mc.gui.screen() instanceof net.minecraft.client.gui.screens.TitleScreen
                      || mc.gui.screen() instanceof FriendsScreen))
                return "Return to the Minecraft title screen first.";
            ConnectScreen.startConnecting(mc.gui.screen(),mc,ServerAddress.parseString(a.address()),
                    new ServerData(r.name(),a.address(),ServerData.Type.OTHER),false,null);
            return "Joining " + r.name() + "…";
        }
        if (!"join".equals(r.op()) && !"download".equals(r.op())) return "Request expired.";
        if (a.mods().equals(p.ready)) return "Mods verified. Review before playing.";
        p.downloading = true;
        p.progress = "Checking mods…";
        var keys = p.link.transfer(false,a.session());
        pool.execute(() -> {
            try {
                var manifest = GuestMods.fetch(a,keys,local,text -> p.progress = text);
                Path file = WorldPolicy.store().dir().resolve(manifest.hash()+".json");
                Files.createDirectories(file.getParent());
                Files.writeString(file,manifest.toJson(),StandardOpenOption.CREATE,StandardOpenOption.TRUNCATE_EXISTING,
                        LinkOption.NOFOLLOW_LINKS);
                mc.execute(() -> { p.ready = manifest.hash(); p.progress = "Mods verified"; });
            } catch (Exception failure) {
                p.progress = failure instanceof java.io.IOException && failure.getMessage() != null
                        ? failure.getMessage() : "Could not verify the host mods. Try again.";
            } finally { mc.execute(() -> p.downloading = false); }
        });
        return "Downloading the host’s mods…";
    }
}
