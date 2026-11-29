package dropin.core.sync;

import dropin.core.ledger.LedgerEntry;

import java.io.IOException;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/**
 * The host's end of one sync connection (DESIGN 4.6): handshake, then serving the ledger, hash diffs
 * and records, and pushing checkpoints. Bulk data (diffs and records) is only served while the host
 * allows it for this connection (path policy).
 * <p>
 * {@link #onFrame} and {@link #onClosed} must be called one at a time; {@link #checkpoint} and
 * {@link #refresh} may be called from any thread.
 */
public final class SyncServerSession {
    private static final int LEDGER_BATCH = 500;
    private static final int DIFF_BATCH = 3000;

    /** What the session needs from the hosted world. */
    public interface Host {
        String worldId();

        byte[] auth();

        byte[] enc();

        /**
         * Held by the host while it changes its ledger and manifest and pushes the checkpoint, and by a
         * session while it reads them and sends the answer, so answers and checkpoints reach a client in
         * the order they were made.
         */
        Object lock();

        /** The newest checkpoint, or null before the first one. */
        LedgerEntry head();

        List<LedgerEntry> ledgerAfter(long seq);

        /** Region and file hashes (first diff level). */
        Map<String, String> top();

        /** Chunk hashes of one region (second diff level). */
        Map<String, String> chunks(String regionKey);

        /** The record's bytes as they are now, or null if there is no such record. */
        byte[] read(String key) throws IOException;

        /** Path policy: may diffs and records go to this peer right now? */
        boolean bulkAllowed(SyncServerSession session);

        /** Called before record bytes are sent: rate cap and "do not slow the game" pauses. */
        void throttle(SyncServerSession session, int bytes) throws InterruptedException;

        /** The peer reports that its copy is complete through this checkpoint. */
        void peerSynced(SyncServerSession session, long seq);

        /** The newest valid policy this host holds and its mod manifest, as {policyJson, manifestJson}; null if none. */
        default String[] policy() {
            return null;
        }

        /** A peer offers a policy. The host verifies it and adopts it only if it is newer than its own. */
        default void policyOffered(SyncServerSession session, String policyJson, String manifestJson) {
        }

        /** The member list this host knows, as JSON; null if it has none to share. */
        default String members() {
            return null;
        }

        /** A peer shares the member list it knows. */
        default void membersOffered(SyncServerSession session, String json) {
        }

        /** A frame of this connection could not be handled; the connection is closed right after this call. */
        default void sessionError(SyncServerSession session, Exception error) {
        }

        /** The jar of the host's current signed mod list with this SHA-512, or null. */
        default java.nio.file.Path modFile(String sha512) {
            return null;
        }

        /** The preserved branches this host holds (DESIGN 4.10); null if it keeps none. */
        default dropin.core.merge.BranchStore branches() {
            return null;
        }

        /** Whether this host wants a branch it does not hold yet (false if its ledger already merged it). */
        default boolean branchWanted(String head) {
            return false;
        }

        /** A member's branch arrived in full; it is passed on to the other members as a pending branch. */
        default void branchReceived(SyncServerSession session, String head) {
        }
    }

    private final Host host;
    private final Transport transport;
    private final SecureRandom random;
    private byte[] nonceC;
    private byte[] nonceS;
    private SecureChannel channel;
    private volatile boolean ready;
    private volatile boolean closed;
    private volatile boolean bulk;
    private volatile String playerUuid = "";
    private volatile long syncedSeq;
    private volatile long recordFrames;
    private volatile long recordBytes;
    private volatile long connectedAt;
    private volatile int peerHave;
    private volatile int peerTotal;

    private final BranchLink branchLink;

    public SyncServerSession(Host host, Transport transport, SecureRandom random) {
        this.host = host;
        this.transport = transport;
        this.random = random;
        this.branchLink = new BranchLink(new BranchLink.Env() {
            @Override
            public dropin.core.merge.BranchStore store() {
                return host.branches();
            }

            @Override
            public byte[] auth() {
                return host.auth();
            }

            @Override
            public boolean wanted(String head) {
                return host.branchWanted(head);
            }

            @Override
            public boolean bulk() {
                return bulk;
            }

            @Override
            public void send(Wire.Out message) {
                sendSealed(message);
            }

            @Override
            public void throttle(int bytes) throws InterruptedException {
                host.throttle(SyncServerSession.this, bytes);
            }

            @Override
            public void received(String head) {
                host.branchReceived(SyncServerSession.this, head);
            }
        });
    }

