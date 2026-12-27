package dropin.mc.social;

import org.junit.jupiter.api.Test;
import java.io.*;
import java.util.*;
import java.util.concurrent.CompletableFuture;
import static org.junit.jupiter.api.Assertions.*;

class FriendBridgeTest {
    private String invoke(String json) throws Exception {
        var body = new ByteArrayOutputStream();
        var writer = new DataOutputStream(body);
        writer.writeInt(json.length());
        writer.writeBytes(json);
        var reply = new ByteArrayOutputStream();
        FriendBridge.serve(new ByteArrayInputStream(body.toByteArray()), reply, "session", request ->
            CompletableFuture.completedFuture(new FriendBridge.Reply("Host", UUID.randomUUID(),
                request.op(), true, List.of())));
        return reply.toString();
    }

    @Test void localCapabilityAndActionScope() throws Exception {
        assertTrue(invoke("{\"key\":\"other\",\"op\":\"list\"}").isEmpty());
        assertTrue(invoke("{\"key\":\"session\",\"op\":\"enable\"}").isEmpty());
        assertTrue(invoke("{\"key\":\"session\",\"op\":\"add\"}").isEmpty());
        assertTrue(invoke(" ".repeat(1025)).isEmpty());
        assertTrue(invoke("{\"key\":\"session\",\"op\":\"list\"}").contains("Host"));
        for (String op : List.of("add","accept")) {
            String command = """
                {"key":"session","op":"%s","name":"Alex","id":"%s","account":"%s"}
                """.formatted(op, UUID.randomUUID(), UUID.randomUUID());
            assertTrue(invoke(command).contains(op));
            assertTrue(invoke(command.replace("Alex", "/command")).isEmpty());
        }
    }
}
