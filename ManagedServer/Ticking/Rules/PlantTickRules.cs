using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Placement;
using Minecraft.Placement.Rules;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking.Rules;

/// <summary>
/// <c>StemBlock</c>: pumpkin and melon stems. Grows like a crop to age seven and then, on each growth
/// roll, tries to put its fruit on a random side.
/// </summary>
public sealed class StemTickRule : IBlockTickRule, IBonemealableRule {
    /// <param name="Fruit">The block grown beside the stem.</param>
    /// <param name="AttachedStem">What the stem becomes, facing the fruit.</param>
    /// <param name="FruitSupport">The tag the block under the fruit must be in.</param>
    public readonly record struct Stem(Identifier Fruit, Identifier AttachedStem, Identifier FruitSupport);

    /// <summary>
    /// The constructor arguments in <c>Blocks.java</c>, which the dumper cannot see because they live on
    /// the <c>Block</c> instance. <c>StemTableTest</c> asserts this covers every <c>StemBlock</c>.
    /// </summary>
    public static readonly IReadOnlyDictionary<Identifier, Stem> Stems = new Dictionary<Identifier, Stem> {
        ["minecraft:pumpkin_stem"] = new("minecraft:pumpkin", "minecraft:attached_pumpkin_stem",
            "minecraft:supports_pumpkin_stem_fruit"),
        ["minecraft:melon_stem"] = new("minecraft:melon", "minecraft:attached_melon_stem",
            "minecraft:supports_melon_stem_fruit")
    };

    public BlockClass VanillaClass => BlockClass.StemBlock;

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (world.GetRawBrightness(pos, 0) < 9 || !Stems.TryGetValue(state.Identifier, out Stem stem)) {
            return;
        }

        float growthSpeed = CropTickRule.GetGrowthSpeed(state, world, pos);
        if (random.NextInt((int)(25.0F / growthSpeed) + 1) != 0) {
            return;
        }

        int age = Growth.AgeOf(state);
        if (age < 7) {
            Growth.Set(world, pos, ((IAged)state).WithAge(age + 1), flags: BlockUpdateFlags.Clients);
            return;
        }

        BlockFace direction = Growth.RandomHorizontal(random);
        Vec3<int> relative = pos.GetBlockTowards(direction);
        IBlock below = Growth.At(world, relative.Below());
        if (Growth.At(world, relative).Air && Growth.InTag(world, stem.FruitSupport, below)) {
            Growth.Set(world, relative, Growth.Default(world, stem.Fruit));
            Growth.Set(world, pos, ((IHorizontalFacing)Growth.Default(world, stem.AttachedStem)).WithFacing(direction.ToDirection()));
        }
    }

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) => Growth.AgeOf(state) != 7;

    /// <summary>A stem bone mealed to seven gets a random tick straight away, which is the fruit roll.</summary>
    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        int age = Math.Min(7, Growth.AgeOf(state) + Mth.NextInt(random, 2, 5));
        IBlock grown = ((IAged)state).WithAge(age);
        Growth.Set(world, pos, grown, flags: BlockUpdateFlags.Clients);
        if (age == 7) {
            RandomTick(grown, world, pos, random);
        }
    }
}

/// <summary>
/// <c>SugarCaneBlock</c>: grows a block every sixteen random ticks into the air above, to three tall,
/// and breaks a tick after it stops being able to survive.
/// </summary>
public sealed class SugarCaneTickRule : IBlockTickRule {
    public BlockClass VanillaClass => BlockClass.SugarCaneBlock;

    public void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!Growth.CanSurvive(world, state, pos)) {
            world.DestroyBlock(pos, true);
        }
    }

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!Growth.IsEmpty(world, pos.Above())) {
            return;
        }

        int height = 1;
        while (Growth.At(world, pos.Below(height)).Identifier == state.Identifier) {
            height++;
        }

        if (height >= 3) {
            return;
        }

        int age = Growth.AgeOf(state);
        if (age == 15) {
            Growth.Set(world, pos.Above(), Growth.Default(world, state.Identifier));
            Growth.Set(world, pos, ((IAged)state).WithAge(0), flags: Growth.Invisible);
        } else {
            Growth.Set(world, pos, ((IAged)state).WithAge(age + 1), flags: Growth.Invisible);
        }
    }
}