    /** Tells the peer about the pending branches this host holds that it was not told about yet (DESIGN 4.10). */
    public void offerBranches() {
        if (ready()) {
            branchLink.offer();
        }
    }

    public boolean ready() {
        return ready && !closed;
    }

    public String playerUuid() {
        return playerUuid;
    }

    /** The newest checkpoint the peer reported as fully applied. */
    public long syncedSeq() {
        return syncedSeq;
    }

    /** When this connection finished its handshake (epoch milliseconds; 0 before that). */
    public long connectedAt() {
        return connectedAt;
    }

    /** How much of the world the peer holds, as it last reported: 0 to 100. */
    public int peerPercent() {
        int total = peerTotal;
        return total <= 0 ? 0 : (int) Math.max(0, Math.min(100, peerHave * 100L / total));
    }

    /**
     * Tells the peer that this host is leaving and who takes over (DESIGN 4.9). Call with {@link Host#lock()}
     * held, after the final checkpoint was pushed.
     */
    public void handoff(String successorUuid, LedgerEntry finalEntry) {
        if (ready()) {
            sendSealed(new Wire.Out(Wire.HANDOFF).str(successorUuid).str(finalEntry.toJson()));
        }
    }

    /**
     * Tells the peer what this host knows about every member (DESIGN 4.9, crash): the list the members order
     * themselves by if this host vanishes. Not bulk data: it also goes over a relayed path.
     */
    public void peers(java.util.List<Election.Peer> peers) {
        if (ready()) {
            sendSealed(Election.write(new Wire.Out(Wire.PEERS), peers));
        }
    }

    /**
     * Asks the peer to send {@link Wire#SPEED_BYTES} bytes and times the answer, unless a test ran less than
     * {@code everyMs} ago or one is running. The result is {@link #uploadKBps()}.
     */
    public void speedTestIfDue(long everyMs) {
        long now = System.currentTimeMillis();
        if (!ready() || speedStarted != 0 || (speedAskedAt != 0 && now - speedAskedAt < everyMs)) {
            return;
        }
        speedAskedAt = now;
        speedGot = 0;
        speedStarted = System.nanoTime();
        sendSealed(new Wire.Out(Wire.SPEED_REQ).i32(Wire.SPEED_BYTES));
    }

    /** The peer's upload speed as last measured (KB/s); 0 before the first test finished. */
    public int uploadKBps() {
        return uploadKBps;
    }

    private volatile long speedAskedAt;
    private volatile long speedStarted;
    private volatile long speedGot;
    private volatile int uploadKBps;

    /** RECORD frames sent on this connection. */
    public long recordFrames() {
        return recordFrames;
    }

    public long recordBytes() {
        return recordBytes;
    }

    public void onFrame(byte[] frame) {
        if (closed) {
            return;
        }
        try {
            if (!ready) {
                handshake(new Wire.In(frame));
            } else {
                byte[] message;
                synchronized (this) {
                    message = channel.open(frame);
                }
                dispatch(new Wire.In(message));
            }
        } catch (IOException | GeneralSecurityException | RuntimeException e) {
            host.sessionError(this, e);
            close();
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
            close();
        }
    }

    public void onClosed() {
        closed = true;
        branchLink.closed();
    }

    public void close() {
        if (!closed) {
            closed = true;
            transport.close();
        }
    }

    /**
     * Pushes a new checkpoint. Call with {@link Host#lock()} held, after the ledger and manifest were
     * updated. The changed keys go along only when bulk is allowed and the list is short; otherwise
     * the peer is told to run a diff.
     */
    public void checkpoint(LedgerEntry entry, Map<String, String> changed) {
        if (!ready()) {
            return;
        }
        boolean listKeys = currentBulk() && changed.size() <= Wire.MAX_CHANGED_KEYS;
        sendSealed(new Wire.Out(Wire.CHECKPOINT).str(entry.toJson()).u8(listKeys ? 0 : 1)
                .map(listKeys ? changed : Map.of()));
    }

    /** Re-evaluates the path policy and tells the peer if it changed. */
    public void refresh() {
        if (ready()) {
            currentBulk();
        }
    }

