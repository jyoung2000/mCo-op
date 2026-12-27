package dropin.mixin.mc;

import dropin.mc.client.ClientHud;
import net.minecraft.client.Camera;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

@Mixin(Camera.class)
public abstract class ClientZoomMixin {
    @Inject(method = "calculateFov", at = @At("RETURN"), cancellable = true)
    private void dropin$zoom(float partialTicks, CallbackInfoReturnable<Float> ci) {
        int zoom = ClientHud.zoom();
        if (zoom > 1) {
            double halfAngle = Math.toRadians(ci.getReturnValueF()) / 2;
            ci.setReturnValue((float) Math.toDegrees(2 * Math.atan(Math.tan(halfAngle) / zoom)));
        }
    }
}
