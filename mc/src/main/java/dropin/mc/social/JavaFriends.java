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
            PairedFriends.clear();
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

    static CompletableFuture<FriendBridge.Reply> local(Minecraft mc, FriendBridge.Request request, Executor worker) {
        var reply = new CompletableFuture<FriendBridge.Reply>();
        mc.execute(() -> {
            if (reply.isDone()) return;
            var user = mc.getUser();
            var account = user.getProfileId();
            boolean ready = refresh(mc);
            java.util.function.Consumer<String> finish = message -> reply.complete(new FriendBridge.Reply(
                    user.getName(), account, message, ready, Friends.rows, PairedFriends.views()));
            if (!ready) finish.accept(problem);
            else if ("list".equals(request.op())) finish.accept("");
            else if (!account.equals(request.account())) finish.accept("Account changed. Refresh Friends.");
            else if ("accept".equals(request.op()) && Friends.rows.stream().noneMatch(r ->
                    "incoming".equals(r.relation()) && r.id().equals(request.id()) && r.name().equals(request.name())))
                finish.accept("Request no longer available.");
            else if (!Set.of("accept","add").contains(request.op())) {
                try { finish.accept(PairedFriends.act(mc, request)); }
                catch (Exception ex) { finish.accept("Could not complete this action. Refresh Friends."); }
            }
            else act(mc, request.op(), request.name(), request.id(), worker, finish);
        });
        return reply;
    }

    static void act(Minecraft mc, String op, String name, UUID id, Executor executor) {
        act(mc, op, name, id, executor, ignored -> {});
    }

    private static void act(Minecraft mc, String op, String name, UUID id, Executor executor,
                            java.util.function.Consumer<String> callback) {
        java.util.function.Consumer<String> done = text -> {
            Friends.notice(text);
            callback.accept(text);
        };
        if (busy) { callback.accept(Friends.status = "Please wait…"); return; }
        if (!refresh(mc) && !"search".equals(op)) { done.accept(problem); return; }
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
                        if (failure != null || profile.isEmpty()) { done.accept("Java player not found. Check the name or retry."); return; }
                        var player = profile.get();
                        if (!player.name().equalsIgnoreCase(name) || (id != null && !id.equals(player.id()))) {
                            done.accept("Username changed. Search again."); return;
                        }
                        if (player.id().equals(mc.getUser().getProfileId())) { done.accept("That is your profile."); return; }
                        if (mc.isBlocked(player.id())) { done.accept("Player blocked."); return; }
                        if (!invite) {
                            Friends.result = new Row(player.id(), player.name(), "found", "offline", false, false);
                            Friends.status = problem == null ? "Found " + player.name() : problem;
                        } else if (!refresh(mc)) done.accept(problem);
                        else if (Friends.rows.stream().anyMatch(r -> r.id().equals(player.id()))) done.accept("Check friends and pending requests.");
                        else run(mc, done, mc.getPlayerSocialManager().sendFriendRequest(player.name()), "Invite sent to " + player.name());
                    }, mc);
            return;
        }
        var player = Friends.rows.stream().filter(r -> r.id().equals(id)).findFirst().orElse(null);
        if (player == null) { done.accept("Request no longer available."); return; }
        var social = mc.getPlayerSocialManager();
        if ("accept".equals(op) && "incoming".equals(player.relation())) {
            run(mc, done, social.acceptIncomingFriendRequest(id), "Friends with " + name);
        } else if ("remove".equals(op)) {
            switch (player.relation()) {
                case "sent" -> run(mc, done, social.revokeOutgoingFriendRequest(id), "Cancelled invite to " + name);
                case "incoming" -> run(mc, done, social.declineIncomingFriendRequest(id), "Declined " + name);
                case "friend" -> run(mc, done, social.removeFriend(id), "Removed " + name);
            }
        }
    }

    private static void run(Minecraft mc, java.util.function.Consumer<String> done, CompletableFuture<ResultCode> request, String success) {
        busy = true;
        clearSearch();
        Friends.status = "Updating Java friends…";
        request.whenCompleteAsync((result, failure) -> {
            busy = false;
            refresh(mc);
            if (failure != null || result == null) { done.accept("Could not update Java friends."); return; }
            done.accept(switch (result) {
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
