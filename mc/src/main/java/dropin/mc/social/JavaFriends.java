package dropin.mc.social;

import com.mojang.authlib.services.FriendsService.ResultCode;
import com.mojang.authlib.services.response.PresenceStatus;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.social.PlayerSocialManager;
import net.minecraft.client.gui.screens.social.RemoteFriendListUpdateHandler.State;

import java.util.*;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.Executor;

import static dropin.mc.social.Friends.Row;

/** Uses Minecraft's own account settings, cached lists, presence and asynchronous actions. */
final class JavaFriends {
    private static boolean busy;
    private static String problem;
    private static int generation;

    static boolean refresh(Minecraft mc) {
        var social = mc.getPlayerSocialManager();
        String error = !mc.allowsMultiplayer() ? "Sign in with multiplayer enabled."
                : !social.isFriendListEnabled() ? "Enable Friends List in Online Options."
                : switch (social.getFriendListState()) {
                    case SUCCESS -> null;
                    case LOADING -> "Loading Java friends…";
                    case UPGRADE_NEEDED -> "Update Minecraft to use Friends.";
                    case USER_MAY_LACK_ACTIVE_PROFILE, UNAUTHORIZED -> "Sign in to Minecraft Java again.";
                    default -> "Java friends unavailable. Retrying…";
                };
        if (!Objects.equals(problem, error)) {
            problem = error;
            Friends.status = error == null ? "Java friends" : error;
        }
        if (error != null) {
            Friends.rows = List.of();
            Friends.HOST.permit(Set.of());
            if (Friends.HOST.temporary()) Friends.HOST.disable();
            return false;
        }

        Map<UUID, String> presence = new HashMap<>();
        for (var entry : social.getPresenceHandler().getLatestPresence().presence()) {
            if (entry.status() != PresenceStatus.OFFLINE) presence.put(entry.profileId(), "online");
        }
        List<Row> rows = new ArrayList<>();
        Set<UUID> allowed = new HashSet<>();
        for (var player : social.getFriends()) {
            if (mc.isBlocked(player.id())) continue;
            allowed.add(player.id());
            rows.add(row(player, "friend", presence.getOrDefault(player.id(), "offline")));
        }
        if (social.isAllowFriendRequests()) {
            for (var player : social.getIncomingRequests()) {
                if (!mc.isBlocked(player.id())) rows.add(row(player, "incoming", "offline"));
            }
        }
        for (var player : social.getOutgoingRequests()) {
            if (!mc.isBlocked(player.id())) rows.add(row(player, "sent", "offline"));
        }
        if (!rows.equals(Friends.rows)) Friends.rows = List.copyOf(rows);
        Friends.HOST.permit(allowed);
        return true;
    }

    private static Row row(PlayerSocialManager.PlayerData player, String relation, String state) {
        return new Row(player.id(), player.name(), relation, state, false, false);
    }

    static void clearSearch() {
        generation++;
        Friends.result = null;
    }

    static void act(Minecraft mc, String op, String name, UUID id, Executor executor) {
        if (busy) { Friends.status = "Please wait…"; return; }
        if (!refresh(mc) && !"search".equals(op)) { Friends.notice(problem); return; }
        if ("search".equals(op) || "add".equals(op)) {
            clearSearch();
            int request = generation;
            boolean invite = "add".equals(op);
            busy = invite;
            Friends.status = "Checking " + name + "…";
            CompletableFuture.supplyAsync(() -> mc.services().profileRepository().findProfileByName(name), executor)
                    .whenCompleteAsync((profile, failure) -> {
                        if (!invite && request != generation) return;
                        busy = false;
                        if (failure != null || profile.isEmpty()) { Friends.notice("Java player not found. Check the name or retry."); return; }
                        var player = profile.get();
                        if (!player.name().equalsIgnoreCase(name) || (id != null && !id.equals(player.id()))) {
                            Friends.notice("Username changed. Search again."); return;
                        }
                        if (player.id().equals(mc.getUser().getProfileId())) { Friends.notice("That is your profile."); return; }
                        if (mc.isBlocked(player.id())) { Friends.notice("Player blocked."); return; }
                        if (!invite) {
                            Friends.result = new Row(player.id(), player.name(), "found", "offline", false, false);
                            Friends.status = problem == null ? "Found " + player.name() : problem;
                        } else if (!refresh(mc)) Friends.notice(problem);
                        else if (Friends.rows.stream().anyMatch(r -> r.id().equals(player.id()))) Friends.notice("Check friends and pending requests.");
                        else run(mc, mc.getPlayerSocialManager().sendFriendRequest(player.name()), "Invite sent to " + player.name());
                    }, mc);
            return;
        }
        var player = Friends.rows.stream().filter(r -> r.id().equals(id)).findFirst().orElse(null);
        if (player == null) { Friends.notice("Request no longer available."); return; }
        var social = mc.getPlayerSocialManager();
        if ("accept".equals(op) && "incoming".equals(player.relation())) {
            run(mc, social.acceptIncomingFriendRequest(id), "Friends with " + name);
        } else if ("remove".equals(op)) {
            switch (player.relation()) {
                case "sent" -> run(mc, social.revokeOutgoingFriendRequest(id), "Cancelled invite to " + name);
                case "incoming" -> run(mc, social.declineIncomingFriendRequest(id), "Declined " + name);
                case "friend" -> run(mc, social.removeFriend(id), "Removed " + name);
            }
        }
    }

    private static void run(Minecraft mc, CompletableFuture<ResultCode> request, String success) {
        busy = true;
        clearSearch();
        Friends.status = "Updating Java friends…";
        request.whenCompleteAsync((result, failure) -> {
            busy = false;
            refresh(mc);
            if (failure != null || result == null) { Friends.notice("Could not update Java friends."); return; }
            Friends.notice(switch (result) {
                case SUCCESS -> success;
                case FORBIDDEN -> "Check both players’ Friends settings.";
                case TOO_MANY_REQUESTS -> "Please wait before trying again.";
                case UNKNOWN_PROFILE -> "Java player not found.";
                case UNAUTHORIZED -> "Sign in to Minecraft Java again.";
                default -> "Java friends unavailable. Try again.";
            });
        }, mc);
    }
}
