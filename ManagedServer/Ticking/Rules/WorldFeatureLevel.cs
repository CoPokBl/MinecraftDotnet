using ManagedServer.Terrain.Features;
using ManagedServer.Terrain.Features.Values;
using ManagedServer.Worlds;
using Minecraft.Data.Biomes;
using Minecraft.Placement;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking.Rules;

/// <summary>
/// The worldgen features, run against a live <see cref="World"/>: <c>ServerLevel</c> standing in as the
/// <c>WorldGenLevel</c> a sapling, a mushroom or bone meal places a feature into.
/// </summary>
/// <remarks>
/// A write is <c>setBlock(pos, state, 19)</c>, what <c>TreeFeature</c> and the placement helpers pass:
/// the clients are told and the shape cascade is not run, since a feature settles its own shapes.
/// <p/>
/// A chunk that is not loaded reads as air and is not written to, rather than being loaded the way
/// <c>ServerLevel.getBlockState</c> would. Growth only runs in ticking chunks, which are well inside what
/// is loaded, so this is reached only by a tree at the very edge of the loaded area.
/// <p/>
/// Heights are found by scanning the column down, and a biome is the cell's own rather than the
/// zoomer's answer, which only moves a border by a block or two.
/// </remarks>
public sealed class WorldFeatureLevel(World world, long seed = 0) : IFeatureLevel {
    private const int Flags = BlockUpdateFlags.Default | BlockUpdateFlags.KnownShape;
    private static readonly Identifier Leaves = "minecraft:leaves";

    public World World => world;

    public MinecraftRegistry Registry => world.Server.Registry;

    public int MinY => world.MinY;

    public int MaxY => world.MaxY;

    public int SeaLevel { get; init; } = 63;

    public long Seed => seed;

    public RandomSource LevelRandom => world.Random;

    public FeatureBlockData Blocks { get; } = FeatureBlockData.For(world.Server.Registry);

    public bool HasSkyLight => world.Dimension.HasSkyLight;

    public bool IsLoaded(int x, int z) => world.IsChunkLoaded(new Vec2<int>(x >> 4, z >> 4));

    public uint GetState(int x, int y, int z) {
        return world.GetBlockStateIdOr(x, y, z, Minecraft.Data.Generated.Block.Air.StateId);
    }

    public void SetState(int x, int y, int z, uint stateId) {
        if (y < MinY || y >= MaxY || !IsLoaded(x, z)) {
            return;
        }

        Growth.Set(world, new Vec3<int>(x, y, z), Registry.Blocks.GetByStateId(stateId), flags: Flags);
    }

    public int GetHeight(HeightmapType type, int x, int z) {
        for (int y = MaxY - 1; y >= MinY; y--) {
            uint state = GetState(x, y, z);
            bool matches = type switch {
                HeightmapType.WorldSurface or HeightmapType.WorldSurfaceWorldgen => !Blocks.IsAir(state),
                HeightmapType.OceanFloor or HeightmapType.OceanFloorWorldgen => Blocks.BlocksMotionInHeightmapAt(state),
                HeightmapType.MotionBlockingNoLeaves => (Blocks.BlocksMotionInHeightmapAt(state)
                    && !Blocks.IsIn(Leaves, state)) || Blocks.HasFluidAt(state),
                _ => Blocks.BlocksMotionInHeightmapAt(state) || Blocks.HasFluidAt(state)
            };

            if (matches) {
                return y + 1;
            }
        }

        return MinY;
    }

    public IBiome GetBiome(int x, int y, int z) {
        ChunkData? chunk = world.LoadedChunk(new Vec2<int>(x >> 4, z >> 4));
        int clamped = Math.Clamp(y, MinY, MaxY - 1);
        uint id = chunk?.GetBiome(x & 15, clamped - MinY, z & 15) ?? 0;
        return Registry.Biomes[(int)id];
    }

    /// <summary>A context for placing a feature here directly, with no biome filter to answer.</summary>
    public PlacementContext Context() {
        return new PlacementContext(this, ((IFeatureLevel)this).WorldGeneration, (_, _) => true, null);
    }
}
