package dropin.mc.client;

import com.mojang.blaze3d.platform.InputConstants;
import java.util.EnumMap;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.input.KeyEvent;
import net.minecraft.client.input.MouseButtonEvent;
import net.minecraft.network.chat.Component;

import static dropin.mc.client.HudLayout.*;

final class HudEditor extends Screen {
    private final HudLayout draft = ClientHud.copyForEditor();
    private final EnumMap<Widget, ClientHud.Box> boxes = new EnumMap<>(Widget.class);
    private Widget drag;
    private int dx, dy, page;
    private boolean top, binding, saveFailed;

    static void open() {
        net.minecraft.client.Minecraft.getInstance().gui.setScreen(new HudEditor());
    }

    private HudEditor() { super(Component.literal("MCo-op client tweaks")); }

    private int base() { return top ? 14 : height - 69; }

    private void control(int row, int col, int count, String name, Runnable action) {
        int span = Math.min(400, width-8);
        int x = (width-span)/2 + span*col/count;
        addRenderableWidget(Button.builder(Component.literal(name), b -> {
            binding = false;
            action.run();
            if (minecraft.gui.screen() == this) rebuildWidgets();
        }).bounds(x,base()+row*21,span/count-2,19).build());
    }

    @Override protected void init() {
        boxes.clear();
        drag = null;
        if (page % 3 == 0) {
            for (Widget w : Widget.values()) {
                if (w.ordinal()/8 != page/3) continue;
                Tile tile = draft.tiles.get(w);
                control(w.ordinal()%8/4,w.ordinal()%4,4,(tile.visible ? "§a+ " : "§7- ") + w.label,
                        () -> tile.visible = !tile.visible);
            }
        } else if (page == 1) {
            control(0,0,3,"Scale " + draft.scale + "%",() -> draft.scale = draft.scale == 175 ? 75 : draft.scale+25);
            control(0,1,3,NAMES[draft.color],() -> draft.color = (draft.color+1)%COLORS.length);
            control(0,2,3,"Panels " + (draft.background?"on":"off"),() -> draft.background = !draft.background);
            control(1,0,3,"Zoom " + (draft.zoom==1?"off":draft.zoom+"x"),() -> draft.zoom = draft.zoom==8 ? 1 : draft.zoom*2);
            control(1,1,3,binding?"Press A-Z":"Hold " + (char)('A'+draft.zoomKey-4),() -> binding = true);
            control(1,2,3,"Reset positions",() -> draft.tiles.forEach((w,t) -> { t.x=w.x; t.y=w.y; }));
        } else {
            control(0,0,2,"Crosshair: " + draft.shapeName(),() -> draft.shape=Shape.values()[(draft.shape.ordinal()+1)%Shape.values().length]);
            control(0,1,2,"Outline " + (draft.outline?"on":"off"),() -> draft.outline=!draft.outline);
            control(1,0,3,"Radius " + draft.size,() -> {
                draft.size=draft.size==10 ? 2 : draft.size+1;
                draft.gap=Math.min(draft.gap,draft.size-1);
            });
            control(1,1,3,"Gap " + draft.gap,() -> draft.gap=(draft.gap+1)%draft.size);
            control(1,2,3,NAMES[draft.color],() -> draft.color=(draft.color+1)%COLORS.length);
        }
        control(2,0,5,page%3==0?"HUD "+(page/3+1)+"/3":"Widgets",() -> page=page%3==0?(page+3)%9:0);
        control(2,1,5,"Style",() -> page=1);
        control(2,2,5,"Aim",() -> page=2);
        control(2,3,5,top?"Dock low":"Dock high",() -> top=!top);
        control(2,4,5,"§aSave",this::save);
    }

    private void save() {
        saveFailed = !ClientHud.save(minecraft,draft);
        if (!saveFailed) onClose();
    }

    @Override public boolean keyPressed(KeyEvent event) {
        if (binding) {
            if (event.key() >= InputConstants.KEY_A && event.key() <= InputConstants.KEY_Z) draft.zoomKey=event.key();
            binding=false;
            rebuildWidgets();
            return true;
        }
        if (event.key()==InputConstants.KEY_F7) { save(); return true; }
        return super.keyPressed(event);
    }

    @Override public boolean mouseClicked(MouseButtonEvent e, boolean twice) {
        if (super.mouseClicked(e,twice)) return true;
        if (e.button()!=1) return false;
        if (Math.abs(e.x()-width/2.0)<Math.min(204,width/2) && e.y()>=base()-14 && e.y()<base()+64) return false;
        for (var entry : boxes.entrySet()) {
            var box=entry.getValue();
            if (!box.contains(e.x(),e.y())) continue;
            drag=entry.getKey();
            dx=(int)e.x()-box.x();
            dy=(int)e.y()-box.y();
            return true;
        }
        return false;
    }

    @Override public boolean mouseDragged(MouseButtonEvent e, double x, double y) {
        if (drag==null || !boxes.containsKey(drag)) return super.mouseDragged(e,x,y);
        var box=boxes.get(drag);
        Tile tile=draft.tiles.get(drag);
        tile.x=fraction((int)e.x()-dx,width-box.width());
        tile.y=fraction((int)e.y()-dy,height-box.height());
        return true;
    }

    @Override public boolean mouseReleased(MouseButtonEvent e) {
        drag=null;
        return super.mouseReleased(e);
    }

    @Override public void extractBackground(GuiGraphicsExtractor g, int mx, int my, float a) {
        g.fill(0,0,width,height,0x55061018);
        for (int i=1;i<4;i++) {
            g.fill(width*i/4,0,width*i/4+1,height,0x33ffffff);
            g.fill(0,height*i/4,width,height*i/4+1,0x33ffffff);
        }
    }

    @Override public void extractRenderState(GuiGraphicsExtractor g, int mx, int my, float a) {
        if (minecraft.player==null) { onClose(); return; }
        boxes.clear();
        for (Widget w : Widget.values()) if (draft.tiles.get(w).visible)
            boxes.put(w,ClientHud.draw(g,draft,w,true));
        ClientHud.reticle(g,draft);
        g.nextStratum();
        int half=Math.min(204,width/2);
        g.fill(width/2-half,base()-14,width/2+half,base()+64,0xea101d25);
        g.fill(width/2-half,base()-14,width/2+half,base()-13,draft.accent());
        String tip = saveFailed ? "Save failed. Check config/mcoop-hud.json" : switch(page) {
            case 0,3,6 -> "HUD: next group  |  F7 save  |  Esc cancel";
            case 1 -> "Style & zoom  |  Choose a free letter";
            default -> "Aim  |  Preview at screen center";
        };
        g.centeredText(font,tip,width/2,base()-11,draft.accent());
        super.extractRenderState(g,mx,my,a);
    }
}
