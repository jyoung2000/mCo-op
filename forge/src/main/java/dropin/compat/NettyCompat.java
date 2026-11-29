package dropin.compat;

import io.netty.channel.Channel;
import io.netty.channel.ChannelHandlerContext;

import java.lang.reflect.Proxy;
import java.util.Locale;

/**
 * Stand-ins for the few Netty methods that netty-quic and iroh-java call but Minecraft 1.12.2's Netty 4.1.9 lacks.
 * The build rewrites those call sites in the upstream jars to these methods (DESIGN §3 row 17, NettyCompatRemap in
 * build-logic). This class is compiled for Java 8 and must stay free of Java 9+ API.
 */
public final class NettyCompat {
    private NettyCompat() {}

    // PlatformDependent.normalizedOs() / normalizedArch(), same results as Netty 4.1.130 for the platforms natives exist for
    public static String normalizedOs() {
        String v = normalize(System.getProperty("os.name", ""));
        if (v.startsWith("aix")) return "aix";
        if (v.startsWith("hpux")) return "hpux";
        if (v.startsWith("os400") && (v.length() <= 5 || !Character.isDigit(v.charAt(5)))) return "os400";
        if (v.startsWith("linux")) return "linux";
        if (v.startsWith("macosx") || v.startsWith("osx") || v.startsWith("darwin")) return "osx";
        if (v.startsWith("freebsd")) return "freebsd";
        if (v.startsWith("openbsd")) return "openbsd";
        if (v.startsWith("netbsd")) return "netbsd";
        if (v.startsWith("solaris") || v.startsWith("sunos")) return "sunos";
        if (v.startsWith("windows")) return "windows";
        return "unknown";
    }

    public static String normalizedArch() {
        String v = normalize(System.getProperty("os.arch", ""));
        if (v.matches("^(x8664|amd64|ia32e|em64t|x64)$")) return "x86_64";
        if (v.matches("^(x8632|x86|i[3-6]86|ia32|x32)$")) return "x86_32";
        if (v.matches("^(ia64|itanium64)$")) return "itanium_64";
        if (v.matches("^(sparc|sparc32)$")) return "sparc_32";
        if (v.matches("^(sparcv9|sparc64)$")) return "sparc_64";
        if (v.matches("^(arm|arm32)$")) return "arm_32";
        if ("aarch64".equals(v)) return "aarch_64";
        if ("riscv64".equals(v)) return "riscv64";
        if (v.matches("^(ppc|ppc32)$")) return "ppc_32";
        if ("ppc64".equals(v)) return "ppc_64";
        if ("ppc64le".equals(v)) return "ppcle_64";
        if ("s390".equals(v)) return "s390_32";
        if ("s390x".equals(v)) return "s390_64";
        if ("loongarch64".equals(v)) return "loongarch_64";
        return "unknown";
    }

    private static String normalize(String value) {
        return value.toLowerCase(Locale.US).replaceAll("[^a-z0-9]+", "");
    }

    // ObjectUtil.checkInRange(int, int, int, String)
    public static int checkInRange(int i, int start, int end, String name) {
        if (i < start || i > end) {
            throw new IllegalArgumentException(name + ": " + i + " (expected: " + start + "-" + end + ")");
        }
        return i;
    }

    /** Reflective handles, looked up on first use only (holder idiom) so the plain helpers never depend on them. */
    private static final class VoidPromise {
        static final java.lang.reflect.Constructor<?> CTOR;
        static {
            try {
                CTOR = Class.forName("io.netty.channel.VoidChannelPromise").getDeclaredConstructor(Channel.class, boolean.class);
                CTOR.setAccessible(true);
            } catch (ReflectiveOperationException e) {
                throw new ExceptionInInitializerError(e);
            }
        }
    }

    private static final class Pem {
        static final java.lang.reflect.Method TO_PRIVATE_KEY, TO_CERTS_FILE, TO_CERTS_STREAM;
        static {
            try {
                Class<?> ssl = io.netty.handler.ssl.SslContext.class;
                TO_PRIVATE_KEY = ssl.getDeclaredMethod("toPrivateKey", java.io.File.class, String.class);
                TO_CERTS_FILE = ssl.getDeclaredMethod("toX509Certificates", java.io.File.class);
                TO_CERTS_STREAM = ssl.getDeclaredMethod("toX509Certificates", java.io.InputStream.class);
                TO_PRIVATE_KEY.setAccessible(true);
                TO_CERTS_FILE.setAccessible(true);
                TO_CERTS_STREAM.setAccessible(true);
            } catch (ReflectiveOperationException e) {
                throw new ExceptionInInitializerError(e);
            }
        }
    }

