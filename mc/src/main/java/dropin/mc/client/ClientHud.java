package dropin.mc.client;

import com.mojang.blaze3d.platform.InputConstants;
import java.time.LocalTime;
import net.minecraft.world.entity.EquipmentSlot;
import net.minecraft.world.entity.LivingEntity;
import net.minecraft.world.entity.item.PrimedTnt;
import net.minecraft.world.item.Items;
import net.minecraft.world.phys.BlockHitResult;
import net.minecraft.world.phys.EntityHitResult;
import net.minecraft.world.phys.HitResult;
import java.time.format.DateTimeFormatter;
import java.util.ArrayDeque;
import java.util.Locale;
import net.minecraft.client.KeyMapping;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphicsExtractor;

import static dropin.mc.client.HudLayout.*;

public final class ClientHud {
    private static final ArrayDeque<Long> left = new ArrayDeque<>(), right = new ArrayDeque<>();
    private static final DateTimeFormatter TIME = DateTimeFormatter.ofPattern("HH:mm");
    private static final String[] COMPASS = {"S","SW","W","NW","N","NE","E","SE"};
    private static HudLayout active = new HudLayout();
    private static boolean held, loaded, unreadable;

    static void loadOnce(Minecraft mc) {
        if (loaded) return;
        loaded = true;
        try { active = HudFile.load(mc.gameDirectory.toPath()); }
        catch (java.io.IOException | RuntimeException e) { unreadable = true; }
    }

    static boolean save(Minecraft mc,HudLayout draft) {
        if (unreadable) return false;
        try { HudFile.save(mc.gameDirectory.toPath(),draft); }
        catch (java.io.IOException | RuntimeException e) { return false; }
        apply(draft);
        return true;
    }

    private ClientHud() {}

    private static HudLayout settings() {
        return active;
    }

    static HudLayout copyForEditor() {
        HudLayout current = settings();
        HudLayout draft = new HudLayout();
        draft.shape=current.shape;
        draft.scale=current.scale;
        draft.color=current.color;
        draft.size=current.size;
        draft.gap=current.gap;
        draft.zoom=current.zoom;
        draft.zoomKey=current.zoomKey;
        draft.background=current.background;
        draft.outline=current.outline;
        current.tiles.forEach((w,t) -> {
            var d = draft.tiles.get(w);
            d.visible=t.visible;
            d.x=t.x;
            d.y=t.y;
        });
        return draft;
    }

    static void apply(HudLayout layout) { active = layout; }

    public static boolean key(long window, int action, int key) {
        Minecraft mc = Minecraft.getInstance();
        if (window == 0 || window != mc.getWindow().handle()) return false;
        loadOnce(mc);
        if (action == InputConstants.RELEASE && key == active.zoomKey) held = false;
        if (mc.player == null || mc.gui.screen() != null || mc.gui.overlay() != null) return false;
        if (key == InputConstants.KEY_F7 && action == InputConstants.PRESS) {
            held = false;
            HudEditor.open();
            return true;
        }
        HudLayout layout = settings();
        if (layout.zoom > 1 && key == layout.zoomKey && !mc.options.keyDebugModifier.isDown()) {
            held = action != InputConstants.RELEASE;
            return held;
        }
        return false;
    }

    public static int zoom() {
        if (!held) return 1;
        Minecraft mc = Minecraft.getInstance();
        if (mc.player == null || !mc.isWindowActive() || mc.gui.screen() != null || mc.gui.overlay() != null) {
            held = false;
            return 1;
        }
        return settings().zoom;
    }

    public static void click(int button) {
        Minecraft mc = Minecraft.getInstance();
        if (mc.player == null || mc.gui.screen() != null || (button != 1 && button != 3)
                || !settings().tiles.get(Widget.CPS).visible) return;
        var samples = button == 1 ? left : right;
        if (samples.size() >= 256) samples.removeFirst();
        samples.addLast(System.nanoTime());
    }

    private static int cps(ArrayDeque<Long> samples) {
        long cutoff = System.nanoTime() - 1_000_000_000L;
        while (!samples.isEmpty() && samples.getFirst() <= cutoff) samples.removeFirst();
        return samples.size();
    }

    public static void render(GuiGraphicsExtractor g) {
        loadOnce(Minecraft.getInstance());
        Minecraft mc = Minecraft.getInstance();
        if (mc.player == null || mc.gui.screen() != null || mc.gui.overlay() != null) return;
        HudLayout layout = settings();
        for (Widget w : Widget.values()) if (layout.tiles.get(w).visible) draw(g, layout, w, false);
    }

