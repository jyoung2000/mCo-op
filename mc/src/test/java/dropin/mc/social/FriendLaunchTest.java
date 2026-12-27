package dropin.mc.social;

import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.io.TempDir;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.UUID;
import static org.junit.jupiter.api.Assertions.*;

class FriendLaunchTest {
    @TempDir Path game;

    private FriendLaunch read(String value) throws Exception {
        Path file = Files.createDirectories(game.resolve("config/dropin")).resolve("open-friends.json");
        Files.writeString(file, value);
        FriendLaunch hint = FriendLaunch.consume(game, 2000);
        assertFalse(Files.exists(file));
        assertNull(FriendLaunch.consume(game, 2000));
        return hint;
    }

    @Test void pendingAndUsername() throws Exception {
        assertEquals(new FriendLaunch("", null), read("{\"issued\":1999,\"name\":\"\",\"id\":null}"));
        UUID id = UUID.randomUUID();
        assertEquals(new FriendLaunch("Alex", id), read("{\"issued\":1401,\"name\":\"Alex\",\"id\":\"" + id + "\"}"));
    }

    @Test void expiredFutureMalformedAndOversized() throws Exception {
        assertNull(read("{\"issued\":1400,\"name\":\"\"}"));
        assertNull(read("{\"issued\":2001,\"name\":\"\"}"));
        assertNull(read("{\"issued\":2000,\"name\":\"/coop enable\"}"));
        assertNull(read("{\"issued\":2000,\"name\":\"Alex\",\"id\":\"bad\"}"));
        assertNull(read(" ".repeat(513)));
        assertNull(read("not JSON"));
    }
}
