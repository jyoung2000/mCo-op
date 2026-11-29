package dropin.mixin.mc;

import net.minecraft.nbt.NBTTagLongArray;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.gen.Accessor;

/**
 * Forge 1.12.2: {@code NBTTagLongArray} keeps its values in a private field with no getter (Cleanroom adds
 * {@code getLongArray()}). Read by dropin.mc.host.ChunkBytes, which writes tags in the game's own byte format.
 */
@Mixin(NBTTagLongArray.class)
public interface NBTTagLongArrayAccess {
    /** {@code private long[] data}; the array itself, not a copy: read only. */
    @Accessor("data")
    long[] dropin$data();
}
