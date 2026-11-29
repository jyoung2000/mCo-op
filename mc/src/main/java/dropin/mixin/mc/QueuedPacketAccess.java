package dropin.mixin.mc;

import io.netty.util.concurrent.GenericFutureListener;
import net.minecraft.network.Packet;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.gen.Accessor;

/** 1.12.2 port: a packet waiting in {@code NetworkManager}'s outbound queue (see {@link NetworkManagerFlushMixin}). */
@Mixin(targets = "net.minecraft.network.NetworkManager$InboundHandlerTuplePacketListener")
public interface QueuedPacketAccess {
    @Accessor("packet")
    Packet<?> dropin$packet();

    @Accessor("futureListeners")
    GenericFutureListener<?>[] dropin$futureListeners();
}
