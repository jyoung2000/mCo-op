package dropin.mc.client;

import com.google.gson.Gson;
import java.io.IOException;
import java.nio.file.*;
import static dropin.mc.client.HudLayout.*;

final class HudFile {
    private static final Gson JSON = new Gson();

    private static Path target(Path game) throws IOException {
        Path folder = game.resolve("config");
        Path file = folder.resolve("mcoop-hud.json");
        if (Files.isSymbolicLink(folder) || Files.isSymbolicLink(file)
                || (Files.exists(file) && (!Files.isRegularFile(file) || Files.size(file)>16384)))
            throw new IOException("Unsafe HUD path");
        return file;
    }

    static HudLayout load(Path game) throws IOException {
        Path file = target(game);
        if (Files.notExists(file)) return new HudLayout();
        HudLayout h;
        try { h = JSON.fromJson(Files.readString(file), HudLayout.class); }
        catch (RuntimeException ex) { throw new IOException("Invalid HUD data",ex); }
        if (h==null || h.shape==null || h.tiles==null || h.color<0 || h.color>=COLORS.length
                || h.size<2 || h.size>10 || h.gap<0 || h.gap>=h.size
                || h.scale<75 || h.scale>175 || h.scale%25!=0 || h.zoomKey<4 || h.zoomKey>29
                || !java.util.Set.of(1,2,4,8).contains(h.zoom)) throw new IOException("Invalid HUD settings");
        // Only complete original eight-widget layouts can migrate.
        if (h.tiles.size()==8 && h.tiles.keySet().containsAll(java.util.EnumSet.range(Widget.FPS,Widget.KEYS)))
            for (Widget w : java.util.EnumSet.range(Widget.DURABILITY,Widget.ARROWS)) h.tiles.put(w,new Tile(w));
        for (Widget w : Widget.values()) {
            Tile t = h.tiles.get(w);
            if (t==null || t.x<0 || t.x>1000 || t.y<0 || t.y>1000) throw new IOException("Invalid widget");
        }
        return h;
    }

    static void save(Path game, HudLayout h) throws IOException {
        Path file = target(game);
        Files.createDirectories(file.getParent());
        Path tmp = Files.createTempFile(file.getParent(),"mcoop-hud-", ".tmp");
        try {
            Files.writeString(tmp,JSON.toJson(h));
            Files.move(tmp,file,StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
        } finally { Files.deleteIfExists(tmp); }
    }
}
