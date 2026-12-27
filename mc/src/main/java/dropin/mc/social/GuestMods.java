package dropin.mc.social;

import dropin.core.crypto.WorldKeys;
import dropin.core.mods.*;
import dropin.core.pkarr.FriendLink.Activity;
import dropin.core.sync.SecureChannel;
import dropin.core.sync.Wire;
import dropin.mc.net.*;
import dropin.mc.policy.WorldPolicy;
import java.io.*;
import java.nio.ByteBuffer;
import java.nio.file.*;
import java.security.*;
import java.time.Duration;
import java.util.*;
import java.util.concurrent.*;
import java.util.function.Consumer;
import static java.nio.charset.StandardCharsets.UTF_8;

/** No member protocol, policy signing, world keys, filenames from requests or save reads. */
public final class GuestMods {
    private static final SecureRandom RANDOM = new SecureRandom();
    private static final int PIECE = 256 * 1024;
    private static final Semaphore SLOTS = new Semaphore(6);
    record Offer(WorldKeys keys, ModManifest manifest, Path directory) {}
    static volatile Map<String, Offer> available = Map.of();

    public static byte[] magic() {
        byte[] result = Wire.magic();
        result[result.length - 1] = 0x47;
        return result;
    }

    private static byte[] nonce() {
        byte[] part = new byte[SecureChannel.NONCE_LENGTH];
        RANDOM.nextBytes(part);
        return part;
    }

    public static SyncPipe accept() {
        if (available.isEmpty() || !SLOTS.tryAcquire()) return null;
        var pipe = new SyncPipe("MCo-op guest mods");
        var authenticated = new java.util.concurrent.atomic.AtomicBoolean();
        pipe.endpoint(new SyncPipe.Endpoint() {
            Offer offer;
            byte[] client, server;
            SecureChannel secure;
            long remaining;
            public void onClosed() { SLOTS.release(); }
            public void onFrame(byte[] frame) {
                try {
                    if (offer == null) {
                        if (frame.length != 48) throw new IOException();
                        offer = available.get(HexFormat.of().formatHex(frame, 0, 32));
                        if (offer == null) throw new IOException();
                        client = Arrays.copyOfRange(frame, 32, 48);
                        server = nonce();
                        pipe.send(server);
                        return;
                    }
                    if (!available.containsValue(offer)) throw new IOException();
                    if (secure == null) {
                        if (!MessageDigest.isEqual(frame, SecureChannel.proof(offer.keys.auth(),client,server,"c")))
                            throw new IOException();
                        secure = new SecureChannel(offer.keys.enc(),client,server,false);
                        authenticated.set(true);
                        remaining = offer.manifest.totalBytes();
                        pipe.send(secure.seal(offer.manifest.toJson().getBytes(UTF_8)));
                        return;
                    }
                    byte[] request = secure.open(frame);
                    if (request.length != 72) throw new IOException();
                    var entry = offer.manifest.bySha512(HexFormat.of().formatHex(request,0,64));
                    long offset = ByteBuffer.wrap(request,64,8).getLong();
                    if (entry == null || offset < 0 || offset >= entry.size() || offset % PIECE != 0) throw new IOException();
                    if (!PathPolicy.bulkAllowed(pipe.channel())) {
                        pipe.send(secure.seal(new byte[0]));
                        return;
                    }
                    int length = (int)Math.min(PIECE,entry.size()-offset);
                    if ((remaining -= length) < 0) throw new IOException();
                    var file = offer.directory.resolve(entry.path());
                    try (var input = Files.newByteChannel(file, StandardOpenOption.READ, LinkOption.NOFOLLOW_LINKS)) {
                        if (input.size() != entry.size()) throw new IOException();
                        input.position(offset);
                        var buffer = ByteBuffer.allocate(length);
                        while (buffer.hasRemaining()) if (input.read(buffer) < 0) throw new EOFException();
                        pipe.send(secure.seal(buffer.array()));
                    }
                } catch (Exception invalid) { pipe.close(); }
            }
        });
        CompletableFuture.delayedExecutor(15,TimeUnit.SECONDS).execute(() -> {
            if (!authenticated.get()) pipe.close();
        });
        CompletableFuture.delayedExecutor(30,TimeUnit.MINUTES).execute(pipe::close);
        return pipe;
    }

