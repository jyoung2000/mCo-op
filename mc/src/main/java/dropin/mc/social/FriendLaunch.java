package dropin.mc.social;

import com.google.gson.JsonParser;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.Path;
import java.util.UUID;

/** A launcher hint can open a screen and prefill a search. It never authorizes an action. */
record FriendLaunch(String name, UUID id) {
    static FriendLaunch consume(Path game, long now) {
        Path config = game.resolve("config");
        Path directory = config.resolve("dropin");
        Path file = directory.resolve("open-friends.json");
        if (Files.isSymbolicLink(config) || Files.isSymbolicLink(directory)
                || !Files.isRegularFile(file, LinkOption.NOFOLLOW_LINKS)) return null;
        try {
            String text = Files.size(file) <= 512 ? Files.readString(file) : "";
            Files.delete(file);
            var json = JsonParser.parseString(text).getAsJsonObject();
            long issued = json.get("issued").getAsLong();
            if (issued > now || issued <= now - 600) return null;
            String name = json.get("name").getAsString();
            if (name.isEmpty()) return new FriendLaunch("", null);
            if (!name.matches("[A-Za-z0-9_]{1,16}")) return null;
            return new FriendLaunch(name, UUID.fromString(json.get("id").getAsString()));
        } catch (IOException | RuntimeException invalid) {
            return null;
        }
    }
}
