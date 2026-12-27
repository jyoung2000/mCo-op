package dropin.mixin.mc;

import dropin.mc.client.ClientHud;
import net.minecraft.client.MouseHandler;
import net.minecraft.client.input.MouseButtonInfo;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.ModifyArg;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(MouseHandler.class)
public abstract class ClientMouseMixin {
    @Inject(method = "onButton", at = @At("HEAD"))
    private void dropin$click(long window, MouseButtonInfo button, int action, CallbackInfo ci) {
        if (action == 1) ClientHud.click(button.button());
    }

    @ModifyArg(method = "turnPlayer", at = @At(value = "INVOKE",
            target = "Lnet/minecraft/client/player/LocalPlayer;turn(DD)V"), index = 0)
    private double dropin$yaw(double move) { return move / ClientHud.zoom(); }

    @ModifyArg(method = "turnPlayer", at = @At(value = "INVOKE",
            target = "Lnet/minecraft/client/player/LocalPlayer;turn(DD)V"), index = 1)
    private double dropin$pitch(double move) { return move / ClientHud.zoom(); }
}