    private static Object call(java.lang.reflect.Method m, Object... args) {
        try {
            return m.invoke(null, args);
        } catch (java.lang.reflect.InvocationTargetException e) {
            Throwable c = e.getCause();
            if (c instanceof RuntimeException) throw (RuntimeException) c;
            if (c instanceof Error) throw (Error) c;
            throw new RuntimeException(c);
        } catch (IllegalAccessException e) {
            throw new IllegalStateException(e);
        }
    }

    // new VoidChannelPromise(channel, fireException): the constructor is package-private in 4.1.9
    public static io.netty.channel.ChannelPromise voidPromise(Channel channel, boolean fireException) {
        try {
            return (io.netty.channel.ChannelPromise) VoidPromise.CTOR.newInstance(channel, fireException);
        } catch (ReflectiveOperationException e) {
            throw new IllegalStateException(e);
        }
    }

    // SslContext's static PEM helpers: package-private in 4.1.9
    public static java.security.PrivateKey toPrivateKey(java.io.File key, String password) {
        return (java.security.PrivateKey) call(Pem.TO_PRIVATE_KEY, key, password);
    }

    public static java.security.cert.X509Certificate[] toX509Certificates(java.io.File file) {
        return (java.security.cert.X509Certificate[]) call(Pem.TO_CERTS_FILE, file);
    }

    public static java.security.cert.X509Certificate[] toX509Certificates(java.io.InputStream in) {
        return (java.security.cert.X509Certificate[]) call(Pem.TO_CERTS_STREAM, in);
    }

    /**
     * For {@code new PendingWriteQueue(Channel)} (Netty 4.1.44+): 4.1.9 only has {@code PendingWriteQueue(ChannelHandlerContext)},
     * which reads only {@code channel()} and {@code executor()} from the context. This context answers those two from the channel.
     */
    public static ChannelHandlerContext channelContext(final Channel channel) {
        return (ChannelHandlerContext) Proxy.newProxyInstance(NettyCompat.class.getClassLoader(),
                new Class<?>[]{ChannelHandlerContext.class}, (proxy, method, args) -> {
                    switch (method.getName()) {
                        case "channel": return channel;
                        case "executor": return channel.eventLoop();
                        case "alloc": return channel.alloc();
                        case "hashCode": return System.identityHashCode(proxy);
                        case "equals": return proxy == args[0];
                        case "toString": return "NettyCompat.channelContext(" + channel + ")";
                        default: throw new UnsupportedOperationException("NettyCompat channel context: " + method);
                    }
                });
    }

    /**
     * {@code SslContext.buildTrustManagerFactory(X509Certificate[], TrustManagerFactory, String keyStoreType)} (Netty
     * 4.1.4x+; 4.1.9 has only the 2-argument form): a key store of the given type (default type if null) holding the
     * certificates, as Netty 4.1.130 builds it.
     */
    public static javax.net.ssl.TrustManagerFactory buildTrustManagerFactory(java.security.cert.X509Certificate[] certs,
            javax.net.ssl.TrustManagerFactory factory, String keyStoreType) throws java.security.NoSuchAlgorithmException,
            java.security.cert.CertificateException, java.security.KeyStoreException, java.io.IOException {
        java.security.KeyStore ks = java.security.KeyStore.getInstance(keyStoreType == null ? java.security.KeyStore.getDefaultType() : keyStoreType);
        ks.load(null, null);
        int i = 1;
        for (java.security.cert.X509Certificate cert : certs) {
            ks.setCertificateEntry(Integer.toString(i++), cert);
        }
        if (factory == null) {
            factory = javax.net.ssl.TrustManagerFactory.getInstance(javax.net.ssl.TrustManagerFactory.getDefaultAlgorithm());
        }
        factory.init(ks);
        return factory;
    }
}
