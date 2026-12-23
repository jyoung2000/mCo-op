package dropin.mixin.mc;

import dropin.mc.DropIn;
import dropin.mc.menu.CoopWorldsScreen;
import net.minecraft.SharedConstants;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.Tooltip;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.TitleScreen;
import net.minecraft.network.chat.Component;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

/**
 * DESIGN 4.4: a "Co-op Worlds" button beside Singleplayer, laid out relative to the vanilla button
 * ({@code createNormalMenuOptions(int topPos, int spacing)} puts Singleplayer at {@code width / 2 - 100, topPos},
 * 200 wide). Leave space for the additional Test World button on development clients.
 * On a window too narrow for the label it shrinks to a small square with a tooltip.
 */
@Mixin(TitleScreen.class)
public abstract class TitleScreenMixin extends Screen {
    protected TitleScreenMixin(Component title) {
        super(title);
    }

    @Inject(method = "createNormalMenuOptions", at = @At("HEAD"))
    private void dropin$coopWorldsButton(int topPos, int spacing, CallbackInfoReturnable<Integer> cir) {
        int x = this.width / 2 + 104;
        if (SharedConstants.IS_RUNNING_IN_IDE) {
            x += 22; // Vanilla places a 20px Test World button 2px after Singleplayer.
        }
        int room = this.width - x - 4;
        int wanted = this.font.width(CoopWorldsScreen.TITLE) + 12;
        int width = room >= wanted ? Math.min(room, Math.max(wanted, 98)) : 20;
        Button.Builder builder = Button.builder(room >= wanted ? CoopWorldsScreen.TITLE : Component.literal("Co"),
                button -> this.minecraft.gui.setScreen(new CoopWorldsScreen(this)));
        builder.bounds(x, topPos, width, 20);
        if (room < wanted) {
            builder.tooltip(Tooltip.create(CoopWorldsScreen.TITLE));
        }
        this.addRenderableWidget(builder.build());
        DropIn.reportMenuReady();
    }
}
