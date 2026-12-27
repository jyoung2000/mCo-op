package dropin.mc.social;

import com.google.gson.JsonObject;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.components.toasts.SystemToast;
import net.minecraft.client.gui.screens.ConnectScreen;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.multiplayer.ServerData;
import net.minecraft.client.multiplayer.resolver.ServerAddress;
import net.minecraft.network.chat.Component;
import net.minecraft.server.MinecraftServer;

import java.nio.file.Files;
import java.util.*;
import java.util.concurrent.Executors;
import java.util.function.Consumer;
import java.util.stream.Collectors;

public final class Friends {
    record Row(UUID id, String name, String relation, String state, boolean request, boolean joining) {
        boolean mutual() { return "friend".equals(relation); }
    }

    static final FriendHosting HOST = new FriendHosting();
    private static final java.util.concurrent.ExecutorService WORKER =
            Executors.newSingleThreadExecutor(Thread.ofPlatform().daemon().name("MCo-op friends").factory());
    private static FriendService service;
    private static boolean configured, polling, acting, openRequested;
    private static long next, last;
    private static Set<String> alerts = Set.of();
    static List<Row> rows = List.of();
    static String status = "Java friends";
    private static boolean checkedLaunch;
    static boolean nativeMode() { return service == null; }
    static Row result;

    private Friends() {}

    public static boolean denied(MinecraftServer server, UUID id) {
        return HOST.denies(server, id);
    }

    static void notice(String text) {
        status = text;
        Minecraft mc = Minecraft.getInstance();
        if (mc.player != null) mc.gui.hud.getChat().addClientSystemMessage(Component.literal("[MCo-op] " + text));
        else SystemToast.add(mc.gui.toastManager(), new SystemToast.SystemToastId(),
                Component.literal("MCo-op friends"), Component.literal(text));
    }

    private static boolean allowed(Minecraft mc) {
        return mc.allowsMultiplayer() && mc.getPlayerSocialManager().isFriendListEnabled();
    }

    public static void tick(Minecraft mc) {
        // ChatScreen closes itself after submitting the message.
        if (openRequested) {
            openRequested = false;
            mc.gui.setScreen(new FriendsScreen(null));
        }
        if (!configured) {
            configured = true;
            var file = mc.gameDirectory.toPath().resolve("config/dropin/friends-url.txt");
            if (Files.isRegularFile(file)) try {
                service = new FriendService(Files.readString(file).strip());
                status = "Connecting…";
            } catch (Exception e) {
                status = "Invalid directory. Using Java friends.";
            }
        }
        if (nativeMode()) FriendBridge.start(mc.gameDirectory.toPath(), request -> JavaFriends.local(mc, request, WORKER));
        if (!checkedLaunch && mc.gui.screen() instanceof net.minecraft.client.gui.screens.TitleScreen title
                && mc.gui.overlay() == null) {
            checkedLaunch = true;
            var launch = FriendLaunch.consume(mc.gameDirectory.toPath(), java.time.Instant.now().getEpochSecond());
            if (launch != null) mc.gui.setScreen(new FriendsScreen(title, launch));
        }
        HOST.update(mc);
        long now = System.nanoTime();
        if (nativeMode()) {
            PairedFriends.init(mc);
            if (now >= next) {
                next = now + 1_000_000_000L;
                if ((mc.gui.screen() instanceof FriendsScreen || HOST.temporary() || PairedFriends.active()) && JavaFriends.refresh(mc)) PairedFriends.tick(mc);
            }
            return;
        }
        if (last != 0 && (now - last > 30_000_000_000L || !allowed(mc))) {
            rows = List.of();
            HOST.permit(Set.of());
            if (HOST.temporary()) HOST.disable();
            last = 0;
            status = "Friends offline";
        }
        if (polling || now < next) return;
        next = now + 7_000_000_000L;
        if (!allowed(mc)) {
            status = "Check Java multiplayer and friends settings.";
            return;
        }
        var poll = FriendService.action("poll", "", null);
        String address = HOST.address();
        poll.addProperty("world", HOST.world());
        poll.addProperty("state", !address.isEmpty() ? "coop" : HOST.solo() ? "solo" : "online");
        poll.addProperty("address", address);
        poll.addProperty("receive", mc.allowFriendRequests());
        polling = true;
        send(mc, poll, reply -> {
            if (!allowed(mc) || !HOST.world().equals(poll.get("world").getAsString())) return;
            Row[] incoming = FriendService.GSON.fromJson(reply.get("rows"), Row[].class);
            List<Row> visible = Arrays.stream(incoming).filter(r -> r.id != null && r.name.matches("[A-Za-z0-9_]{1,16}")
                    && !mc.isBlocked(r.id) && (mc.allowFriendRequests() || !"incoming".equals(r.relation))).toList();
            if (last == 0 || status.startsWith("Friends service") || status.equals("Sign in again")) status = "Connected";
            last = System.nanoTime();
            if (!visible.equals(rows)) rows = visible;
            HOST.permit(rows.stream().filter(Row::mutual).map(Row::id).collect(Collectors.toSet()));
            Set<String> active = new HashSet<>();
            for (Row row : rows) {
                String message = row.request ? " wants to join" : row.joining ? " is joining"
                        : "incoming".equals(row.relation) ? " wants to be friends" : null;
                if (message != null) {
                    String key = row.id + message;
                    active.add(key);
                    if (!alerts.contains(key)) notice(row.name + message + (mc.player == null ? ". Open Friends." : ". Use /coop friends"));
                }
                if ("coop".equals(row.state) && waiting.remove(row.id)) notice(row.name + " is hosting. Select Join in Friends.");
            }
            alerts = active;
        });
    }

