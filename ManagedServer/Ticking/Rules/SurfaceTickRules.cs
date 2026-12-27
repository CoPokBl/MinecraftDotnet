using ManagedServer.Terrain.Features;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Fluids;
using Minecraft.Placement;
using Minecraft.Placement.Helpers;
using Minecraft.Placement.Rules;
using Minecraft.Schemas;
using Minecraft.Schemas.Blocks.BlockEnums;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking.Rules;

/// <summary>
/// <c>LeavesBlock</c>: a scheduled tick settles the distance, which <c>updateShape</c> asks for whenever a
/// neighbour disagrees with it, and a random tick on a leaf seven from any log that a player did not
/// place drops its loot and removes it.
/// </summary>
/// <remarks>
/// The decay goes through <see cref="World.DestroyBlock"/>, which is the write the block drops machinery
/// rolls a table for, rather than vanilla's <c>dropResources</c> then <c>removeBlock</c>. The two leave the
/// same block behind and roll the same table with no tool; <c>destroyBlock</c> would also play the break
/// effect, which nothing here sends.
/// </remarks>
public sealed class LeavesTickRule : IBlockTickRule {
    public BlockClass VanillaClass => BlockClass.LeavesBlock;

    public void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        Growth.Set(world, pos, LeavesPlacementRule.UpdateDistance(state, world, pos));
    }

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (state is IPersistent { Persistent: false } and IDistanced { Distance: 7 }) {
            world.DestroyBlock(pos, true);
        }
    }
}

/// <summary>
/// <c>SpreadingSnowyBlock</c>: grass and mycelium. Turns to dirt under anything that smothers it, and in
/// enough light tries four times per random tick to spread onto dirt within one across and from three
/// below to one above.
/// </summary>
public class SpreadingSnowyTickRule : IBlockTickRule {
    private static readonly Identifier SnowTag = "minecraft:snow";
    private static readonly Identifier BaseBlock = Block.Dirt.Identifier;

    public virtual BlockClass VanillaClass => BlockClass.SpreadingSnowyBlock;

    public virtual void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) { }

    public virtual void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!CanStayAlive(state, world, pos)) {
            Growth.Set(world, pos, Growth.Default(world, BaseBlock));
            return;
        }

        if (world.GetMaxLocalRawBrightness(pos.Above()) < 9) {
            return;
        }

        IBlock defaultState = Growth.Default(world, state.Identifier);
        for (int i = 0; i < 4; i++) {
            Vec3<int> testPos = pos.Offset(random.NextInt(3) - 1, random.NextInt(5) - 3, random.NextInt(3) - 1);
            if (Growth.At(world, testPos).Identifier == BaseBlock && CanPropagate(defaultState, world, testPos)) {
                bool snowy = Growth.InTag(world, SnowTag, Growth.At(world, testPos.Above()));
                Growth.Set(world, testPos, defaultState is ISnowy grass ? grass.WithSnowy(snowy) : defaultState);
            }
        }
    }

    /// <summary>
    /// <c>canStayAlive</c>: a single snow layer is fine, a full fluid is not, and otherwise whatever is
    /// above must let some light through its bottom face into this block's top.
    /// </summary>
    public static bool CanStayAlive(IBlock state, World world, Vec3<int> pos) {
        IBlock above = Growth.At(world, pos.Above());
        if (above is SnowBlock { Layers: 1 }) {
            return true;
        }

        if (FluidState.Of(above).Amount == 8) {
            return false;
        }

        return LightDampeningInto(state, above) < 15;
    }

    private static bool CanPropagate(IBlock state, World world, Vec3<int> pos) {
        return CanStayAlive(state, world, pos)
               && FluidState.Of(Growth.At(world, pos.Above())).Kind != FluidKind.Water;
    }

    /// <summary>
    /// <c>LightEngine.getLightDampeningInto(state, above, UP, above.getLightDampening())</c>: sixteen when
    /// the two faces meeting at the boundary close it between them, the block above's own dampening
    /// otherwise. The face test is the light engine's own table.
    /// </summary>
    private static int LightDampeningInto(IBlock below, IBlock above) {
        const int faceUp = 2;
        const int faceDown = 3;
        int belowClass = BlockLightTable.ClassOf(below.StateId);
        int aboveClass = BlockLightTable.ClassOf(above.StateId);
        int leaving = BlockLightTable.ClassFaceIds[belowClass * BlockLightTable.FacesPerClass + faceUp];
        int entering = BlockLightTable.ClassFaceIds[aboveClass * BlockLightTable.FacesPerClass + faceDown];
        return (BlockLightTable.FaceOccludes[entering] >> leaving & 1) != 0 ? 16 : above.LightDampening;
    }
}

