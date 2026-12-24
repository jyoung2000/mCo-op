package dropin.mc.coop;

import dropin.mc.DropIn;
import dropin.mc.policy.WorldPolicy;

import java.io.IOException;
import java.io.OutputStream;
import java.net.InetAddress;
import java.net.NetworkInterface;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.Path;
import java.security.DigestInputStream;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.HexFormat;
import java.util.concurrent.TimeUnit;

/**
 * Geyser's client mixin starts it from IntegratedServer.publishServer and owns its shutdown.
 * This optional observer runs on the host-session worker, never on the render or server tick thread.
 * The native discovery helper is explicitly installed in the host profile, never synced from a world.
 */
final class BedrockBridge implements AutoCloseable {
    private static final String HELPER_SHA256 = "48f511bcdfca0fada0dd60a184092a270f95aad31ffc229380983f713f2a9cab";
    record Endpoint(int port, String address) {}
    private volatile Endpoint endpoint = new Endpoint(0, null);
    private Process discovery;
    private boolean attempted;
    private boolean warned;

    int port() { return endpoint.port(); }
    Endpoint endpoint() { return endpoint; }

    static boolean isBedrockPlayer(java.util.UUID id) {
        try {
            Class<?> api = Class.forName("org.geysermc.floodgate.api.FloodgateApi");
            Object instance = api.getMethod("getInstance").invoke(null);
            return instance != null && Boolean.TRUE.equals(
                    api.getMethod("isFloodgatePlayer", java.util.UUID.class).invoke(instance, id));
        } catch (ReflectiveOperationException | LinkageError | RuntimeException unavailable) {
            return false;
        }
    }

    void check(Object server, String lan) {
        int now;
        try {
            now = activePort(server);
        } catch (ClassNotFoundException missing) {
            now = -1;
        } catch (ReflectiveOperationException | LinkageError | RuntimeException e) {
            now = 0;
            if (!warned) {
                warned = true;
                DropIn.LOGGER.warn("Cannot check the optional Geyser bridge. Java hosting continues.", e);
            }
        }
        if (now != port()) {
            close();
            attempted = false;
        }
        // Cache a verified local endpoint on the host worker, including hosts without the Windows helper.
        String target = null;
        if (now > 0) {
            try {
                target = localTarget(lan, now);
            } catch (IOException | RuntimeException unavailable) {
                // The LAN list can still work without a suitable IPv4 address.
            }
        }
        endpoint = new Endpoint(now, target == null ? null : target.substring(0, target.lastIndexOf(':')));
        if (discovery != null && !discovery.isAlive()) {
            discovery = null;
            DropIn.LOGGER.warn("Bedrock discovery stopped. Direct LAN join may still work on port {}", now);
        }
        if (now <= 0 || attempted || !System.getProperty("os.name", "").startsWith("Windows")) return;
        attempted = true;
        try {
            Path dir = WorldPolicy.configDir().resolve("bedrock").toAbsolutePath().normalize();
            Path exe = dir.resolve("BedrockLanAdvertiser.exe");
            if (!Files.isRegularFile(exe, LinkOption.NOFOLLOW_LINKS)) return;
            if (!approved(exe)) {
                DropIn.LOGGER.warn("Bedrock discovery helper hash mismatch. Leaving it off.");
                return;
            }
            if (target == null) {
                DropIn.LOGGER.warn("No private LAN IPv4 address for Bedrock discovery.");
                return;
            }
            ProcessBuilder launch = new ProcessBuilder(exe.toString(), "--no-raknet", "--protocol", "builtin", target)
                    .directory(dir.toFile()).redirectErrorStream(true).redirectOutput(ProcessBuilder.Redirect.DISCARD);
            launch.environment().put("MCOOP_WATCH_STDIN", "1");
            discovery = launch.start();
            DropIn.LOGGER.info("Started local Bedrock LAN discovery for port {}", now);
        } catch (IOException | RuntimeException e) {
            DropIn.LOGGER.warn("Could not start Bedrock discovery. Direct LAN join may still work.", e);
        }
    }

    private static boolean approved(Path exe) throws IOException {
        try {
            MessageDigest digest = MessageDigest.getInstance("SHA-256");
            try (var input = new DigestInputStream(Files.newInputStream(exe), digest)) {
                input.transferTo(OutputStream.nullOutputStream());
            }
            return HELPER_SHA256.equals(HexFormat.of().formatHex(digest.digest()));
        } catch (NoSuchAlgorithmException e) {
            throw new IllegalStateException(e);
        }
    }

    static String localTarget(String lan, int port) throws IOException {
        int split = lan.lastIndexOf(':');
        if (split < 1 || port < 1 || port > 65535) return null;
        String literal = lan.substring(0, split);
        if (!literal.matches("[0-9]{1,3}([.][0-9]{1,3}){3}")) return null;
        InetAddress ip = InetAddress.getByName(literal);
        if (!ip.isSiteLocalAddress() || NetworkInterface.getByInetAddress(ip) == null) return null;
        return ip.getHostAddress() + ":" + port;
    }

    // Keep MCo-op loadable on Java-only profiles. Inspect the actual local server, Floodgate auth
    // and active built-in signaling channel, not a config file or an unrelated service on port 19132.
    static int activePort(Object server) throws ReflectiveOperationException {
        Class<?> platform = Class.forName("org.geysermc.geyser.platform.mod.GeyserModBootstrap");
        Object mod = platform.getMethod("getInstance").invoke(null);
        if (server == null || mod == null || platform.getMethod("getServer").invoke(mod) != server) return -1;
        Class<?> impl = Class.forName("org.geysermc.geyser.GeyserImpl");
        Object geyser = impl.getMethod("getInstance").invoke(null);
        if (geyser == null || !Boolean.TRUE.equals(impl.getMethod("isEnabled").invoke(geyser))) return -1;
        Object remote = impl.getMethod("defaultRemoteServer").invoke(geyser);
        Class<?> api = Class.forName("org.geysermc.geyser.api.network.RemoteServer");
        if (remote == null || !"FLOODGATE".equals(((Enum<?>) api.getMethod("authType").invoke(remote)).name())) return -1;
        Object net = impl.getMethod("getNetherNetServer").invoke(geyser);
        if (net == null) return -1;
        Object endpoints = net.getClass().getMethod("advertised").invoke(net);
        if (endpoints.getClass().getMethod("builtin").invoke(endpoints) == null) return -1;
        Object listener = impl.getMethod("bedrockListener").invoke(geyser);
        Class<?> listenerApi = Class.forName("org.geysermc.geyser.api.network.BedrockListener");
        int value = (int) listenerApi.getMethod("port").invoke(listener);
        return value > 0 && value <= 65535 ? value : -1;
    }

    @Override
    public void close() {
        endpoint = new Endpoint(0, null);
        if (discovery == null) return;
        Process process = discovery;
        discovery = null;
        try {
            process.getOutputStream().close();
            if (!process.waitFor(1500, TimeUnit.MILLISECONDS)) process.destroyForcibly();
        } catch (InterruptedException e) {
            process.destroyForcibly();
            Thread.currentThread().interrupt();
        } catch (IOException e) {
            process.destroyForcibly();
        }
    }
}