    private static final class Labels {
        private static final EquipmentSlot[] ARMOR_SLOTS = {EquipmentSlot.HEAD,EquipmentSlot.CHEST,EquipmentSlot.LEGS,EquipmentSlot.FEET};

        private static String label(Minecraft mc, Widget w) {
            var p = mc.player;
            return switch (w) {
                case FPS -> mc.getFps() + " FPS";
                case XYZ -> mc.showOnlyReducedInfo() ? "XYZ hidden" :
                    "XYZ  " + (int)Math.floor(p.getX()) + "  " + (int)Math.floor(p.getY()) + "  " + (int)Math.floor(p.getZ());
                case DIRECTION -> mc.showOnlyReducedInfo() ? "Facing hidden" : "Facing  " + COMPASS[Math.round(p.getYRot()/45f) & 7];
                case PING -> {
                    var info = mc.getConnection() == null ? null : mc.getConnection().getPlayerInfo(p.getUUID());
                    yield info == null ? "Ping  --" : "Ping  " + info.getLatency() + " ms";
                }
                case ARMOR -> "Armor  " + p.getArmorValue();
                case CLOCK -> LocalTime.now().format(TIME);
                case CPS -> "CPS  " + cps(left) + " / " + cps(right);
                case KEYS -> "";
                case DURABILITY -> {
                    var text = new StringBuilder("Armor");
                    for (var slot : ARMOR_SLOTS) {
                        var item = p.getItemBySlot(slot);
                        text.append("  ").append(item.isDamageableItem()
                                ? 100L*(item.getMaxDamage()-item.getDamageValue())/item.getMaxDamage()+"%" : "–");
                    }
                    yield text.toString();
                }
                case BLOCK -> mc.hitResult instanceof BlockHitResult b && b.getType()==HitResult.Type.BLOCK
                        ? "Block  "+p.level().getBlockState(b.getBlockPos()).getBlock().getName().getString(28) : "Block  –";
                case TARGET -> mc.hitResult instanceof EntityHitResult hit && hit.getEntity() instanceof LivingEntity mob
                        ? mob.getName().getString(20)+"  "+(int)Math.ceil(mob.getHealth())+"/"+(int)mob.getMaxHealth()+" HP" : "Target  –";
                case DEATH -> mc.showOnlyReducedInfo() ? "Death hidden" : p.getLastDeathLocation().map(d ->
                        "Death  "+d.pos().getX()+"  "+d.pos().getY()+"  "+d.pos().getZ()).orElse("Death  –");
                case EFFECTS -> {
                    var effects=p.getActiveEffects();
                    if(effects.isEmpty()) yield "Potions  –";
                    var effect=effects.stream().skip((System.nanoTime()/3_000_000_000L & Long.MAX_VALUE)%effects.size()).findFirst().orElseThrow();
                    int seconds=Math.max(0,effect.getDuration()/20);
                    yield effect.getEffect().value().getDisplayName().getString(22)+" "+(effect.isInfiniteDuration()?"∞":
                            seconds/60+":"+(seconds%60<10?"0":"")+seconds%60);
                }
                case TOTEMS -> "Totems  "+p.getInventory().countItem(Items.TOTEM_OF_UNDYING);
                case ATTACK -> "Attack  "+Math.round(p.getAttackStrengthScale(0)*100)+"%";
                case TNT -> {
                    int fuse=Integer.MAX_VALUE;
                    for (var t:p.level().getEntitiesOfClass(PrimedTnt.class,p.getBoundingBox().inflate(16)))
                        if (t.getFuse()<fuse && p.hasLineOfSight(t)) fuse=t.getFuse();
                    yield fuse==Integer.MAX_VALUE?"TNT  –":"TNT  "+Math.round(fuse/2f)/10f+"s";
                }
                case COUNT -> "Held item  "+(p.getMainHandItem().isEmpty()?0:p.getInventory().countItem(p.getMainHandItem().getItem()));
                case SPEED -> "Speed  "+Math.round(p.getDeltaMovement().horizontalDistance()*200)/10.0+" m/s";
                case SATURATION -> "Saturation  "+Math.round(p.getFoodData().getSaturationLevel()*10)/10f;
                case PLAYTIME -> "Session  "+java.lang.management.ManagementFactory.getRuntimeMXBean().getUptime()/60000+"m";
                case MEMORY -> "Heap  "+(Runtime.getRuntime().totalMemory()-Runtime.getRuntime().freeMemory())/1048576+" MB";
                case PACK -> "Pack  "+mc.getResourcePackRepository().getSelectedPacks().stream()
                        .filter(pack->pack.getId().startsWith("file/")).reduce((a,b)->b)
                        .map(pack->pack.getTitle().getString(26)).orElse("Default");
                case LIGHT -> mc.showOnlyReducedInfo() ? "Light hidden" : "Light  "+p.level().getMaxLocalRawBrightness(p.blockPosition());
                case ARROWS -> "Arrows  "+p.getInventory().countItem(Items.ARROW);
            };
        }
    }

