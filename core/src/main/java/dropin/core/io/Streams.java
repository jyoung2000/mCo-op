package dropin.core.io;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;

/**
 * {@code InputStream.readNBytes}/{@code readAllBytes} for Java 8 (Forge 1.12.2, DESIGN §3 row 17). JvmDowngrader's stub
 * for {@code readNBytes(int)} returns null instead of an empty array at the end of the stream, and allocates the whole
 * limit up front, so the code calls these instead.
 */
public final class Streams {
    private Streams() {
    }

    /** Reads until the end of the stream or until {@code max} bytes; never null, empty at the end of the stream. */
    public static byte[] readUpTo(InputStream in, int max) throws IOException {
        if (max < 0) {
            throw new IllegalArgumentException("max < 0");
        }
        ByteArrayOutputStream out = new ByteArrayOutputStream(Math.min(max, 8192));
        byte[] buffer = new byte[8192];
        int left = max;
        while (left > 0) {
            int n = in.read(buffer, 0, Math.min(buffer.length, left));
            if (n < 0) {
                break;
            }
            out.write(buffer, 0, n);
            left -= n;
        }
        return out.toByteArray();
    }

    /** Reads to the end of the stream. */
    public static byte[] readAll(InputStream in) throws IOException {
        return readUpTo(in, Integer.MAX_VALUE - 8);
    }
}
