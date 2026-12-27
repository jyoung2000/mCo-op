package dropin.mixin.mc;

import dropin.mc.client.ClientHud;
import net.minecraft.client.KeyboardHandler;
import net.minecraft.client.input.KeyEvent;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(KeyboardHandler.class)
public abstract class ClientKeysMixin {
    @Inject(method = "keyPress", at = @At("HEAD"), cancellable = true)
    private void dropin$edit(long window, int action, KeyEvent event, CallbackInfo ci) {
        if (ClientHud.key(window, action, event.key())) ci.cancel();
    }
}