    private boolean currentBulk() {
        boolean now = host.bulkAllowed(this);
        if (now != bulk) {
            bulk = now;
            sendHead();
            if (now) {
                branchLink.offer();
            }
        }
        return now;
    }

    private void handshake(Wire.In in) throws IOException {
        if (in.type == Wire.HELLO && nonceC == null) {
            int proto = in.i32();
            String worldId = in.str();
            playerUuid = in.str();
            byte[] nonce = in.bytes();
            if (proto != Wire.PROTO || !worldId.equals(host.worldId()) || nonce.length != SecureChannel.NONCE_LENGTH) {
                throw new IOException("Refused sync hello");
            }
            nonceC = nonce;
            nonceS = new byte[SecureChannel.NONCE_LENGTH];
            random.nextBytes(nonceS);
            transport.send(new Wire.Out(Wire.CHALLENGE).bytes(nonceS).toBytes());
        } else if (in.type == Wire.AUTH_C && nonceC != null) {
            byte[] proof = in.bytes();
            if (!MessageDigest.isEqual(proof, SecureChannel.proof(host.auth(), nonceC, nonceS, "c"))) {
                throw new IOException("Sync peer does not hold the world key");
            }
            synchronized (this) {
                transport.send(new Wire.Out(Wire.AUTH_S).bytes(SecureChannel.proof(host.auth(), nonceC, nonceS, "s")).toBytes());
                channel = new SecureChannel(host.enc(), nonceC, nonceS, false);
                connectedAt = System.currentTimeMillis();
                ready = true;
            }
            bulk = host.bulkAllowed(this);
            synchronized (host.lock()) {
                sendHead();
            }
        } else {
            throw new IOException("Unexpected handshake message " + in.type);
        }
    }

    private void dispatch(Wire.In in) throws IOException, InterruptedException {
        switch (in.type) {
            case Wire.HEAD -> {
                syncedSeq = in.i64();
                host.peerSynced(this, syncedSeq);
            }
            case Wire.LEDGER_REQ -> {
                long after = in.i64();
                synchronized (host.lock()) {
                    List<LedgerEntry> entries = host.ledgerAfter(after);
                    int from = 0;
                    do {
                        int to = Math.min(entries.size(), from + LEDGER_BATCH);
                        List<String> batch = new ArrayList<>(to - from);
                        for (LedgerEntry entry : entries.subList(from, to)) {
                            batch.add(entry.toJson());
                        }
                        sendSealed(new Wire.Out(Wire.LEDGER_RESP).u8(to < entries.size() ? 1 : 0).strs(batch));
                        from = to;
                    } while (from < entries.size());
                }
                branchLink.offer();
            }
            case Wire.BRANCH_PUSH -> branchLink.handle(in);
            case Wire.DIFF_REQ -> {
                List<String> regions = in.strs();
                if (!currentBulk()) {
                    sendHead();
                    return;
                }
                synchronized (host.lock()) {
                    Map<String, String> answer;
                    if (regions.isEmpty()) {
                        answer = host.top();
                    } else {
                        answer = new LinkedHashMap<>();
                        for (String region : regions) {
                            answer.putAll(host.chunks(region));
                        }
                    }
                    List<Map.Entry<String, String>> entries = new ArrayList<>(answer.entrySet());
                    int from = 0;
                    do {
                        int to = Math.min(entries.size(), from + DIFF_BATCH);
                        Map<String, String> batch = new LinkedHashMap<>();
                        for (Map.Entry<String, String> entry : entries.subList(from, to)) {
                            batch.put(entry.getKey(), entry.getValue());
                        }
                        sendSealed(new Wire.Out(Wire.DIFF_RESP).u8(to < entries.size() ? 1 : 0).map(batch));
                        from = to;
                    } while (from < entries.size());
                }
            }
            case Wire.GET -> {
                for (String key : in.strs()) {
                    if (closed) {
                        return;
                    }
                    if (!currentBulk()) {
                        sendHead();
                        return;
                    }
                    sendRecord(key);
                }
            }
            case Wire.POLICY_REQ -> {
                in.i64();
                // Always answered, also when the peer is not behind: it then knows this host has nothing newer.
                sendPolicy(true);
            }
            case Wire.POLICY -> host.policyOffered(this, in.str(), in.str());
            case Wire.MEMBERS -> {
                host.membersOffered(this, in.str());
                sendMembers();
            }
            case Wire.MOD_GET -> sendMod(in.str());
            case Wire.PROGRESS -> {
                peerHave = in.i32();
                peerTotal = in.i32();
            }
            case Wire.SPEED_DATA -> {
                boolean last = in.u8() != 0;
                speedGot += in.bytes().length;
                long started = speedStarted;
                if (last && started != 0) {
                    if (speedGot >= Wire.SPEED_BYTES) {
                        long nanos = Math.max(1, System.nanoTime() - started);
                        uploadKBps = (int) Math.max(1, Math.min(Integer.MAX_VALUE, speedGot * 1_000_000_000L / 1024 / nanos));
                    }
                    speedStarted = 0;
                }
            }
            case Wire.BYE -> close();
            default -> throw new IOException("Unexpected sync message " + in.type);
        }
    }

