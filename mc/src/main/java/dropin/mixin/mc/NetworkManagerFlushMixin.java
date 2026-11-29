package dropin.mixin.mc;

import io.netty.channel.Channel;
import net.minecraft.network.NetworkManager;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;

import java.util.Queue;
import java.util.concurrent.locks.ReentrantReadWriteLock;

/**
 * 1.12.2 port, a vanilla race: {@code NetworkManager.flushOutboundQueue} empties the queue under the <em>read</em> lock
 * with {@code while (!queue.isEmpty()) dispatch(queue.poll())}, so two threads flushing at once (the client thread
 * ticking "Connecting", and Forge's handshake answering on the Netty thread) can both see one packet and one gets
 * null: "NullPointerException: Ticking screen" in {@code InboundHandlerTuplePacketListener} (seen in the merge-clean
 * self-test, 2026-11-29). This is the same loop, stopping at a null poll.
 */
@Mixin(NetworkManager.class)
public abstract class NetworkManagerFlushMixin {
    @Inject(method = "flushOutboundQueue", at = @At("HEAD"), cancellable = true)
    private void dropin$flushOutboundQueue(CallbackInfo ci) {
        ci.cancel();
        NetworkManagerAccess self = (NetworkManagerAccess) (Object) this;
        Channel channel = self.dropin$channel();
        if (channel == null || !channel.isOpen()) {
            return;
        }
        ReentrantReadWriteLock lock = self.dropin$readWriteLock();
        Queue<Object> queue = self.dropin$outboundPacketsQueue();
        lock.readLock().lock();
        try {
            Object next;
            while ((next = queue.poll()) != null) {
                QueuedPacketAccess queued = (QueuedPacketAccess) next;
                self.dropin$dispatchPacket(queued.dropin$packet(), queued.dropin$futureListeners());
            }
        } finally {
            lock.readLock().unlock();
        }
    }
}