/// <summary>
/// <c>CactusBlock</c>: the sugar cane pattern, plus a chance of a flower on top at age eight. The
/// <c>neighborChanged</c> call after a growth is not here: it reaches the new cactus, which has no
/// <c>neighborChanged</c> of its own.
/// </summary>
public sealed class CactusTickRule : IBlockTickRule {
    public BlockClass VanillaClass => BlockClass.CactusBlock;

    public void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!Growth.CanSurvive(world, state, pos)) {
            world.DestroyBlock(pos, true);
        }
    }

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        Vec3<int> above = pos.Above();
        if (!Growth.IsEmpty(world, above)) {
            return;
        }

        int height = 1;
        int age = Growth.AgeOf(state);
        while (Growth.At(world, pos.Below(height)).Identifier == state.Identifier) {
            if (++height == 3 && age == 15) {
                return;
            }
        }

        IBlock cactus = Growth.Default(world, state.Identifier);
        if (age == 8 && Growth.CanSurvive(world, cactus, above)) {
            double chanceToGrowFlower = height >= 3 ? 0.25 : 0.1;
            if (random.NextDouble() <= chanceToGrowFlower) {
                Growth.Set(world, above, Block.CactusFlower);
            }
        } else if (age == 15 && height < 3) {
            Growth.Set(world, above, cactus);
            Growth.Set(world, pos, ((IAged)state).WithAge(0), flags: Growth.Invisible);
        }

        if (age < 15) {
            Growth.Set(world, pos, ((IAged)state).WithAge(age + 1), flags: Growth.Invisible);
        }
    }
}

/// <summary>
/// <c>SweetBerryBushBlock</c>'s growth: a stage on one random tick in five, in enough light above it. Its
/// picking is <c>SweetBerryBushInteractionRule</c>.
/// </summary>
public sealed class SweetBerryBushTickRule : IBlockTickRule, IBonemealableRule {
    public BlockClass VanillaClass => BlockClass.SweetBerryBushBlock;

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        int age = Growth.AgeOf(state);
        if (age < 3 && random.NextInt(5) == 0 && world.GetRawBrightness(pos.Above(), 0) >= 9) {
            Growth.Set(world, pos, ((IAged)state).WithAge(age + 1), flags: BlockUpdateFlags.Clients);
        }
    }

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) => Growth.AgeOf(state) < 3;

    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        Growth.Set(world, pos, ((IAged)state).WithAge(Math.Min(3, Growth.AgeOf(state) + 1)), flags: BlockUpdateFlags.Clients);
    }
}

/// <summary>
/// <c>CocoaBlock</c>: a stage on one random tick in five, drawn from the level's random rather than the
/// one the tick was given.
/// </summary>
public sealed class CocoaTickRule : IBlockTickRule, IBonemealableRule {
    public BlockClass VanillaClass => BlockClass.CocoaBlock;

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (world.Random.NextInt(5) == 0) {
            int age = Growth.AgeOf(state);
            if (age < 2) {
                Growth.Set(world, pos, ((IAged)state).WithAge(age + 1), flags: BlockUpdateFlags.Clients);
            }
        }
    }

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) => Growth.AgeOf(state) < 2;

    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        Growth.Set(world, pos, ((IAged)state).WithAge(Growth.AgeOf(state) + 1), flags: BlockUpdateFlags.Clients);
    }
}

/// <summary><c>NetherWartBlock</c>: a stage on one random tick in ten, whatever the light.</summary>
public sealed class NetherWartTickRule : IBlockTickRule {
    public BlockClass VanillaClass => BlockClass.NetherWartBlock;

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        int age = Growth.AgeOf(state);
        if (age < 3 && random.NextInt(10) == 0) {
            Growth.Set(world, pos, ((IAged)state).WithAge(age + 1), flags: BlockUpdateFlags.Clients);
        }
    }
}

/// <summary><c>BambooStalkBlock</c>.</summary>
public sealed class BambooStalkTickRule : IBlockTickRule, IBonemealableRule {
    private const int MaxHeight = 16;

    public BlockClass VanillaClass => BlockClass.BambooStalkBlock;

