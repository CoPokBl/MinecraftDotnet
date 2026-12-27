using ManagedServer.Terrain.Biomes;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Spawning;

/// <summary>A live <see cref="World"/> as the chunk generation spawner reads it.</summary>
/// <remarks>
/// Heightmaps are a scan down the column with the heightmap predicates the chunk's own maps use, since
/// the spawner asks for a handful of columns and a chunk's cached maps are rebuilt by any write. A biome
/// in a chunk that is not loaded reads as plains; the spawner only reaches past its own chunk through
/// the biome zoom, a quart into the neighbours, which the feature has waited to load.
/// </remarks>
public sealed class WorldSpawnLevel(World world, BiomeZoom zoom) : ISpawnLevel {
    private static readonly Identifier Plains = "minecraft:plains";

    private readonly BiomeZoom.Resolver _resolver = zoom.NewResolver();
    private readonly uint _air = Block.Air.StateId;

    public MinecraftRegistry Registry => world.Server.Registry;
    public Identifier DimensionType => world.DimensionId;
    public int MinY => world.Dimension.MinY;
    public int Height => world.Dimension.Height;
    public int SeaLevel { get; init; } = 63;
    public bool HasCeiling => world.Dimension.HasCeiling;
    public float AmbientLight => world.Dimension.AmbientLight;

    public uint GetState(int x, int y, int z) => world.GetBlockStateIdOr(x, y, z, _air);

    public int GetHeight(HeightmapType type, int x, int z) {
        byte flag = type switch {
            HeightmapType.MotionBlocking => HeightmapStates.MotionBlocking,
            HeightmapType.MotionBlockingNoLeaves => HeightmapStates.MotionBlockingNoLeaves,
            HeightmapType.WorldSurface => HeightmapStates.NotAir,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "The spawner asks for none of the others.")
        };

        for (int y = MinY + Height - 1; y >= MinY; y--) {
            if ((HeightmapStates.FlagsOf(GetState(x, y, z), Registry) & flag) != 0) {
                return y + 1;
            }
        }

        return MinY;
    }

    public int GetRawBrightness(int x, int y, int z) => world.GetRawBrightness(x, y, z);

    public Identifier GetBiome(int x, int y, int z) {
        (int quartX, int quartY, int quartZ) = _resolver.Resolve(x, y, z);
        return GetNoiseBiome(quartX, quartY, quartZ);
    }

    public Identifier GetNoiseBiome(int quartX, int quartY, int quartZ) {
        ChunkData? chunk = world.Chunks.TryGet(new Vec2<int>(quartX >> 2, quartZ >> 2));
        if (chunk == null) {
            return Plains;
        }

        int minQuart = MinY >> 2;
        int clamped = Math.Clamp(quartY, minQuart, minQuart + (Height >> 2) - 1);
        uint id = chunk.GetBiome((quartX & 3) << 2, (clamped << 2) - MinY, (quartZ & 3) << 2);
        return Registry.Biomes.NameOf((int)id);
    }
}
