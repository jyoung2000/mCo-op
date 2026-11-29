package dropin.mixin.mc;

import io.netty.channel.Channel;
import io.netty.util.concurrent.GenericFutureListener;
import net.minecraft.network.NetworkManager;
import net.minecraft.network.Packet;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.gen.Accessor;
import org.spongepowered.asm.mixin.gen.Invoker;

import java.util.Queue;
import java.util.concurrent.locks.ReentrantReadWriteLock;

/** 1.12.2 port: what {@link NetworkManagerFlushMixin} needs of {@code NetworkManager} (accessors survive reobf). */
@Mixin(NetworkManager.class)
public interface NetworkManagerAccess {
    @Accessor("outboundPacketsQueue")
    Queue<Object> dropin$outboundPacketsQueue();

    @Accessor("readWriteLock")
    ReentrantReadWriteLock dropin$readWriteLock();

    @Accessor("channel")
    Channel dropin$channel();

    @Invoker("dispatchPacket")
    void dropin$dispatchPacket(Packet<?> packet, GenericFutureListener<?>[] futureListeners);
}