    public void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!Growth.CanSurvive(world, state, pos)) {
            world.DestroyBlock(pos, true);
        }
    }

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (state is not BambooBlock { Stage: 0 } bamboo) {
            return;
        }

        if (random.NextInt(3) == 0 && Growth.IsEmpty(world, pos.Above())
            && world.GetRawBrightness(pos.Above(), 0) >= 9) {
            int height = HeightBelowUpToMax(world, pos) + 1;
            if (height < MaxHeight) {
                GrowBamboo(bamboo, world, pos, random, height);
            }
        }
    }

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) {
        int heightAbove = HeightAboveUpToMax(world, pos);
        int heightBelow = HeightBelowUpToMax(world, pos);
        Vec3<int> growthPos = pos.Above(heightAbove + 1);
        return heightAbove + heightBelow + 1 < MaxHeight
               && Growth.At(world, pos.Above(heightAbove)) is BambooBlock { Stage: not 1 }
               && Growth.InsideBuildHeight(world, growthPos)
               && Growth.IsEmpty(world, growthPos);
    }

    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        int heightAbove = HeightAboveUpToMax(world, pos);
        int heightBelow = HeightBelowUpToMax(world, pos);
        int totalHeight = heightAbove + heightBelow + 1;
        int newBamboo = 1 + random.NextInt(2);

        for (int i = 0; i < newBamboo; i++) {
            Vec3<int> topPos = pos.Above(heightAbove);
            IBlock topState = Growth.At(world, topPos);
            Vec3<int> growthPos = topPos.Above();
            if (totalHeight >= MaxHeight || topState is not BambooBlock { Stage: 0 } top
                || !Growth.IsEmpty(world, growthPos) || !Growth.InsideBuildHeight(world, growthPos)) {
                return;
            }

            GrowBamboo(top, world, topPos, random, totalHeight);
            heightAbove++;
            totalHeight++;
        }
    }

    /// <summary>
    /// <c>growBamboo</c>: the new top gets small leaves, or large ones over leaves, which also thins the
    /// two below it; it is thick if this one is or two below is bamboo; and it stops growing at fifteen
    /// or, from eleven, one time in four.
    /// </summary>
    private static void GrowBamboo(BambooBlock state, World world, Vec3<int> pos, RandomSource random, int height) {
        IBlock belowState = Growth.At(world, pos.Below());
        Vec3<int> twoBelowPos = pos.Below(2);
        IBlock twoBelowState = Growth.At(world, twoBelowPos);
        BambooBlock.Leaves leaves = BambooBlock.Leaves.None;

        if (height >= 1) {
            if (belowState is not BambooBlock below || below.LeavesValue == BambooBlock.Leaves.None) {
                leaves = BambooBlock.Leaves.Small;
            } else {
                leaves = BambooBlock.Leaves.Large;
                if (twoBelowState is BambooBlock twoBelow) {
                    Growth.Set(world, pos.Below(), below with { LeavesValue = BambooBlock.Leaves.Small });
                    Growth.Set(world, twoBelowPos, twoBelow with { LeavesValue = BambooBlock.Leaves.None });
                }
            }
        }

        int age = state.Age != 1 && twoBelowState is not BambooBlock ? 0 : 1;
        int stage = (height < 11 || !(random.NextFloat() < 0.25F)) && height != 15 ? 0 : 1;
        Growth.Set(world, pos.Above(), Block.Bamboo with { Age = age, LeavesValue = leaves, Stage = stage });
    }

    private static int HeightAboveUpToMax(World world, Vec3<int> pos) {
        int height = 0;
        while (height < MaxHeight && Growth.At(world, pos.Above(height + 1)) is BambooBlock) {
            height++;
        }

        return height;
    }

    private static int HeightBelowUpToMax(World world, Vec3<int> pos) {
        int height = 0;
        while (height < MaxHeight && Growth.At(world, pos.Below(height + 1)) is BambooBlock) {
            height++;
        }

        return height;
    }
}

/// <summary><c>BambooSaplingBlock</c>: one random tick in three puts the first stalk above it.</summary>
public sealed class BambooSaplingTickRule : IBlockTickRule, IBonemealableRule {
    public BlockClass VanillaClass => BlockClass.BambooSaplingBlock;