    private static final class Receiver implements SyncPipe.Endpoint {
        final SyncPipe pipe = new SyncPipe("MCo-op mod download");
        final BlockingQueue<byte[]> queue = new ArrayBlockingQueue<>(2);
        Receiver() { pipe.endpoint(this); }
        public void onFrame(byte[] frame) { if (!queue.offer(frame)) pipe.close(); }
        public void onClosed() { queue.offer(new byte[0]); }
        byte[] read() throws Exception {
            var data = queue.poll(35,TimeUnit.SECONDS);
            if (data == null || data.length == 0) throw new IOException("Host disconnected. Try Join again.");
            return data;
        }
    }

    static ModManifest fetch(Activity activity, WorldKeys keys, ModManifest local, Consumer<String> progress) throws Exception {
        var client = new Receiver();
        try {
            SyncConnector.connect(activity.address(), client.pipe, magic());
            byte[] first = nonce();
            client.pipe.send(ByteBuffer.allocate(48).put(keys.sigPublicKey()).put(first).array());
            byte[] second = client.read();
            if (second.length != SecureChannel.NONCE_LENGTH) throw new IOException("Invalid host reply.");
            client.pipe.send(SecureChannel.proof(keys.auth(),first,second,"c"));
            var secure = new SecureChannel(keys.enc(),first,second,true);
            var manifest = ModManifest.fromJson(new String(secure.open(client.read()), UTF_8));
            manifest.validate(WorldPolicy.limits());
            if (!manifest.hash().equals(activity.mods())) throw new IOException("Host mods changed. Refresh Friends.");
            var store = WorldPolicy.store();
            var api = new ModrinthClient(ModrinthClient.PRODUCTION,"MCo-op/0.1.7",Duration.ofSeconds(10));
            Map<String,ModrinthClient.Hit> hits;
            try {
                hits = api.lookup(manifest.files().stream().map(ModManifest.Entry::sha512)
                    .filter(hash -> local.bySha512(hash) == null).toList());
            } catch (IOException unavailable) { hits = Map.of(); }
            int index = 0;
            for (var file : manifest.files()) {
                progress.accept("Verifying " + (++index) + "/" + manifest.files().size() + " • " + file.path());
                if (store.has(file.sha512())) continue;
                var existing = local.bySha512(file.sha512());
                if (existing != null) {
                    store.put(WorldPolicy.modsDir().resolve(existing.path()), file);
                    continue;
                }
                var hit = hits.get(file.sha512());
                if (hit != null && hit.url().startsWith("https://cdn.modrinth.com/")) {
                    try (var incoming = store.receive(file)) {
                        api.download(hit.url(), incoming);
                        incoming.commit();
                        continue;
                    } catch (IOException unavailable) { /* try the authenticated host */ }
                }
                try (var incoming = store.receive(file)) {
                    for (long offset = 0; offset < file.size(); offset += PIECE) {
                        client.pipe.send(secure.seal(ByteBuffer.allocate(72)
                                .put(HexFormat.of().parseHex(file.sha512())).putLong(offset).array()));
                        byte[] data = secure.open(client.read());
                        if (data.length == 0) throw new IOException("Host-only mod needs a direct connection or host relay opt-in.");
                        if (data.length != Math.min(PIECE,file.size()-offset)) throw new IOException("Incomplete mod.");
                        incoming.write(data,0,data.length);
                    }
                    incoming.commit();
                }
            }
            return manifest;
        } finally { client.pipe.close(); }
    }
}
