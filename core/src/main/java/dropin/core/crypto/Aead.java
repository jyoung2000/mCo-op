package dropin.core.crypto;

import org.bouncycastle.crypto.InvalidCipherTextException;
import org.bouncycastle.crypto.modes.ChaCha20Poly1305;
import org.bouncycastle.crypto.params.AEADParameters;
import org.bouncycastle.crypto.params.KeyParameter;

import javax.crypto.AEADBadTagException;
import java.security.GeneralSecurityException;
import java.util.Arrays;

/**
 * ChaCha20-Poly1305 (RFC 8439). Key 32 bytes, nonce 12 bytes, tag 16 bytes appended to the ciphertext.
 *
 * <p>Forge 1.12.2 runs on Java 8, which has no ChaCha20-Poly1305 in the JDK (Java 11+), so this uses Bouncy Castle's
 * lightweight API (bundled, relocated, DESIGN §3 row 17); the bytes are the same as the JDK cipher's.
 */
public final class Aead {
    public static final int KEY_LEN = 32;
    public static final int NONCE_LEN = 12;
    public static final int TAG_LEN = 16;

    private Aead() {
    }

    public static byte[] seal(byte[] key, byte[] nonce, byte[] aad, byte[] plaintext) {
        try {
            return run(true, key, nonce, aad, plaintext);
        } catch (InvalidCipherTextException e) {
            throw new IllegalStateException(e);
        }
    }

    /** @throws GeneralSecurityException if the ciphertext, nonce, key or associated data do not match */
    public static byte[] open(byte[] key, byte[] nonce, byte[] aad, byte[] ciphertext) throws GeneralSecurityException {
        if (ciphertext.length < TAG_LEN) {
            throw new GeneralSecurityException("ciphertext shorter than the tag");
        }
        try {
            return run(false, key, nonce, aad, ciphertext);
        } catch (InvalidCipherTextException e) {
            AEADBadTagException bad = new AEADBadTagException("tag mismatch");
            bad.initCause(e);
            throw bad;
        }
    }

    private static byte[] run(boolean encrypt, byte[] key, byte[] nonce, byte[] aad, byte[] input)
            throws InvalidCipherTextException {
        if (key.length != KEY_LEN || nonce.length != NONCE_LEN) {
            throw new IllegalArgumentException("key must be 32 bytes and nonce 12 bytes");
        }
        ChaCha20Poly1305 cipher = new ChaCha20Poly1305();
        cipher.init(encrypt, new AEADParameters(new KeyParameter(key), TAG_LEN * 8, nonce,
                aad != null && aad.length > 0 ? aad : null));
        byte[] out = new byte[cipher.getOutputSize(input.length)];
        int n = cipher.processBytes(input, 0, input.length, out, 0);
        n += cipher.doFinal(out, n);
        return n == out.length ? out : Arrays.copyOf(out, n);
    }
}