    public void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (random.NextInt(3) == 0 && Growth.IsEmpty(world, pos.Above())
            && world.GetRawBrightness(pos.Above(), 0) >= 9) {
            GrowBamboo(world, pos);
        }
    }

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) {
        return Growth.At(world, pos.Above()).Air && Growth.InsideBuildHeight(world, pos.Above());
    }

    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) => GrowBamboo(world, pos);

    private static void GrowBamboo(World world, Vec3<int> pos) {
        Growth.Set(world, pos.Above(), Block.Bamboo with { LeavesValue = BambooBlock.Leaves.Small });
    }
}

/// <summary>
/// <c>GrowingPlantHeadBlock</c> and its four subclasses: the tip of kelp, cave vines, weeping vines and
/// twisting vines. Grows a block on a random tick with the plant's probability, and breaks a tick after
/// losing what holds it.
/// </summary>
/// <remarks>
/// Which way each grows and what its stalk is are <see cref="GrowingPlantPlacementRule.Families"/>; the
/// probability, what it grows into and how far bone meal takes it are the subclass's, and live in
/// <see cref="Heads"/>.
/// </remarks>
public class GrowingPlantHeadTickRule : IBlockTickRule, IBonemealableRule {
    private const int MaxAge = 25;

    /// <param name="GrowPerTickProbability">The constructor's <c>growPerTickProbability</c>.</param>
    /// <param name="GrowsIntoWater">Kelp's <c>canGrowInto</c>, the water block; the rest grow into air.</param>
    /// <param name="Berries">Cave vines, whose new tip has berries one time in nine.</param>
    /// <param name="NetherVinesBonemeal">Weeping and twisting vines' bone meal count, rather than one block.</param>
    public readonly record struct Head(double GrowPerTickProbability, bool GrowsIntoWater, bool Berries,
        bool NetherVinesBonemeal);

    public static readonly IReadOnlyDictionary<Identifier, Head> Heads = new Dictionary<Identifier, Head> {
        ["minecraft:kelp"] = new(0.14, true, false, false),
        ["minecraft:cave_vines"] = new(0.1, false, true, false),
        ["minecraft:weeping_vines"] = new(0.1, false, false, true),
        ["minecraft:twisting_vines"] = new(0.1, false, false, true)
    };

    public virtual BlockClass VanillaClass => BlockClass.GrowingPlantHeadBlock;