/// <summary>
/// <c>GrassBlock</c>'s bone meal: 128 tries outwards over the grass from the block above, each placing
/// the grass feature or, one time in eight, one of the biome's flowers.
/// </summary>
public sealed class GrassBonemealRule(GrowthFeatures features) : IBonemealableRule {
    private static readonly Identifier GrassBonemeal = "minecraft:grass_bonemeal";

    public BlockClass VanillaClass => BlockClass.GrassBlock;

    public BonemealType Type => BonemealType.NeighborSpreader;

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) {
        return Growth.At(world, pos.Above()).Air && Growth.InsideBuildHeight(world, pos.Above());
    }

    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        Vec3<int> above = pos.Above();
        for (int attempt = 0; attempt < 128; attempt++) {
            Vec3<int> testPos = above;
            int randomizeCount = attempt / 16;
            bool stopped = false;
            for (int i = 0; i < randomizeCount; i++) {
                int dx = random.NextIntBetweenInclusive(-1, 1);
                int dy = random.NextIntBetweenInclusive(-1, 1) * random.NextInt(3) / 2;
                int dz = random.NextIntBetweenInclusive(-1, 1);
                testPos = testPos.Offset(dx, dy, dz);
                if (StopBonemealSpread(state, world, testPos)) {
                    stopped = true;
                    break;
                }
            }

            if (!stopped) {
                PlaceBonemealEffect(world, random, testPos);
            }
        }
    }

    private void PlaceBonemealEffect(World world, RandomSource random, Vec3<int> testPos) {
        IBlock testState = Growth.At(world, testPos);
        if (testState.Identifier == Block.ShortGrass.Identifier && random.NextFloat() < 0.1F) {
            if (TallGrassBonemealRule.ValidTarget(testState, world, testPos)) {
                TallGrassBonemealRule.Grow(testState, world, testPos);
            }
        }

        if (!testState.Air || !Growth.InsideBuildHeight(world, testPos)) {
            return;
        }

        WorldFeatureLevel level = new(world);
        if (random.NextFloat() < 0.125F) {
            Identifier biome = level.GetBiome(testPos.X, testPos.Y, testPos.Z).Identifier;
            IReadOnlyList<ConfiguredFeature> flowers = features.BoneMealFeatures(world.Server.Registry, biome);
            if (flowers.Count == 0) {
                return;
            }

            ConfiguredFeature flower = flowers[random.NextInt(flowers.Count)];
            flower.Place(new FeaturePlaceContext(level.Context(), random, testPos));
        } else if (features.Placed(world.Server.Registry, GrassBonemeal) is { } grass) {
            grass.Place(level.Context(), random, testPos);
        }
    }

    /// <summary><c>stopBonemealSpread</c>: off the grass, or into a block with a full collision box.</summary>
    private static bool StopBonemealSpread(IBlock grass, World world, Vec3<int> testPos) {
        return Growth.At(world, testPos.Below()).Identifier != grass.Identifier
               || ShapeSupport.IsShapeFullBlock(Growth.At(world, testPos).CollisionShape);
    }
}

