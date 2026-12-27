package dropin.mc.social;

import dropin.mc.coop.HostSession;
import dropin.mc.host.HostSync;
import dropin.tunnel.Config;
import dropin.tunnel.E4mcClient;
import net.minecraft.client.Minecraft;
import net.minecraft.client.server.IntegratedServer;
import net.minecraft.network.chat.Component;
import net.minecraft.server.MinecraftServer;
import net.minecraft.util.HttpUtil;

import java.util.Set;
import java.util.UUID;
import java.util.function.Consumer;

/** Temporary guest sharing never imports the save or creates an invite. */
final class FriendHosting {
    private volatile IntegratedServer server;
    private volatile Set<UUID> friends = Set.of();
    private volatile boolean restricted;
    private volatile boolean temporary;
    private volatile boolean hidden;
    private String world = UUID.randomUUID().toString();
    private volatile String domain = "";
    private Consumer<String> listener;
    private long opened;

    void update(Minecraft mc) {
        IntegratedServer next = mc.getSingleplayerServer();
        if (server != next) {
            detach();
            server = next;
            restricted = hidden = false;
            world = UUID.randomUUID().toString();
        }
        if (temporary && (!server.isPublished() || (domain.isEmpty() && System.nanoTime() - opened > 45_000_000_000L))) {
            disable();
            Friends.notice("Sharing stopped. Check the e4mc tunnel.");
        }
        if (!temporary && server != null && server.isPublished()) restricted = false;
    }

    String world() { return world; }
    boolean temporary() { return temporary; }

    boolean denies(MinecraftServer source, UUID id) {
        return source == server && restricted && (!temporary || !friends.contains(id));
    }

    void permit(Set<UUID> allowed) {
        if (friends.equals(allowed)) return;
        friends = Set.copyOf(allowed);
        if (temporary) kickGuests(server);
    }

    String address() {
        if (server == null || hidden || !server.isPublished()) return "";
        if (temporary) return domain;
        HostSession current = HostSession.current();
        return current == null ? "" : current.domain();
    }

    boolean solo() {
        return server != null && !server.isPublished() && HostSession.current() == null;
    }

    String enable() {
        if (server == null || Minecraft.getInstance().player == null) return "Open your own world first.";
        if (HostSession.current() != null) {
            hidden = false;
            return "Friend access enabled for this co-op world.";
        }
        if (temporary) return "Already sharing with friends.";
        if (server.isPublished()) return "Close existing LAN sharing first.";
        if (!Config.INSTANCE.hostEnabled.value()) return "Enable e4mc hosting first.";
        return publishLocal();
    }

    String publishLocal() {
        if (!server.usesAuthentication()) return "Authenticated hosting required.";
        if (E4mcClient.domainListener != null) return "Another tunnel is busy.";
        restricted = true;
        hidden = false;
        temporary = true;
        opened = System.nanoTime();
        String session = world;
        listener = assigned -> Minecraft.getInstance().execute(() -> {
            if (temporary && session.equals(world) && E4mcClient.domainListener == listener) {
                domain = assigned;
                Friends.notice("Co-op is open to friends for this session.");
            }
        });
        E4mcClient.domainListener = listener;
        try {
            if (server.publishServer(MinecraftServer.MultiplayerScope.LAN, false, HttpUtil.getAvailablePort())) {
                return "Opening guest access for friends…";
            }
        } catch (RuntimeException ignored) {
            // Tear down only the session we opened.
        }
        disable();
        return "Could not publish this world.";
    }

    String disable() {
        if (server == null) return "Open your own world first.";
        hidden = true;
        if (temporary) {
            temporary = false;
            world = UUID.randomUUID().toString();
            server.unpublishServer();
            if (E4mcClient.session != null) {
                E4mcClient.session.stop();
                E4mcClient.session = null;
            }
            detach();
        } else if (HostSession.current() != null) {
            kickGuests(server);
            return "Friend listing off. Existing world invitations still work.";
        } else return "Friend sharing is already off.";
        return "Co-op off. Guest connections closed.";
    }

    private void kickGuests(IntegratedServer host) {
        UUID owner = Minecraft.getInstance().getUser().getProfileId();
        host.execute(() -> {
            HostSync sync = HostSync.current();
            for (var player : java.util.List.copyOf(host.getPlayerList().getPlayers())) {
                UUID id = player.getUUID();
                if (id.equals(owner) || (sync != null && sync.holdsWorldKey(id.toString()))) continue;
                if (denies(host, id) || (hidden && friends.contains(id))) {
                    player.connection.disconnect(Component.literal("Friend access ended"));
                }
            }
        });
    }

    private void detach() {
        if (listener != null && E4mcClient.domainListener == listener) E4mcClient.domainListener = null;
        listener = null;
        temporary = false;
        domain = "";
    }
}
