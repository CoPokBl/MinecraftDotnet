using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Placement;
using Minecraft.Placement.Helpers;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking.Rules;

/// <summary>The level calls the growth rules share, in vanilla's names.</summary>
internal static class Growth {
    /// <summary><c>Level.setBlockAndUpdate</c>'s flags.</summary>
    public const int UpdateAll = BlockUpdateFlags.Default;

    /// <summary>Vanilla's literal 260, <c>UPDATE_INVISIBLE | UPDATE_SKIP_BLOCK_ENTITY_SIDEEFFECTS</c>.</summary>
    public const int Invisible = BlockUpdateFlags.Invisible | BlockUpdateFlags.SkipBlockEntitySideEffects;

    /// <summary>
    /// <c>Level.setBlock</c> as the rules call it: a write of the state already there does nothing at
    /// all, no update to the clients and no shape cascade. <see cref="World.SetBlock(Vec3{int},IBlock,Minecraft.Data.BlockEntityTypes.IBlockEntityType?,NBT.Tags.INbtTag?,int,int)"/>
    /// writes it anyway, and a leaf settling its distance would then tell its neighbours, which schedule a
    /// tick each, which write the same state again, for ever.
    /// </summary>
    public static void Set(World world, Vec3<int> pos, IBlock state, int flags = UpdateAll) {
        if (world.GetBlockOr(pos, Block.Air).StateId != state.StateId) {
            world.SetBlock(pos, state, flags: flags);
        }
    }

    /// <summary><c>getBlockState</c>: air outside the world or in a chunk that is not loaded.</summary>
    public static IBlock At(World world, Vec3<int> pos) => world.GetBlockOr(pos, Block.Air);

    /// <summary><c>isEmptyBlock</c>.</summary>
    public static bool IsEmpty(World world, Vec3<int> pos) => At(world, pos).Air;

    /// <summary><c>state.is(tag)</c>.</summary>
    public static bool InTag(World world, Identifier tag, IBlock state) =>
        PlacementHelpers.InTag(world.Server.Registry, tag, state.Identifier);

    /// <summary><c>state.canSurvive</c>, which here is the placement rule's.</summary>
    public static bool CanSurvive(World world, IBlock state, Vec3<int> pos) {
        return world.Server.BlockPlacementRules.For(state, world)?.CanSurvive(state, world, pos) ?? true;
    }

    /// <summary><c>isInsideBuildHeight</c>.</summary>
    public static bool InsideBuildHeight(World world, Vec3<int> pos) => pos.Y >= world.MinY && pos.Y < world.MaxY;

    /// <summary><c>block.defaultBlockState()</c> by identifier.</summary>
    public static IBlock Default(World world, Identifier block) => world.Server.Registry.Blocks[block];

    public static Vec3<int> Offset(this Vec3<int> pos, int x, int y, int z) => new(pos.X + x, pos.Y + y, pos.Z + z);

    public static Vec3<int> Above(this Vec3<int> pos, int by = 1) => new(pos.X, pos.Y + by, pos.Z);

    public static Vec3<int> Below(this Vec3<int> pos, int by = 1) => new(pos.X, pos.Y - by, pos.Z);

    /// <summary><c>Direction.Plane.HORIZONTAL.getRandomDirection</c>: compass order, one draw.</summary>
    public static BlockFace RandomHorizontal(RandomSource random) => Directions.Horizontal[random.NextInt(4)];

    /// <summary>
    /// <c>level.findBlocksIn(from, to).filterState(match)</c> counted up to <paramref name="limit"/>, in
    /// <c>BlockPos.betweenClosed</c> order: x fastest, then y, then z.
    /// </summary>
    public static int CountIn(World world, Vec3<int> from, Vec3<int> to, Func<IBlock, bool> match, int limit) {
        int found = 0;
        for (int z = from.Z; z <= to.Z; z++) {
            for (int y = from.Y; y <= to.Y; y++) {
                for (int x = from.X; x <= to.X; x++) {
                    if (match(At(world, new Vec3<int>(x, y, z))) && ++found >= limit) {
                        return found;
                    }
                }
            }
        }

        return found;
    }

    /// <summary>The age a state is at, or zero for a block with no age.</summary>
    public static int AgeOf(IBlock state) => state is IAged aged ? aged.Age : 0;
}
