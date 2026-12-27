package dropin.mc.social;

import com.google.gson.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.security.*;
import java.util.*;
import java.util.concurrent.*;
import java.util.function.Function;

/** Windows local-user discovery. Never place a capability in an exportable game profile. */
final class FriendBridge {
    private static boolean started;
    private static final Gson JSON = new Gson();
    record Endpoint(String folder, int port, String key) {}
    record Request(String key, String op, UUID account, String name, UUID id, String value) {}
    record Reply(String user, UUID account, String message, boolean ready, List<Friends.Row> rows,
                 List<PairedFriends.View> activity) {
        Reply(String user, UUID account, String message, boolean ready, List<Friends.Row> rows) {
            this(user,account,message,ready,rows,List.of());
        }
    }

    static void start(Path game, Function<Request, CompletableFuture<Reply>> handler) {
        if (started) return;
        started = true;
        String local = System.getenv("LOCALAPPDATA");
        if (local == null || File.separatorChar != '\\') return;
        Thread.ofPlatform().daemon().name("MCo-op local friends").start(() -> {
            Path directory = Path.of(local, "MCo-op-Friends");
            Path marker = directory.resolve(ProcessHandle.current().pid() + ".json");
            try (var socket = new ServerSocket(0, 8, InetAddress.getByName("127.0.0.1"))) {
                Files.createDirectories(directory);
                if (Files.isSymbolicLink(directory)) return;
                byte[] random = new byte[32];
                new SecureRandom().nextBytes(random);
                String key = HexFormat.of().formatHex(random);
                var endpoint = new Endpoint(game.toAbsolutePath().normalize().toString(), socket.getLocalPort(), key);
                var temp = Files.createTempFile(directory, "session-", ".tmp");
                Files.writeString(temp, JSON.toJson(endpoint));
                Files.move(temp, marker, StandardCopyOption.REPLACE_EXISTING);
                marker.toFile().deleteOnExit();
                while (!socket.isClosed()) {
                    try (var client = socket.accept()) {
                        client.setSoTimeout(1500);
                        serve(client.getInputStream(), client.getOutputStream(), key, handler);
                    } catch (Exception ignored) {
                        // Reject incomplete, unauthenticated or expired requests without logging secrets.
                    }
                }
            } catch (IOException | SecurityException unavailable) {
                // In-game Friends remains usable if local discovery is unavailable.
            }
        });
    }

    static void serve(InputStream input, OutputStream output, String key,
                      Function<Request, CompletableFuture<Reply>> handler) throws Exception {
        var data = new DataInputStream(input);
        int size = data.readInt();
        if (size <= 0 || size > 1024) return;
        byte[] bytes = new byte[size];
        data.readFully(bytes);
        Request request = JSON.fromJson(new String(bytes, StandardCharsets.UTF_8), Request.class);
        if (request == null || request.key == null || !MessageDigest.isEqual(
                key.getBytes(StandardCharsets.UTF_8), request.key.getBytes(StandardCharsets.UTF_8))) return;
        if (!"list".equals(request.op) && (!Set.of("add","accept","pair","paste","copy","unlink","ask","allow","join","download").contains(request.op)
                || request.id == null || request.account == null || request.name == null
                || !request.name.matches("[A-Za-z0-9_]{1,16}"))) return;
        var result = handler.apply(request).orTimeout(20, TimeUnit.SECONDS).get();
        output.write(JSON.toJson(result).getBytes(StandardCharsets.UTF_8));
        output.flush();
    }
}
