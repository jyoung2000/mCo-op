package dropin.mc.client;

import java.util.EnumMap;
import java.util.Locale;

/** Positions are fractions of available space after subtracting each widget's scaled size. */
final class HudLayout {
    enum Widget {
        FPS("FPS", 8, 12), XYZ("Coordinates", 8, 100), DIRECTION("Direction", 8, 188),
        PING("Ping", 8, 276), ARMOR("Armor", 8, 364), CLOCK("Clock", 8, 452),
        CPS("Clicks/s", 8, 540), KEYS("Keystrokes", 8, 970),
        DURABILITY("Armor status", 992, 12),
        BLOCK("Block info", 992, 100),
        TARGET("Target HP", 992, 188),
        DEATH("Last death", 992, 276),
        EFFECTS("Potions", 992, 364),
        TOTEMS("Totems", 992, 452),
        ATTACK("Attack", 992, 540),
        TNT("TNT timer", 992, 628),
        COUNT("Item count", 500, 12),
        SPEED("Speed", 500, 100),
        SATURATION("Saturation", 500, 188),
        PLAYTIME("Playtime", 500, 276),
        MEMORY("Memory", 500, 364),
        PACK("Pack display", 500, 452),
        LIGHT("Light", 500, 540),
        ARROWS("Arrows", 500, 628);
        final String label;
        final int x, y;
        Widget(String label, int x, int y) { this.label = label; this.x = x; this.y = y; }
    }
    enum Shape { VANILLA, PLUS, DOT, RING, CORNERS }
    static final int[] COLORS = {0xff87ef95, 0xff65dcff, 0xffffcd58, 0xffff8797, 0xffca9fff, 0xffffffff};
    static final String[] NAMES = {"Mint","Aqua","Gold","Rose","Lilac","White"};
    static final class Tile {
        boolean visible;
        int x, y;
        Tile(Widget w) { x = w.x; y = w.y; }
    }
    final EnumMap<Widget,Tile> tiles = new EnumMap<>(Widget.class);
    Shape shape = Shape.VANILLA;
    int color, scale = 100, size = 4, gap = 1, zoom = 1, zoomKey = 29;
    boolean background = true, outline = true;

    HudLayout() { for (Widget w : Widget.values()) tiles.put(w, new Tile(w)); }
    int accent() { return COLORS[color]; }
    static int clamp(int n, int min, int max) { return Math.max(min, Math.min(max, n)); }
    static int pixel(int fraction, int room) { return Math.round(fraction * Math.max(0, room) / 1000f); }
    static int fraction(int pixel, int room) { return clamp(Math.round(pixel * 1000f / Math.max(1, room)), 0, 1000); }
    String shapeName() { return shape.name().toLowerCase(Locale.ROOT); }
}
