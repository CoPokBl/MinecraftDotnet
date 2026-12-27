using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;

namespace ManagedServer.Spawning;

/// <summary>
/// The level <see cref="ChunkGenerationSpawner"/> reads, which is what vanilla's spawner reads off a
/// <c>WorldGenRegion</c>: blocks, two heightmaps, light, and biomes.
/// </summary>
/// <remarks>
/// An interface so the same spawner runs over a live world and over the conformance fixture's recorded
/// scenes. The sky is never darkened, as <c>WorldGenRegion.getSkyDarken</c> is zero.
/// </remarks>
public interface ISpawnLevel {
    MinecraftRegistry Registry { get; }

    /// <summary>The dimension type, which decides the dimension layer of the spawn attributes.</summary>
    Identifier DimensionType { get; }

    int MinY { get; }

    int Height { get; }

    int SeaLevel { get; }

    /// <summary><c>DimensionType.hasCeiling</c>, which sends the spawner looking down for a floor.</summary>
    bool HasCeiling { get; }

    /// <summary><c>DimensionType.ambientLight</c>.</summary>
    float AmbientLight { get; }

    uint GetState(int x, int y, int z);

    /// <summary><c>WorldGenRegion.getHeight</c>: one above the highest matching block of the column.</summary>
    int GetHeight(HeightmapType type, int x, int z);

    /// <summary><c>getRawBrightness(pos, 0)</c>: the larger of the sky and block light.</summary>
    int GetRawBrightness(int x, int y, int z);

    /// <summary><c>LevelReader.getBiome</c>, through the biome zoom.</summary>
    Identifier GetBiome(int x, int y, int z);

    /// <summary><c>BiomeManager.getNoiseBiomeAtQuart</c>: a stored cell, with its y clamped into the world.</summary>
    Identifier GetNoiseBiome(int quartX, int quartY, int quartZ);
}
