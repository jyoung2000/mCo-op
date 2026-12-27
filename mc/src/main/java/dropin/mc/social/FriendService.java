package dropin.mc.social;

import com.google.gson.Gson;
import com.google.gson.JsonObject;
import com.google.gson.JsonParser;
import net.minecraft.client.Minecraft;

import java.io.IOException;
import java.net.URI;
import java.net.http.HttpClient;
import java.net.http.HttpRequest;
import java.net.http.HttpResponse;
import java.security.SecureRandom;
import java.time.Duration;
import java.util.HexFormat;
import java.util.UUID;

/** Only used on the serial social worker. The Minecraft bearer token stays with authlib. */
final class FriendService {
    static final Gson GSON = new Gson();
    private final HttpClient http = HttpClient.newBuilder().connectTimeout(Duration.ofSeconds(6)).build();
    private final URI endpoint;
    private String token;

    FriendService(String url) {
        URI uri = URI.create(url);
        if (uri.getHost() == null || uri.getUserInfo() != null || uri.getQuery() != null
                || uri.getFragment() != null || !(uri.getScheme().equals("https")
                || ("http".equals(uri.getScheme()) && "127.0.0.1".equals(uri.getHost())))) {
            throw new IllegalArgumentException("Use HTTPS or loopback");
        }
        endpoint = uri.resolve("/v1");
    }

    JsonObject call(Minecraft mc, JsonObject body) throws Exception {
        if (token == null) {
            var user = mc.getUser();
            var login = action("challenge", user.getName(), null);
            String nonce = post(login).get("nonce").getAsString();
            if (!nonce.matches("[0-9a-f]{24}")) throw new IOException();
            byte[] random = new byte[8];
            new SecureRandom().nextBytes(random);
            String proof = nonce + HexFormat.of().formatHex(random);
            mc.services().sessionService().joinServer(user.getProfileId(), user.getAccessToken(), proof);
            login.addProperty("op", "login");
            login.addProperty("proof", proof);
            var reply = post(login);
            if (!user.getProfileId().toString().equals(reply.get("id").getAsString())) throw new IOException();
            token = reply.get("token").getAsString();
        }
        return post(body);
    }

    static JsonObject action(String op, String name, UUID id) {
        var body = new JsonObject();
        body.addProperty("op", op);
        body.addProperty("name", name);
        if (id != null) body.addProperty("id", id.toString());
        return body;
    }

    static final class Rejected extends IOException {
        Rejected(String message) { super(message); }
    }

    private JsonObject post(JsonObject body) throws Exception {
        var request = HttpRequest.newBuilder(endpoint).timeout(Duration.ofSeconds(10))
                .header("Content-Type", "application/json")
                .POST(HttpRequest.BodyPublishers.ofString(body.toString()));
        if (token != null) request.header("Authorization", "Bearer " + token);
        var result = http.send(request.build(), HttpResponse.BodyHandlers.ofString());
        if (result.statusCode() == 401) token = null;
        var json = JsonParser.parseString(result.body()).getAsJsonObject();
        if (json.has("error")) throw new Rejected(json.get("error").getAsString());
        if (result.statusCode() != 200) throw new IOException();
        return json;
    }
}