    private static final Set<UUID> waiting = new HashSet<>();

    private static void send(Minecraft mc, JsonObject data, Consumer<JsonObject> callback) {
        boolean poll = "poll".equals(data.get("op").getAsString());
        WORKER.execute(() -> {
            try {
                JsonObject reply = service.call(mc, data);
                mc.execute(() -> {
                    try {
                        callback.accept(reply);
                    } catch (RuntimeException invalid) {
                        status = "Friends service returned invalid data.";
                    } finally {
                        if (poll) polling = false;
                        else { acting = false; next = 0; }
                    }
                });
            } catch (Exception ex) {
                mc.execute(() -> {
                    String reason = ex instanceof FriendService.Rejected ? ex.getMessage() : "Friends service unavailable.";
                    if (poll) { polling = false; status = reason; }
                    else { acting = false; notice(reason); }
                });
            }
        });
    }

    static void act(String op, String name, UUID id) {
        Minecraft mc = Minecraft.getInstance();
        if (!name.matches("[A-Za-z0-9_]{1,16}")) { notice("Enter a Java player name."); return; }
        if (id != null && mc.isBlocked(id)) { notice("Player blocked."); return; }
        if (nativeMode()) { JavaFriends.act(mc, op, name, id, WORKER); return; }
        if (!allowed(mc)) { notice("Check multiplayer permissions."); return; }
        if (acting) { notice("Please wait…"); return; }
        var body = FriendService.action(op, name, id);
        String world = HOST.world();
        body.addProperty("world", world);
        Screen origin = mc.gui.screen();
        if ("join".equals(op) && mc.level != null) { notice("Leave this world before joining."); return; }
        acting = true;
        status = "Working…";
        result = null;
        send(mc, body, reply -> {
            if (!allowed(mc)) return;
            switch (op) {
                case "search" -> {
                    UUID found = UUID.fromString(reply.get("id").getAsString());
                    String label = reply.get("name").getAsString();
                    if (mc.isBlocked(found) || !label.equalsIgnoreCase(name)) { notice("Player unavailable."); return; }
                    result = new Row(found, label, "found", "offline", false, false);
                    status = "Found " + label;
                }
                case "approve" -> {
                    if (world.equals(HOST.world()) && HOST.solo() && friend(id) && last != 0) notice(HOST.enable());
                    else notice("Session changed. Request expired.");
                }
                case "join" -> {
                    String address = reply.get("address").getAsString();
                    if (mc.level != null || mc.gui.screen() != origin || !friend(id)
                            || !address.matches("(?:[a-z0-9-]{1,63}\\.){1,3}e4mc\\.link")) {
                        notice("Join cancelled.");
                        return;
                    }
                    status = "Joining " + name;
                    ConnectScreen.startConnecting(origin, mc, ServerAddress.parseString(address),
                            new ServerData(name, address, ServerData.Type.OTHER), false, null);
                }
                default -> {
                    if ("request".equals(op)) waiting.add(id);
                    if ("remove".equals(op)) waiting.remove(id);
                    notice(reply.get("message").getAsString());
                }
            }
        });
    }

    private static boolean friend(UUID id) {
        return rows.stream().anyMatch(r -> r.mutual() && r.id.equals(id));
    }

    static void share(boolean enable) {
        var mc = Minecraft.getInstance();
        HOST.update(mc);
        if (enable && (nativeMode() ? !JavaFriends.refresh(mc) : last == 0 || !allowed(mc))) { notice(status); return; }
        notice(enable ? HOST.enable() : HOST.disable());
        next = 0;
    }

    public static boolean command(String input) {
        String[] words = input.strip().replaceFirst("^/\\s*", "").split("\\s+");
        if (words.length < 2 || !words[0].equalsIgnoreCase("coop")) return false;
        String op = words[1].toLowerCase(Locale.ROOT);
        switch (op) {
            case "enable", "disable" -> {
                if (words.length != 2) return false;
                share(op.equals("enable"));
            }
            case "friends", "add", "remove" -> {
                int start = words.length >= 3 && words[2].equalsIgnoreCase("friend") ? 3 : 2;
                if (words.length == start || op.equals("friends")) {
                    openRequested = true;
                } else if (words.length == start + 1) {
                    String name = words[start];
                    if (nativeMode()) JavaFriends.refresh(Minecraft.getInstance());
                    Row row = rows.stream().filter(r -> r.name.equalsIgnoreCase(name)).findFirst().orElse(null);
                    if (op.equals("remove") && row == null) notice("No such friend or request.");
                    else act(op, name, row == null ? null : row.id);
                } else notice("Use /coop " + op + " friend <name>");
            }
            default -> { return false; }
        }
        return true;
    }
}
