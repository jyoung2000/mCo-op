package dropin.forge;

import dropin.tunnel.Agnos;
import dropin.tunnel.E4mcClient;
import net.minecraftforge.fml.common.Loader;
import net.minecraftforge.fml.common.ModContainer;
import net.minecraftforge.fml.relauncher.FMLLaunchHandler;

import java.io.File;
import java.net.URISyntaxException;
import java.nio.file.Path;

public class ForgePlatform implements Agnos.Platform {
    @Override
    public String loaderName() {
        return "forge";
    }

    @Override
    public boolean isClient() {
        return FMLLaunchHandler.side().isClient();
    }

    @Override
    public Path configDir() {
        File dir = Loader.instance().getConfigDir();
        if (dir == null) {
            // Mods can be constructed before Loader has set its config folder; FML's own game folder is known by then
            // (FMLInjectionData.data()[6] is minecraftHome, what Loader.initializeLoader builds "config" from).
            dir = new File((File) net.minecraftforge.fml.relauncher.FMLInjectionData.data()[6], "config");
        }
        return dir.toPath();
    }

    @Override
    public Path jarPath() {
        ModContainer container = Loader.instance().getIndexedModList().get(E4mcClient.MOD_ID);
        if (container != null && container.getSource() != null) {
            return container.getSource().toPath();
        }
        try {
            return new File(ForgePlatform.class.getProtectionDomain().getCodeSource().getLocation().toURI()).toPath();
        } catch (URISyntaxException e) {
            throw new IllegalStateException(e);
        }
    }

    @Override
    public boolean isDevelopmentEnvironment() {
        // FML sets this blackboard entry in a deobfuscated (development) environment only
        Object deobf = net.minecraft.launchwrapper.Launch.blackboard == null ? null
                : net.minecraft.launchwrapper.Launch.blackboard.get("fml.deobfuscatedEnvironment");
        return Boolean.TRUE.equals(deobf);
    }
}