    record Box(int x, int y, int width, int height) {
        boolean contains(double a, double b) { return a >= x && a < x+width && b >= y && b < y+height; }
    }

    static Box draw(GuiGraphicsExtractor g, HudLayout layout, Widget w, boolean editing) {
        Minecraft mc = Minecraft.getInstance();
        Tile tile = layout.tiles.get(w);
        String label = Labels.label(mc, w);
        int width = w == Widget.KEYS ? 68 : mc.font.width(label) + 13;
        int height = w == Widget.KEYS ? 63 : 15;
        float scale = Math.min(layout.scale / 100f, Math.min(g.guiWidth()/(float)width, g.guiHeight()/(float)height));
        int sw = Math.round(width*scale), sh = Math.round(height*scale);
        int x = pixel(tile.x, g.guiWidth()-sw), y = pixel(tile.y, g.guiHeight()-sh);
        g.pose().pushMatrix();
        g.pose().translate(x,y);
        g.pose().scale(scale,scale);
        if (w == Widget.KEYS) {
            var o = mc.options;
            cap(g, layout, o.keyUp, 23,0,22);
            cap(g, layout, o.keyLeft, 0,16,22);
            cap(g, layout, o.keyDown, 23,16,22);
            cap(g, layout, o.keyRight, 46,16,22);
            cap(g, layout, o.keyAttack, 0,32,33);
            cap(g, layout, o.keyUse, 34,32,34);
            cap(g, layout, o.keyJump, 0,48,68);
        } else {
            if (layout.background || editing) g.fill(0,0,width,height,0xb5101820);
            g.fill(0,0,2,height,layout.accent());
            g.text(mc.font,label,7,4,0xffffffff,true);
        }
        g.pose().popMatrix();
        return new Box(x,y,sw,sh);
    }

    private static void cap(GuiGraphicsExtractor g, HudLayout layout, KeyMapping key, int x, int y, int width) {
        var mc = Minecraft.getInstance();
        boolean down = key.isDown();
        if (down || layout.background) g.fill(x,y,x+width,y+15,down ? layout.accent() : 0xb5101820);
        String label = key.getTranslatedKeyMessage().getString().toUpperCase(Locale.ROOT);
        if (label.equals("LEFT BUTTON")) label = "LMB";
        if (label.equals("RIGHT BUTTON")) label = "RMB";
        while (label.length() > 1 && mc.font.width(label) > width-2)
            label = label.substring(0,label.offsetByCodePoints(label.length(),-1));
        g.text(mc.font,label,x+(width-mc.font.width(label))/2,y+4,down?0xff101820:0xffffffff,!down);
    }

    public static boolean crosshair(GuiGraphicsExtractor g) {
        if (Minecraft.getInstance().gui.screen() instanceof HudEditor) return true;
        HudLayout layout = settings();
        if (layout.shape == Shape.VANILLA) return false;
        reticle(g,layout);
        return true;
    }

    static void reticle(GuiGraphicsExtractor g, HudLayout layout) {
        int cx=g.guiWidth()/2, cy=g.guiHeight()/2;
        int r = layout.size, gap = layout.gap;
        for (int pass=layout.outline?1:0; pass>=0; pass--) {
            int color = pass==1 ? 0xee101010 : layout.accent();
            for (int y=-r; y<=r; y++) for (int x=-r; x<=r; x++) {
                int near=Math.min(Math.abs(x),Math.abs(y)), far=Math.max(Math.abs(x),Math.abs(y));
                boolean visible = switch (layout.shape) {
                    case DOT -> x*x+y*y <= (r/2)*(r/2);
                    case RING -> Math.round(Math.sqrt(x*x+y*y)) == r;
                    case CORNERS -> far==r && near>=gap;
                    case PLUS -> near==0 && far>=gap;
                    case VANILLA -> near==0;
                };
                if (visible) g.fill(cx+x-pass,cy+y-pass,cx+x+pass+1,cy+y+pass+1,color);
            }
        }
    }
}
