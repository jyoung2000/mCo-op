package dropin.core.crypto;

import org.bouncycastle.crypto.params.Ed25519PrivateKeyParameters;
import org.bouncycastle.crypto.params.Ed25519PublicKeyParameters;
import org.bouncycastle.crypto.signers.Ed25519Signer;

import java.security.KeyPair;
import java.security.PrivateKey;
import java.security.PublicKey;
import java.util.Arrays;

/**
 * Ed25519 (RFC 8032): key pair from a 32-byte seed, raw 32-byte public keys, sign, verify.
 *
 * <p>Forge 1.12.2 runs on Java 8, which has no Ed25519 in the JDK (Java 15+), so this uses Bouncy Castle's lightweight
 * API (bundled, relocated, DESIGN §3 row 17). Ed25519 is deterministic: the same seed and message give the same key
 * and signature bytes as the JDK implementation the other ports use.
 */
public final class Ed25519 {
    public static final int SEED_LEN = 32;
    public static final int PUBLIC_KEY_LEN = 32;
    public static final int SIGNATURE_LEN = 64;

    private Ed25519() {
    }

    /** A key held as its raw RFC 8032 bytes (the seed of a private key, the encoded point of a public key). */
    private abstract static class RawKey implements java.security.Key {
        private static final long serialVersionUID = 1L;
        private final byte[] raw;

        RawKey(byte[] raw) {
            this.raw = raw.clone();
        }

        byte[] raw() {
            return raw.clone();
        }

        @Override
        public String getAlgorithm() {
            return "Ed25519";
        }

        @Override
        public String getFormat() {
            return "RAW";
        }

        @Override
        public byte[] getEncoded() {
            return raw.clone();
        }

        @Override
        public boolean equals(Object o) {
            return o != null && o.getClass() == getClass() && Arrays.equals(raw, ((RawKey) o).raw);
        }

        @Override
        public int hashCode() {
            return Arrays.hashCode(raw);
        }
    }

    private static final class RawPublicKey extends RawKey implements PublicKey {
        private static final long serialVersionUID = 1L;

        RawPublicKey(byte[] raw) {
            super(raw);
        }
    }

    private static final class RawPrivateKey extends RawKey implements PrivateKey {
        private static final long serialVersionUID = 1L;

        RawPrivateKey(byte[] seed) {
            super(seed);
        }

        @Override
        public String toString() {
            return "Ed25519 private key";
        }
    }

    public static KeyPair keyPairFromSeed(byte[] seed) {
        if (seed.length != SEED_LEN) {
            throw new IllegalArgumentException("seed must be " + SEED_LEN + " bytes");
        }
        Ed25519PrivateKeyParameters priv = new Ed25519PrivateKeyParameters(seed, 0);
        return new KeyPair(new RawPublicKey(priv.generatePublicKey().getEncoded()), new RawPrivateKey(seed));
    }

    /** RFC 8032 encoding: y little-endian, top bit = sign of x. */
    public static byte[] publicKeyBytes(PublicKey key) {
        if (!(key instanceof RawPublicKey)) {
            throw new IllegalArgumentException("not an Ed25519 public key from this class: " + key);
        }
        return ((RawPublicKey) key).raw();
    }

    public static PublicKey publicKeyFromBytes(byte[] raw) {
        if (raw.length != PUBLIC_KEY_LEN) {
            throw new IllegalArgumentException("public key must be " + PUBLIC_KEY_LEN + " bytes");
        }
        if (!org.bouncycastle.math.ec.rfc8032.Ed25519.validatePublicKeyPartial(raw, 0)) {
            throw new IllegalArgumentException("not an Ed25519 public key");
        }
        return new RawPublicKey(raw);
    }

    public static byte[] sign(PrivateKey key, byte[] message) {
        if (!(key instanceof RawPrivateKey)) {
            throw new IllegalArgumentException("not an Ed25519 private key from this class");
        }
        Ed25519Signer signer = new Ed25519Signer();
        signer.init(true, new Ed25519PrivateKeyParameters(((RawPrivateKey) key).raw(), 0));
        signer.update(message, 0, message.length);
        return signer.generateSignature();
    }

    /** False for a wrong signature, a malformed signature or a malformed key. Never throws for bad input. */
    public static boolean verify(byte[] publicKey, byte[] message, byte[] sig) {
        if (sig == null || sig.length != SIGNATURE_LEN || publicKey == null || publicKey.length != PUBLIC_KEY_LEN
                || message == null) {
            return false;
        }
        try {
            if (!org.bouncycastle.math.ec.rfc8032.Ed25519.validatePublicKeyPartial(publicKey, 0)) {
                return false;
            }
            Ed25519Signer verifier = new Ed25519Signer();
            verifier.init(false, new Ed25519PublicKeyParameters(publicKey, 0));
            verifier.update(message, 0, message.length);
            return verifier.verifySignature(sig);
        } catch (RuntimeException e) {
            return false;
        }
    }
}
