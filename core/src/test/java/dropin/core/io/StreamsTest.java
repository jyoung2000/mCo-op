package dropin.core.io;

import org.junit.jupiter.api.Test;

import java.io.ByteArrayInputStream;
import java.io.FilterInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.util.Arrays;

import static org.junit.jupiter.api.Assertions.assertArrayEquals;
import static org.junit.jupiter.api.Assertions.assertEquals;
import static org.junit.jupiter.api.Assertions.assertNotNull;
import static org.junit.jupiter.api.Assertions.assertThrows;

class StreamsTest {
    private static byte[] data(int n) {
        byte[] b = new byte[n];
        for (int i = 0; i < n; i++) {
            b[i] = (byte) (i * 31);
        }
        return b;
    }

    /** Hands out at most 3 bytes per read, as a socket or inflater may. */
    private static InputStream trickle(byte[] b) {
        return new FilterInputStream(new ByteArrayInputStream(b)) {
            @Override
            public int read(byte[] buf, int off, int len) throws IOException {
                return super.read(buf, off, Math.min(len, 3));
            }
        };
    }

    @Test
    void endOfStreamGivesAnEmptyArrayNotNull() throws IOException {
        InputStream in = new ByteArrayInputStream(new byte[0]);
        byte[] read = Streams.readUpTo(in, 100);
        assertNotNull(read);
        assertEquals(0, read.length);
        assertEquals(0, Streams.readAll(in).length);
    }

    @Test
    void readsInPiecesUpToTheLimitAndThenTheRest() throws IOException {
        byte[] all = data(20_000);
        InputStream in = trickle(all);
        assertArrayEquals(Arrays.copyOf(all, 8193), Streams.readUpTo(in, 8193));
        assertArrayEquals(Arrays.copyOfRange(all, 8193, 20_000), Streams.readUpTo(in, 1 << 20));
        assertEquals(0, Streams.readUpTo(in, 10).length);
    }

    @Test
    void readAllReadsEverythingAndZeroLimitReadsNothing() throws IOException {
        byte[] all = data(70_001);
        assertArrayEquals(all, Streams.readAll(trickle(all)));
        InputStream in = new ByteArrayInputStream(all);
        assertEquals(0, Streams.readUpTo(in, 0).length);
        assertEquals(all.length, in.available());
        assertThrows(IllegalArgumentException.class, () -> Streams.readUpTo(in, -1));
    }
}