    public virtual void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!Growth.CanSurvive(world, state, pos)) {
            world.DestroyBlock(pos, true);
        }
    }

    public virtual void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!Heads.TryGetValue(state.Identifier, out Head head)
            || !GrowingPlantPlacementRule.Families.TryGetValue(state.Identifier, out GrowingPlantPlacementRule.Family family)) {
            return;
        }

        if (Growth.AgeOf(state) < MaxAge && random.NextDouble() < head.GrowPerTickProbability) {
            Vec3<int> growthPos = pos.GetBlockTowards(family.Growth);
            if (CanGrowInto(head, Growth.At(world, growthPos))) {
                Growth.Set(world, growthPos, GrowIntoState(head, state, world.Random));
            }
        }
    }

    /// <summary><c>getGrowIntoState</c>: the age cycled on by one.</summary>
    private static IBlock GrowIntoState(Head head, IBlock from, RandomSource random) {
        IBlock grown = ((IAged)from).WithAge((Growth.AgeOf(from) + 1) % (MaxAge + 1));
        return head.Berries && grown is IBerried vines ? vines.WithBerries(random.NextFloat() < 0.11F) : grown;
    }

    private static bool CanGrowInto(Head head, IBlock state) {
        return head.GrowsIntoWater ? state.Identifier == Block.Water.Identifier : state.Air;
    }

    public virtual bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) {
        if (Heads.TryGetValue(state.Identifier, out Head head) && head.Berries) {
            return state is IBerried { Berries: false };
        }

        return HeadValidTarget(state, world, pos);
    }

    public virtual bool IsBonemealSuccess(IBlock state, World world, Vec3<int> pos, RandomSource random) => true;

    public virtual void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (Heads.TryGetValue(state.Identifier, out Head head) && head.Berries) {
            Growth.Set(world, pos, ((IBerried)state).WithBerries(true), flags: BlockUpdateFlags.Clients);
            return;
        }

        HeadPerformBonemeal(state, world, pos, random);
    }

    public virtual BonemealType Type => BonemealType.Grower;

    /// <summary><c>GrowingPlantHeadBlock.isValidBonemealTarget</c>.</summary>
    internal static bool HeadValidTarget(IBlock state, World world, Vec3<int> pos) {
        if (!Heads.TryGetValue(state.Identifier, out Head head)
            || !GrowingPlantPlacementRule.Families.TryGetValue(state.Identifier, out GrowingPlantPlacementRule.Family family)) {
            return false;
        }

        Vec3<int> growthPos = pos.GetBlockTowards(family.Growth);
        return CanGrowInto(head, Growth.At(world, growthPos)) && Growth.InsideBuildHeight(world, growthPos);
    }

    /// <summary><c>GrowingPlantHeadBlock.performBonemeal</c>: one block for kelp, a run for the nether vines.</summary>
    internal static void HeadPerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!Heads.TryGetValue(state.Identifier, out Head head)
            || !GrowingPlantPlacementRule.Families.TryGetValue(state.Identifier, out GrowingPlantPlacementRule.Family family)) {
            return;
        }

        Vec3<int> forwardPos = pos.GetBlockTowards(family.Growth);
        int nextAge = Math.Min(Growth.AgeOf(state) + 1, MaxAge);
        int blocksToGrow = head.NetherVinesBonemeal ? NetherVinesBlocksToGrow(random) : 1;

        for (int i = 0; i < blocksToGrow && CanGrowInto(head, Growth.At(world, forwardPos))
                        && Growth.InsideBuildHeight(world, forwardPos); i++) {
            Growth.Set(world, forwardPos, ((IAged)state).WithAge(nextAge));
            forwardPos = forwardPos.GetBlockTowards(family.Growth);
            nextAge = Math.Min(nextAge + 1, MaxAge);
        }
    }

    /// <summary><c>NetherVines.getBlocksToGrowWhenBonemealed</c>.</summary>
    private static int NetherVinesBlocksToGrow(RandomSource random) {
        double growProbability = 1.0;
        int count;
        for (count = 0; random.NextDouble() < growProbability; count++) {
            growProbability *= 0.826;
        }

        return count;
    }
}

/// <summary>
/// <c>GrowingPlantBodyBlock</c>: the stalk behind a growing tip. Breaks a tick after losing its support,
/// and bone meal on it is bone meal on its tip, except a cave vine's, which grows berries where it is.
/// </summary>
public sealed class GrowingPlantBodyTickRule : IBlockTickRule, IBonemealableRule {
    public BlockClass VanillaClass => BlockClass.GrowingPlantBodyBlock;

    public void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (!Growth.CanSurvive(world, state, pos)) {
            world.DestroyBlock(pos, true);
        }
    }

    public bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) {
        if (state is IBerried berried) {
            return !berried.Berries;
        }

        return HeadPos(state, world, pos) is { } head
               && GrowingPlantHeadTickRule.HeadValidTarget(Growth.At(world, head), world, head);
    }

    public void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (state is IBerried berried) {
            Growth.Set(world, pos, berried.WithBerries(true), flags: BlockUpdateFlags.Clients);
            return;
        }

        if (HeadPos(state, world, pos) is { } head) {
            GrowingPlantHeadTickRule.HeadPerformBonemeal(Growth.At(world, head), world, head, random);
        }
    }

    /// <summary>
    /// <c>BlockUtil.getTopConnectedBlock</c>: along the growth direction over the stalk, to the head if the
    /// run ends in one.
    /// </summary>
    private static Vec3<int>? HeadPos(IBlock body, World world, Vec3<int> pos) {
        if (!GrowingPlantPlacementRule.Families.TryGetValue(body.Identifier, out GrowingPlantPlacementRule.Family family)) {
            return null;
        }

        Vec3<int> forward = pos;
        IBlock forwardState;
        do {
            forward = forward.GetBlockTowards(family.Growth);
            forwardState = Growth.At(world, forward);
        } while (forwardState.Identifier == family.Body);

        return forwardState.Identifier == family.Head ? forward : null;
    }
}
