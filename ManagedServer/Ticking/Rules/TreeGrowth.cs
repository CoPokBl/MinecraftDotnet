using ManagedServer.Terrain.Features;
using ManagedServer.Terrain.Features.Trees;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking.Rules;

/// <summary>
/// <c>TreeGrower</c>: which configured feature a sapling grows into, and the growing.
/// </summary>
/// <remarks>
/// <b>A list of one still draws.</b> <c>WeightedList.getRandom</c> takes <c>nextInt(totalWeight)</c>
/// whenever the list is not empty, and only an empty list answers without drawing, so a spruce sapling
/// spends a value on choosing between its one tree and nothing.
/// </remarks>
/// <param name="Trees">The usual trees.</param>
/// <param name="MegaTrees">The two by two trees, tried first.</param>
/// <param name="FlowerTrees">Taken instead of <paramref name="Trees"/> when flowers are within two blocks.</param>
/// <param name="ShortestTreeType">Whose base trunk height bone meal checks there is room for.</param>
public sealed record TreeGrower(
    string Name,
    IReadOnlyList<(Identifier Feature, int Weight)> Trees,
    IReadOnlyList<(Identifier Feature, int Weight)> MegaTrees,
    IReadOnlyList<(Identifier Feature, int Weight)> FlowerTrees,
    Identifier? ShortestTreeType) {

    private static readonly Identifier FlowersTag = "minecraft:flowers";

    /// <summary>
    /// The growers in <c>TreeGrower</c>'s static fields, by the block constructed with each. Code upstream,
    /// so transcribed; the trees they name are read from the datapack. <c>TreeGrowerTableTest</c> asserts
    /// every sapling and the azalea are covered.
    /// </summary>
    public static readonly IReadOnlyDictionary<Identifier, TreeGrower> ByBlock = Build();

    private static Dictionary<Identifier, TreeGrower> Build() {
        TreeGrower oak = new("oak", [("minecraft:oak", 9), ("minecraft:fancy_oak", 1)], [],
            [("minecraft:oak_bees_005", 9), ("minecraft:fancy_oak_bees_005", 1)], "minecraft:oak");
        TreeGrower spruce = new("spruce", [("minecraft:spruce", 1)],
            [("minecraft:mega_spruce", 1), ("minecraft:mega_pine", 1)], [], "minecraft:spruce");
        TreeGrower mangrove = new("mangrove", [("minecraft:mangrove", 15), ("minecraft:tall_mangrove", 85)], [], [],
            "minecraft:mangrove");
        TreeGrower azalea = new("azalea", [("minecraft:azalea_tree", 1)], [], [], "minecraft:azalea_tree");
        TreeGrower birch = new("birch", [("minecraft:birch", 1)], [], [("minecraft:birch_bees_005", 1)],
            "minecraft:birch");
        TreeGrower jungle = new("jungle", [("minecraft:jungle_tree_no_vine", 1)], [("minecraft:mega_jungle_tree", 1)],
            [], "minecraft:jungle_tree_no_vine");
        TreeGrower acacia = new("acacia", [("minecraft:acacia", 1)], [], [], "minecraft:acacia");
        TreeGrower cherry = new("cherry", [("minecraft:cherry", 1)], [], [("minecraft:cherry_bees_005", 1)],
            "minecraft:cherry");
        TreeGrower darkOak = new("dark_oak", [], [("minecraft:dark_oak", 1)], [], null);
        TreeGrower paleOak = new("pale_oak", [], [("minecraft:pale_oak_bonemeal", 1)], [], null);
        TreeGrower poplar = new("poplar",
            [("minecraft:red_poplar", 1), ("minecraft:orange_poplar", 1), ("minecraft:yellow_poplar", 1)], [], [],
            "minecraft:red_poplar");

        return new Dictionary<Identifier, TreeGrower> {
            ["minecraft:oak_sapling"] = oak,
            ["minecraft:spruce_sapling"] = spruce,
            ["minecraft:birch_sapling"] = birch,
            ["minecraft:jungle_sapling"] = jungle,
            ["minecraft:acacia_sapling"] = acacia,
            ["minecraft:cherry_sapling"] = cherry,
            ["minecraft:dark_oak_sapling"] = darkOak,
            ["minecraft:pale_oak_sapling"] = paleOak,
            ["minecraft:mangrove_propagule"] = mangrove,
            ["minecraft:poplar_sapling"] = poplar,
            ["minecraft:azalea"] = azalea,
            ["minecraft:flowering_azalea"] = azalea
        };
    }

    /// <summary><c>WeightedList.getRandom</c>.</summary>
    private static Identifier? Pick(IReadOnlyList<(Identifier Feature, int Weight)> list, RandomSource random) {
        if (list.Count == 0) {
            return null;
        }

        int selection = random.NextInt(list.Sum(entry => entry.Weight));
        foreach ((Identifier feature, int weight) in list) {
            selection -= weight;
            if (selection < 0) {
                return feature;
            }
        }

        return null;
    }

    /// <summary><c>getConfiguredFeature</c>.</summary>
    public Identifier? ConfiguredFeature(RandomSource random, bool hasFlowers) {
        return hasFlowers && FlowerTrees.Count > 0 ? Pick(FlowerTrees, random) : Pick(Trees, random);
    }

    /// <summary><c>getConfiguredMegaFeature</c>.</summary>
    public Identifier? ConfiguredMegaFeature(RandomSource random) => Pick(MegaTrees, random);

    /// <summary><c>growTree</c>: a two by two first if this grower has one and the saplings are there.</summary>
    public bool GrowTree(World world, GrowthFeatures features, Vec3<int> pos, IBlock state, RandomSource random) {
        WorldFeatureLevel level = new(world);
        Identifier? megaKey = ConfiguredMegaFeature(random);
        if (megaKey is { } mega && features.Configured(world.Server.Registry, mega) is { } megaFeature
            && FindTwoByTwoSaplingPos(world, state, pos) is { } square) {
            RemoveSaplings(world, square.Ground);
            if (megaFeature.Place(new FeaturePlaceContext(level.Context(), random,
                    pos.Offset(square.OffsetX, 0, square.OffsetZ)))) {
                return true;
            }

            ResetSaplings(world, square.Ground);
            return false;
        }

        Identifier? key = ConfiguredFeature(random, HasFlowers(world, pos));
        if (key is not { } id || features.Configured(world.Server.Registry, id) is not { } feature) {
            return false;
        }

        RemoveSapling(world, pos);
        if (feature.Place(new FeaturePlaceContext(level.Context(), random, pos))) {
            return true;
        }

        ResetSaplings(world, [(state, pos)]);
        return false;
    }

    /// <summary>
    /// <c>canGrow</c>: false only for a grower with nothing but a two by two, away from three more of
    /// its saplings. Draws from the level's random, both picks, whatever they answer.
    /// </summary>
    public bool CanGrow(World world, Vec3<int> pos, IBlock state) {
        Identifier? key = ConfiguredFeature(world.Random, HasFlowers(world, pos));
        Identifier? mega = ConfiguredMegaFeature(world.Random);
        return key == null && mega != null ? FindTwoByTwoSaplingPos(world, state, pos) != null : true;
    }

    /// <summary><c>getMinimumHeight</c>: the shortest tree's base trunk height, where that is a tree.</summary>
    public int? MinimumHeight(World world, GrowthFeatures features) {
        return ShortestTreeType is { } id && features.Configured(world.Server.Registry, id) is TreeFeature tree
            ? tree.Config.TrunkPlacer.BaseHeight
            : null;
    }

    private bool HasFlowers(World world, Vec3<int> pos) {
        return Growth.CountIn(world, pos.Offset(-2, -1, -2), pos.Offset(2, 1, 2),
            block => Growth.InTag(world, FlowersTag, block), 1) > 0;
    }

    private readonly record struct TwoByTwo(int OffsetX, int OffsetZ, (IBlock State, Vec3<int> Pos)[] Ground);

    /// <summary>
    /// <c>findTwoByTwoSaplingPos</c>: the four squares this sapling can be the north west of, south west,
    /// north east or south east corner of, in that order, the first whose four cells are all this block.
    /// </summary>
    private static TwoByTwo? FindTwoByTwoSaplingPos(World world, IBlock state, Vec3<int> pos) {
        for (int dx = 0; dx >= -1; dx--) {
            for (int dz = 0; dz >= -1; dz--) {
                (IBlock, Vec3<int>)[] ground = [
                    At(world, pos.Offset(dx, 0, dz)),
                    At(world, pos.Offset(dx + 1, 0, dz)),
                    At(world, pos.Offset(dx, 0, dz + 1)),
                    At(world, pos.Offset(dx + 1, 0, dz + 1))
                ];

                if (ground.All(cell => cell.Item1.Identifier == state.Identifier)) {
                    return new TwoByTwo(dx, dz, ground);
                }
            }
        }

        return null;
    }

    private static (IBlock, Vec3<int>) At(World world, Vec3<int> pos) => (Growth.At(world, pos), pos);

    private static void RemoveSaplings(World world, (IBlock State, Vec3<int> Pos)[] saplings) {
        foreach ((IBlock _, Vec3<int> at) in saplings) {
            RemoveSapling(world, at);
        }
    }

    /// <summary>
    /// <c>removeSapling</c>: what fluid the sapling held, written with vanilla's literal 818, which says
    /// nothing to the neighbours, drops nothing and runs no <c>onPlace</c>.
    /// </summary>
    private static void RemoveSapling(World world, Vec3<int> pos) {
        const int flags = BlockUpdateFlags.Clients | BlockUpdateFlags.KnownShape | BlockUpdateFlags.SuppressDrops
                          | BlockUpdateFlags.SkipBlockEntitySideEffects | BlockUpdateFlags.SkipOnPlace;
        Growth.Set(world, pos, FluidState.Of(Growth.At(world, pos)).ToBlock(), flags: flags);
    }

    /// <summary>
    /// <c>resetSaplings</c>, with vanilla's 260, which does not tell the clients. Vanilla's clients still
    /// see the sapling come back, because the removal before it only marked the position changed and the
    /// end of tick broadcast reads what is there by then; a write here is sent as it happens, so the
    /// position is sent again once the sapling is back.
    /// </summary>
    private static void ResetSaplings(World world, IEnumerable<(IBlock State, Vec3<int> Pos)> saplings) {
        foreach ((IBlock state, Vec3<int> at) in saplings) {
            Growth.Set(world, at, state, flags: Growth.Invisible);
            world.SendBlockUpdate(at, world);
        }
    }
}

