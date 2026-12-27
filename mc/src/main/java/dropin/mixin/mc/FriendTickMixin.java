package dropin.mixin.mc;

import dropin.mc.social.Friends;
import net.minecraft.client.Minecraft;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

@Mixin(Minecraft.class)
public class FriendTickMixin {
    @Inject(method = "tick", at = @At("TAIL"))
    private void dropin$friends(CallbackInfo ci) {
        Friends.tick((Minecraft)(Object)this);
    }
}
