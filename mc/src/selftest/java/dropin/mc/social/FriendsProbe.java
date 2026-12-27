package dropin.mc.social;

import net.minecraft.client.Minecraft;
import net.minecraft.server.players.NameAndId;

import java.net.InetSocketAddress;
import java.util.Set;
import java.util.UUID;

/** Runs in the offline dev client against a real integrated server, without a public tunnel. */
public final class FriendsProbe {
    private FriendsProbe() {}

    public static void run(Minecraft mc) {
        var host = Friends.HOST;
        var server = mc.getSingleplayerServer();
        host.update(mc);
        if (!host.solo()) throw new IllegalStateException("Expected private singleplayer");
        var friend = new NameAndId(UUID.randomUUID(), "TestFriend");
        var other = new NameAndId(UUID.randomUUID(), "TestOther");
        var remote = new InetSocketAddress("127.0.0.1", 12345);
        host.permit(Set.of(friend.id()));
        // The offline LAN harness turns off authentication. First prove that hosting refuses it.
        if (!server.usesAuthentication()) {
            host.publishLocal();
            if (server.isPublished()) throw new IllegalStateException("Opened an unauthenticated friend session");
            server.setUsesAuthentication(true);
        }
        String result = host.publishLocal();
        if (!server.isPublished()) throw new IllegalStateException(result);
        GuestModsProbe.run(server.getPort());
        if (server.getPlayerList().canPlayerLogin(remote, friend) != null
                || server.getPlayerList().canPlayerLogin(remote, other) == null) {
            throw new IllegalStateException("Friend admission check failed");
        }
        host.permit(Set.of());
        if (server.getPlayerList().canPlayerLogin(remote, friend) == null) {
            throw new IllegalStateException("Removed friend still admitted");
        }
        var chat = new net.minecraft.client.gui.screens.ChatScreen("", false);
        chat.handleChatInput("/coop disable", true);
        if (server.isPublished() || !host.solo()
                || mc.getSingleplayerServer() != server || mc.player == null) {
            throw new IllegalStateException("Failed to return to singleplayer");
        }
        if (Friends.command("/coop code") || Friends.command("/coop code share")) {
            throw new IllegalStateException("Intercepted an existing invite command");
        }
        chat.handleChatInput("/coop enable", true);
        if (server.isPublished()) throw new IllegalStateException("Unconfigured hosting must stay private");
        for (String command : new String[]{"/coop add friend", "/ coop remove friend", "/coop friends"}) {
            chat.handleChatInput(command, true);
            Friends.tick(mc);
            if (!(mc.gui.screen() instanceof FriendsScreen screen)) throw new IllegalStateException(command);
            screen.onClose();
        }
    }
}
