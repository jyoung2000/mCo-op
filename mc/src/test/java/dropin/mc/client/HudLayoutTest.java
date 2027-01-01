package dropin.mc.client;

import org.junit.jupiter.api.Test;
import static dropin.mc.client.HudLayout.*;
import static org.junit.jupiter.api.Assertions.*;

class HudLayoutTest {
    @Test void storedLayout(@org.junit.jupiter.api.io.TempDir java.nio.file.Path folder) throws Exception {
        var hud = HudFile.load(folder);
        hud.tiles.get(Widget.FPS).visible = true;
        hud.tiles.get(Widget.FPS).x = 703;
        hud.shape = Shape.CORNERS;
        HudFile.save(folder,hud);
        var loaded = HudFile.load(folder);
        assertEquals(703,loaded.tiles.get(Widget.FPS).x);
        assertTrue(loaded.tiles.get(Widget.FPS).visible);
        assertEquals(Shape.CORNERS,loaded.shape);
        loaded.color = 19;
        HudFile.save(folder,loaded);
        org.junit.jupiter.api.Assertions.assertThrows(java.io.IOException.class,()->HudFile.load(folder));
    }

    @Test void defaultIsVanilla() {
        var layout = new HudLayout();
        assertEquals(1, layout.zoom);
        assertEquals(Shape.VANILLA, layout.shape);
        assertEquals(8, layout.tiles.size());
        assertTrue(layout.tiles.values().stream().noneMatch(tile -> tile.visible));
    }

    @Test void dragUsesFreeSpaceAndClampsAtEdges() {
        assertEquals(0, fraction(-100, 394));
        assertEquals(1000, fraction(400, 394));
        assertEquals(197, pixel(fraction(50, 100), 394));
        assertEquals(0, pixel(1000, -10));
        for (int room : new int[]{1, 240, 854, 1920, 3840}) {
            for (int x = 0; x <= room; x++) {
                int actual = pixel(fraction(x, room), room);
                assertTrue(actual >= 0 && actual <= room);
                assertTrue(Math.abs(x-actual) <= 2);
            }
        }
    }

    @Test void editDraftDoesNotMutateAppliedLayout() {
        var original = new HudLayout();
        original.tiles.get(Widget.XYZ).visible = true;
        original.zoom = 4;
        original.shape = Shape.RING;
        ClientHud.apply(original);
        try {
            var draft = ClientHud.copyForEditor();
            assertTrue(draft.tiles.get(Widget.XYZ).visible);
            assertEquals(4, draft.zoom);
            assertEquals(Shape.RING, draft.shape);
            draft.tiles.get(Widget.XYZ).visible = false;
            draft.tiles.get(Widget.XYZ).x = 900;
            assertTrue(original.tiles.get(Widget.XYZ).visible);
            assertEquals(Widget.XYZ.x, original.tiles.get(Widget.XYZ).x);
        } finally {
            ClientHud.apply(new HudLayout());
        }
    }
}