/// <summary>
/// <c>SaplingBlock</c>: one random tick in seven in enough light moves it on a step, and the step after
/// the first grows the tree. Bone meal takes the same step, forty five times in a hundred.
/// </summary>
public class SaplingTickRule(GrowthFeatures features) : IBlockTickRule, IBonemealableRule {
    public virtual BlockClass VanillaClass => BlockClass.SaplingBlock;

    protected GrowthFeatures Features => features;

    public virtual void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) { }

    public virtual void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (world.GetMaxLocalRawBrightness(pos.Above()) >= 9 && random.NextInt(7) == 0) {
            AdvanceTree(world, pos, state, random);
        }
    }

    /// <summary><c>advanceTree</c>.</summary>
    public void AdvanceTree(World world, Vec3<int> pos, IBlock state, RandomSource random) {
        if (state is IStaged { Stage: 0 } staged) {
            Growth.Set(world, pos, staged.WithStage(1), flags: Growth.Invisible);
        } else if (TreeGrower.ByBlock.TryGetValue(state.Identifier, out TreeGrower? grower)) {
            grower.GrowTree(world, features, pos, state, random);
        }
    }

    public virtual bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) {
        if (!TreeGrower.ByBlock.TryGetValue(state.Identifier, out TreeGrower? grower)
            || !grower.CanGrow(world, pos, state)) {
            return false;
        }

        return Growth.InsideBuildHeight(world, pos.Above(grower.MinimumHeight(world, features) ?? 0));
    }

    public virtual bool IsBonemealSuccess(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        return world.Random.NextFloat() < 0.45;
    }

    public virtual void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        AdvanceTree(world, pos, state, random);
    }

    public virtual BonemealType Type => BonemealType.Grower;
}

