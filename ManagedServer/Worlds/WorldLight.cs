using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Worlds;

/// <summary><c>LightLayer</c>.</summary>
public enum LightLayer {
    Sky,
    Block
}

/// <summary>Light levels at a position, read out of the light the world sends with each chunk.</summary>
/// <remarks>
/// The light is the chunk's cached build, so a read costs nothing for a chunk anybody has been sent and
/// one lighting pass for a chunk nobody has. It is what the world would send now: a chunk whose
/// neighbours have not all loaded is lit as if they were not there, as it is for the client.
/// </remarks>
public static class WorldLight {
    /// <summary>
    /// <c>getRawBrightness(pos, skyDarken)</c>: the larger of the sky light less the darkening and the
    /// block light. Zero for an unloaded chunk.
    /// </summary>
    public static int GetRawBrightness(this World world, int x, int y, int z, int skyDarken = 0) {
        return Math.Max(world.GetSkyLight(x, y, z) - skyDarken, world.GetBlockLight(x, y, z));
    }

    /// <summary>
    /// The sky light at a position, <c>SkyLightSectionStorage.getLightValue</c> over the sent sections: a
    /// section sent with no data reads the bottom row of the nearest one above that has some, and the open
    /// sky when none does.
    /// </summary>
    public static int GetSkyLight(this World world, int x, int y, int z) {
        if (!world.Dimension.HasSkyLight) {
            return 0;
        }

        if (Light(world, x, z) is not { } light) {
            return 0;
        }

        int sections = world.Dimension.Height / ChunkSection.Size;
        int section = (y - world.Dimension.MinY) >> 4;
        if (section >= sections) {
            return 15;
        }

        if (section < 0) {
            return 0;
        }

        for (int index = section + 1; index < sections + 2; index++) {
            if (Layer(light.SkyLightMask, light.EmptySkyLightMask, light.SkyLight, index) is not { } layer) {
                continue;
            }

            return index == section + 1 ? Nibble(layer, x & 15, y & 15, z & 15) : Nibble(layer, x & 15, 0, z & 15);
        }

        return 15;
    }

    /// <summary>The block light at a position, zero where no section was sent.</summary>
    public static int GetBlockLight(this World world, int x, int y, int z) {
        if (Light(world, x, z) is not { } light) {
            return 0;
        }

        int section = (y - world.Dimension.MinY) >> 4;
        if (section < 0 || section >= world.Dimension.Height / ChunkSection.Size) {
            return 0;
        }

        return Layer(light.BlockLightMask, light.EmptyBlockLightMask, light.BlockLight, section + 1) is { } layer
            ? Nibble(layer, x & 15, y & 15, z & 15)
            : 0;
    }

    private static LightData? Light(World world, int x, int z) {
        return world.Chunks.LightOf(new Vec2<int>(x >> 4, z >> 4));
    }

    private static readonly byte[] Dark = new byte[2048];

    /// <summary>
    /// One section's layer: its data when the mask sends some, zeros when the empty mask says so, and null
    /// when it is in neither. The data arrays are packed in mask order.
    /// </summary>
    private static byte[]? Layer(System.Collections.BitArray mask, System.Collections.BitArray empty, byte[][] data, int index) {
        if (index < mask.Length && mask[index]) {
            int at = 0;
            for (int i = 0; i < index; i++) {
                if (i < mask.Length && mask[i]) {
                    at++;
                }
            }

            return data[at];
        }

        return index < empty.Length && empty[index] ? Dark : null;
    }

    private static int Nibble(byte[] layer, int x, int y, int z) {
        int index = y << 8 | z << 4 | x;
        return layer[index >> 1] >> ((index & 1) << 2) & 15;
    }
}
