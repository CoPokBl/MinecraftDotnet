using ManagedServer.Worlds;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>What an animal asks the level about its surroundings that a <see cref="World"/> does not answer itself.</summary>
public static class AnimalWorld {
    private static readonly Identifier Plains = "minecraft:plains";

    /// <summary>
    /// <c>LevelReader.getBiome</c> at a block. <b>Divergence:</b> the noise biome of the quart cell the
    /// block is in, without <c>BiomeManager</c>'s fuzzy zoom, which needs the world seed's hash and a
    /// world does not carry it; a block within two of a biome border can read the neighbour's.
    /// </summary>
    public static Identifier BiomeAt(World world, Vec3<int> pos) {
        ChunkData? chunk = world.Chunks.TryGet(new Vec2<int>(pos.X >> 4, pos.Z >> 4));
        if (chunk == null) {
            return Plains;
        }

        int minY = world.MinY;
        int y = Math.Clamp(pos.Y, minY, world.MaxY - 1);
        uint id = chunk.GetBiome(pos.X & 15 & ~3, (y - minY) & ~3, pos.Z & 15 & ~3);
        return world.Server.Registry.Biomes.NameOf((int)id);
    }

    public static bool BiomeIn(World world, Vec3<int> pos, Identifier tag) {
        Identifier biome = BiomeAt(world, pos);
        return world.Server.Registry.Biomes.Tags.Contains(world.Server.Registry, tag, biome);
    }
}