/// <summary>
/// <c>MangrovePropaguleBlock</c>: a hanging propagule ages to four rather than growing, with no light
/// test, and one on the ground grows on one random tick in seven, with no light test either.
/// </summary>
public sealed class MangrovePropaguleTickRule(GrowthFeatures features) : SaplingTickRule(features) {
    public override BlockClass VanillaClass => BlockClass.MangrovePropaguleBlock;

    public override void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (state is not IHanging { Hanging: true }) {
            if (random.NextInt(7) == 0) {
                AdvanceTree(world, pos, state, random);
            }
        } else if (!IsFullyGrown(state)) {
            Growth.Set(world, pos, CycleAge(state), flags: BlockUpdateFlags.Clients);
        }
    }

    public override bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) {
        return state is not IHanging { Hanging: true } || !IsFullyGrown(state);
    }

    public override bool IsBonemealSuccess(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        return state is IHanging { Hanging: true }
            ? !IsFullyGrown(state)
            : base.IsBonemealSuccess(state, world, pos, random);
    }

    public override void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (state is IHanging { Hanging: true } && !IsFullyGrown(state)) {
            Growth.Set(world, pos, CycleAge(state), flags: BlockUpdateFlags.Clients);
        } else {
            base.PerformBonemeal(state, world, pos, random);
        }
    }

    private static bool IsFullyGrown(IBlock state) => Growth.AgeOf(state) == 4;

    private static IBlock CycleAge(IBlock state) => ((IAged)state).WithAge((Growth.AgeOf(state) + 1) % 5);
}

/// <summary>
/// <c>AzaleaBlock</c>'s bone meal: an azalea tree, forty five times in a hundred, wherever no fluid is
/// above it and two more than the shortest azalea tree fits. It has no random tick.
/// </summary>
public sealed class AzaleaBonemealRule(GrowthFeatures features) : IBonemealableRule {
    public BlockClass VanillaClass => BlockClass.AzaleaBlock;

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) {
        int minHeight = TreeGrower.ByBlock.TryGetValue(state.Identifier, out TreeGrower? grower)
            ? grower.MinimumHeight(world, features) ?? 0
            : 0;
        return Growth.InsideBuildHeight(world, pos.Above(minHeight + 2))
               && FluidState.Of(Growth.At(world, pos.Above())).IsEmpty;
    }

    public bool IsBonemealSuccess(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        return world.Random.NextFloat() < 0.45;
    }

    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (TreeGrower.ByBlock.TryGetValue(state.Identifier, out TreeGrower? grower)) {
            grower.GrowTree(world, features, pos, state, random);
        }
    }
}
