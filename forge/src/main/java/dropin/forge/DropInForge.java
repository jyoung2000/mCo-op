package dropin.forge;

import dropin.mc.DropIn;
import dropin.tunnel.E4mcClient;
import net.minecraftforge.fml.common.Mod;
import net.minecraftforge.fml.common.event.FMLServerStartingEvent;

/**
 * Forge 1.12.2 entry point. The version comes from {@code mcmod.info}. {@code DropIn.init()} runs at construction,
 * as the 26.x loader entry classes did. netty-quic needs no bootstrap here: Forge's LaunchClassLoader loads
 * {@code io.netty.*} from every class path entry, the mod jar included (DESIGN §3 row 17).
 */
@Mod(modid = E4mcClient.MOD_ID, name = "MCo-op", useMetadata = true, acceptedMinecraftVersions = "[1.12.2]")
public class DropInForge {
    public DropInForge() {
        DropIn.init();
    }

    @Mod.EventHandler
    public void onServerStarting(FMLServerStartingEvent event) {
        E4mcClient.registerCommands(event.getServer(), event::registerServerCommand);
        DropIn.registerServerCommands(event.getServer(), event::registerServerCommand);
    }
}
