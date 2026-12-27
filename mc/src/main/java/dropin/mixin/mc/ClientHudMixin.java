package dropin.mixin.mc;

import com.mojang.renderpearl.api.pipeline.RenderPipeline;
import dropin.mc.client.ClientHud;
import net.minecraft.client.DeltaTracker;
import net.minecraft.client.gui.GuiGraphicsExtractor;
import net.minecraft.client.gui.Hud;
import net.minecraft.resources.Identifier;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.Redirect;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(Hud.class)
public abstract class ClientHudMixin {
    // NeoForge dispatches the vanilla HUD layers separately. Both loaders retain this entry point.
    @Inject(method = "extractRenderState", at = @At("TAIL"))
    private void dropin$widgets(GuiGraphicsExtractor g, DeltaTracker delta, CallbackInfo ci) {
        if (!((Hud)(Object)this).isHidden()) ClientHud.render(g);
    }

    // Replace just the center sprite, leaving the attack cooldown and spectator checks intact.
    @Redirect(method = "extractCrosshair", at = @At(value = "INVOKE", ordinal = 0,
            target = "Lnet/minecraft/client/gui/GuiGraphicsExtractor;blitSprite(Lcom/mojang/renderpearl/api/pipeline/RenderPipeline;Lnet/minecraft/resources/Identifier;IIII)V"))
    private void dropin$reticle(GuiGraphicsExtractor g, RenderPipeline pipeline, Identifier sprite,
                                int x, int y, int width, int height) {
        if (!ClientHud.crosshair(g)) g.blitSprite(pipeline, sprite, x, y, width, height);
    }
}