/// <summary>
/// <c>TallGrassBlock</c>'s bone meal: short grass becomes tall grass and a fern a large fern, where the
/// taller plant could stand.
/// </summary>
public sealed class TallGrassBonemealRule : IBonemealableRule {
    public BlockClass VanillaClass => BlockClass.TallGrassBlock;

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) => ValidTarget(state, world, pos);

    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) => Grow(state, world, pos);

    private static IBlock GrownBlock(IBlock state) {
        return state.Identifier == Block.Fern.Identifier ? Block.LargeFern : Block.TallGrass;
    }

    internal static bool ValidTarget(IBlock state, World world, Vec3<int> pos) {
        return Growth.CanSurvive(world, GrownBlock(state), pos) && Growth.IsEmpty(world, pos.Above())
               && Growth.InsideBuildHeight(world, pos.Above());
    }

    /// <summary><c>DoublePlantBlock.placeAt</c> with flags two, the lower half then the upper.</summary>
    internal static void Grow(IBlock state, World world, Vec3<int> pos) {
        IDoubleHalved grown = (IDoubleHalved)GrownBlock(state);
        Growth.Set(world, pos, grown.WithHalf(BlockHalf.Lower), flags: BlockUpdateFlags.Clients);
        Growth.Set(world, pos.Above(), grown.WithHalf(BlockHalf.Upper), flags: BlockUpdateFlags.Clients);
    }
}

/// <summary>
/// <c>MushroomBlock</c>: spreads one random tick in twenty five to somewhere nearby it could live, while
/// there are no more than four of it in the nine by three by nine around, and becomes a huge mushroom
/// two bone meals in five.
/// </summary>
/// <remarks>
/// The survival test it spreads by is vanilla's whole <c>canSurvive</c>, light included: the placement
/// rule cannot ask a light level and stays permissive, and a tick on the server can.
/// </remarks>
public sealed class MushroomTickRule(GrowthFeatures features) : IBlockTickRule, IBonemealableRule {
    private static readonly Identifier OverridesLight = "minecraft:overrides_mushroom_light_requirement";

    /// <summary>The <c>MushroomBlock</c> constructor arguments in <c>Blocks.java</c>.</summary>
    public static readonly IReadOnlyDictionary<Identifier, Identifier> HugeFeatures = new Dictionary<Identifier, Identifier> {
        ["minecraft:brown_mushroom"] = "minecraft:huge_brown_mushroom",
        ["minecraft:red_mushroom"] = "minecraft:huge_red_mushroom"
    };

    public BlockClass VanillaClass => BlockClass.MushroomBlock;

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (random.NextInt(25) != 0) {
            return;
        }

        int nearby = Growth.CountIn(world, pos.Offset(-4, -1, -4), pos.Offset(4, 1, 4),
            block => block.Identifier == state.Identifier, 5);
        if (nearby > 4) {
            return;
        }

        Vec3<int> offset = pos.Offset(random.NextInt(3) - 1, random.NextInt(2) - random.NextInt(2), random.NextInt(3) - 1);
        for (int i = 0; i < 4; i++) {
            if (Growth.IsEmpty(world, offset) && CanSurvive(world, offset)) {
                pos = offset;
            }

            offset = pos.Offset(random.NextInt(3) - 1, random.NextInt(2) - random.NextInt(2), random.NextInt(3) - 1);
        }

        if (Growth.IsEmpty(world, offset) && CanSurvive(world, offset)) {
            Growth.Set(world, offset, state, flags: BlockUpdateFlags.Clients);
        }
    }

    /// <summary><c>MushroomBlock.canSurvive</c>.</summary>
    public static bool CanSurvive(World world, Vec3<int> pos) {
        IBlock below = Growth.At(world, pos.Below());
        return Growth.InTag(world, OverridesLight, below)
               || (world.GetRawBrightness(pos, 0) < 13 && ShapeSupport.IsShapeFullBlock(below.OcclusionShape));
    }

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) {
        return HugeFeatures.TryGetValue(state.Identifier, out Identifier id)
               && features.Configured(world.Server.Registry, id) is Terrain.Features.Types.HugeMushroomFeature mushroom
               && Growth.InsideBuildHeight(world, pos.Above(4 + mushroom.FoliageRadius));
    }

    public bool IsBonemealSuccess(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        return random.NextFloat() < 0.4;
    }

    /// <summary><c>growMushroom</c>: the mushroom is taken away first, and put back if the feature fails.</summary>
    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!HugeFeatures.TryGetValue(state.Identifier, out Identifier id)
            || features.Configured(world.Server.Registry, id) is not { } feature) {
            return;
        }

        Growth.Set(world, pos, FluidState.Of(state).ToBlock());
        WorldFeatureLevel level = new(world);
        if (!feature.Place(new FeaturePlaceContext(level.Context(), random, pos))) {
            Growth.Set(world, pos, state);
        }
    }
}
