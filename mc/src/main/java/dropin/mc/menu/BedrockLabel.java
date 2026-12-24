package dropin.mc.menu;

import dropin.core.mods.BedrockSupport;
import dropin.core.pkarr.RendezvousRecord;
import dropin.mc.coop.HostSession;
import dropin.mc.policy.WorldPolicy;
import net.minecraft.ChatFormatting;
import net.minecraft.network.chat.Component;
import net.minecraft.network.chat.MutableComponent;

import java.util.Locale;
import java.util.Objects;

/** The first two labels describe installed content. The last describes this session only. */
final class BedrockLabel {
    private static final String KEY = "text.dropin_coop.cross.";
    private final String worldId;
    private final WorldPolicy.Held held;
    private final BedrockSupport.Estimate saved;
    private CoopStatus.Status last;
    private int lastPort;
    private boolean local;
    private Component summary;
    private Component tooltip;

    BedrockLabel(String worldId, WorldPolicy.Held held) {
        this.worldId = worldId;
        this.held = held;
        saved = held == null ? BedrockSupport.unknown(BedrockSupport.Reason.MISSING)
                : BedrockSupport.estimate(held.manifest(), held.policy().minecraftVersion(), held.policy().loader(),
                        !held.policy().datapacksEnabled().isEmpty());
    }

    private static MutableComponent text(String key, Object... args) {
        return Component.translatable(KEY + key, args);
    }

    private static String key(Enum<?> value) {
        return value.name().toLowerCase(Locale.ROOT);
    }

    private void update() {
        CoopStatus.Status status = CoopStatus.of(worldId);
        HostSession session = HostSession.current();
        boolean here = session != null && Objects.equals(session.world().worldId(), worldId);
        RendezvousRecord remote = !here && status.kind() == CoopStatus.Kind.PLAYING ? status.record() : null;
        int port = here ? session.bedrockPort() : remote == null ? 0 : remote.bedrockPort();
        if (last == status && lastPort == port && local == here) return;
        last = status;
        local = here;
        lastPort = port;
        var estimate = saved;
        if (remote != null && held != null && BedrockSupport.stale(held.version(), held.policy().modManifestHash(),
                remote.pv(), remote.mh())) estimate = BedrockSupport.unknown(BedrockSupport.Reason.STALE);
        String live = here || remote != null ? (port > 0 ? "lan" : port < 0 ? "off" : "unreported")
                : switch (status.kind()) {
                    case NOBODY -> "absent";
                    case LOOKING -> "looking";
                    default -> "unreported";
                };
        ChatFormatting color = switch (estimate.access()) {
            case LIKELY -> ChatFormatting.GREEN;
            case JAVA_ONLY -> ChatFormatting.RED;
            case CHECK -> ChatFormatting.GOLD;
            default -> ChatFormatting.GRAY;
        };
        summary = text("world." + key(estimate.world())).withStyle(ChatFormatting.WHITE)
                .append(Component.literal(" | ").withStyle(ChatFormatting.DARK_GRAY))
                .append(text("access." + key(estimate.access())).withStyle(color))
                .append(Component.literal(" | ").withStyle(ChatFormatting.DARK_GRAY))
                .append(text("live." + live).withStyle(port > 0 ? ChatFormatting.AQUA : ChatFormatting.GRAY));
        tooltip = text("why." + key(estimate.reason()), estimate.details()).append("\n")
                .append(text("help." + live, port).withStyle(ChatFormatting.GRAY));
    }

    Component summary() { update(); return summary; }
    Component tooltip() { update(); return tooltip; }
}
