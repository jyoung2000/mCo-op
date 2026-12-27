package dropin.mixin.mc;

import dropin.mc.social.Friends;
import net.minecraft.client.gui.screens.ChatScreen;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

/** Local chat input only. A remote server cannot run friend actions for this player. */
@Mixin(ChatScreen.class)
public class FriendChatMixin {
    @Inject(method = "handleChatInput", at = @At("HEAD"), cancellable = true)
    private void dropin$friendCommand(String message, boolean recent, CallbackInfo ci) {
        if (message.stripLeading().startsWith("/") && Friends.command(message)) ci.cancel();
    }
}