    /** Pushes the host's policy and mod manifest to the peer (after the host adopted a newer one). */
    public void sendPolicy() {
        sendPolicy(false);
    }

    private void sendPolicy(boolean evenIfNone) {
        String[] policy = host.policy();
        if (ready() && (policy != null || evenIfNone)) {
            sendSealed(new Wire.Out(Wire.POLICY).str(policy == null ? "" : policy[0]).str(policy == null ? "" : policy[1]));
        }
    }

    /** Pushes the member list this host knows to the peer. */
    public void sendMembers() {
        String members = host.members();
        if (ready() && members != null) {
            sendSealed(new Wire.Out(Wire.MEMBERS).str(members));
        }
    }

    /** Mod files are bulk data: they only go where records may go, and only files of the signed mod list. */
    private void sendMod(String sha512) throws IOException, InterruptedException {
        if (!currentBulk()) {
            sendSealed(new Wire.Out(Wire.MOD_DATA).str(sha512).u8(Wire.MOD_LAST | Wire.MOD_REFUSED).bytes(new byte[0]));
            return;
        }
        java.nio.file.Path file = host.modFile(sha512);
        if (file == null || !java.nio.file.Files.isRegularFile(file)) {
            sendSealed(new Wire.Out(Wire.MOD_DATA).str(sha512).u8(Wire.MOD_LAST | Wire.MOD_ABSENT).bytes(new byte[0]));
            return;
        }
        try (java.io.InputStream in = java.nio.file.Files.newInputStream(file)) {
            byte[] piece = dropin.core.io.Streams.readUpTo(in, Wire.PIECE);
            while (!closed) {
                byte[] next = dropin.core.io.Streams.readUpTo(in, Wire.PIECE);
                host.throttle(this, piece.length);
                modBytes += piece.length;
                sendSealed(new Wire.Out(Wire.MOD_DATA).str(sha512).u8(next.length == 0 ? Wire.MOD_LAST : 0).bytes(piece));
                if (next.length == 0) {
                    return;
                }
                piece = next;
            }
        }
    }

    /** Mod file bytes sent on this connection. */
    public long modBytes() {
        return modBytes;
    }

    private volatile long modBytes;

    private void sendRecord(String key) throws IOException, InterruptedException {
        byte[] bytes = host.read(key);
        if (bytes == null) {
            recordFrames++;
            sendSealed(new Wire.Out(Wire.RECORD).str(key).u8(Wire.RECORD_LAST | Wire.RECORD_ABSENT).bytes(new byte[0]));
            return;
        }
        int offset = 0;
        do {
            int length = Math.min(Wire.PIECE, bytes.length - offset);
            host.throttle(this, length);
            boolean last = offset + length >= bytes.length;
            recordFrames++;
            recordBytes += length;
            sendSealed(new Wire.Out(Wire.RECORD).str(key).u8(last ? Wire.RECORD_LAST : 0).bytes(bytes, offset, length));
            offset += length;
        } while (offset < bytes.length);
    }

    private void sendHead() {
        LedgerEntry head = host.head();
        sendSealed(new Wire.Out(Wire.HEAD).str(head == null ? "" : head.hash()).i64(head == null ? 0 : head.seq())
                .str(head == null ? "" : head.root()).u8(bulk ? 1 : 0));
    }

    private synchronized void sendSealed(Wire.Out message) {
        if (!closed && channel != null) {
            transport.send(channel.seal(message.toBytes()));
        }
    }
}
