using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking.Rules;

/// <summary>
/// <c>CropBlock</c>: wheat, carrots and potatoes, and through the two subclasses beetroot and the
/// torchflower crop. Grows a stage at a time on random ticks in enough light, faster on wet farmland and
/// in rows, and takes two to five stages from bone meal.
/// </summary>
public class CropTickRule : IBlockTickRule, IBonemealableRule {
    private static readonly Identifier GrowsCrops = "minecraft:grows_crops";

    public virtual BlockClass VanillaClass => BlockClass.CropBlock;

    /// <summary><c>getMaxAge</c>.</summary>
    protected virtual int MaxAge => 7;

    /// <summary><c>getStateForAge</c>: the block's default state at that age.</summary>
    protected virtual IBlock StateForAge(World world, IBlock crop, int age) {
        return ((IAged)Growth.Default(world, crop.Identifier)).WithAge(age);
    }

    /// <summary><c>getBonemealAgeIncrease</c>, drawn from the level's random rather than the one passed in.</summary>
    protected virtual int BonemealAgeIncrease(World world) => Mth.NextInt(world.Random, 2, 5);

    private bool IsMaxAge(IBlock state) => Growth.AgeOf(state) >= MaxAge;

    public virtual void Tick(IBlock state, World world, Vec3<int> pos, RandomSource random) { }

    public virtual void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (world.GetRawBrightness(pos, 0) < 9) {
            return;
        }

        int age = Growth.AgeOf(state);
        if (age >= MaxAge) {
            return;
        }

        float growthSpeed = GetGrowthSpeed(state, world, pos);
        if (random.NextInt((int)(25.0F / growthSpeed) + 1) == 0) {
            Growth.Set(world, pos, StateForAge(world, state, age + 1), flags: Minecraft.Placement.BlockUpdateFlags.Clients);
        }
    }

    /// <summary><c>growCrops</c>.</summary>
    public void GrowCrops(World world, Vec3<int> pos, IBlock state) {
        int age = Math.Min(MaxAge, Growth.AgeOf(state) + BonemealAgeIncrease(world));
        Growth.Set(world, pos, StateForAge(world, state, age), flags: Minecraft.Placement.BlockUpdateFlags.Clients);
    }

    /// <summary>
    /// <c>CropBlock.getGrowthSpeed</c>: one, plus a point for each of the nine blocks below that grows
    /// crops (three if it is wet), the eight around the middle counting a quarter, then halved when the
    /// same crop is beside it on both axes or, failing that, on a diagonal. Float arithmetic throughout,
    /// as vanilla's is: the result is divided into 25 and truncated.
    /// </summary>
    public static float GetGrowthSpeed(IBlock type, World world, Vec3<int> pos) {
        float speed = 1.0F;
        Vec3<int> below = pos.Below();

        for (int xx = -1; xx <= 1; xx++) {
            for (int zz = -1; zz <= 1; zz++) {
                float blockSpeed = 0.0F;
                IBlock blockState = Growth.At(world, below.Offset(xx, 0, zz));
                if (Growth.InTag(world, GrowsCrops, blockState)) {
                    blockSpeed = 1.0F;
                    if (blockState is IMoist { Moisture: > 0 }) {
                        blockSpeed = 3.0F;
                    }
                }

                if (xx != 0 || zz != 0) {
                    blockSpeed /= 4.0F;
                }

                speed += blockSpeed;
            }
        }

        Vec3<int> north = pos.Offset(0, 0, -1);
        Vec3<int> south = pos.Offset(0, 0, 1);
        Vec3<int> west = pos.Offset(-1, 0, 0);
        Vec3<int> east = pos.Offset(1, 0, 0);
        bool horizontal = Is(world, west, type) || Is(world, east, type);
        bool vertical = Is(world, north, type) || Is(world, south, type);
        if (horizontal && vertical) {
            speed /= 2.0F;
        } else {
            bool diagonal = Is(world, west.Offset(0, 0, -1), type)
                            || Is(world, east.Offset(0, 0, -1), type)
                            || Is(world, east.Offset(0, 0, 1), type)
                            || Is(world, west.Offset(0, 0, 1), type);
            if (diagonal) {
                speed /= 2.0F;
            }
        }

        return speed;
    }

    private static bool Is(World world, Vec3<int> pos, IBlock type) => Growth.At(world, pos).Identifier == type.Identifier;

    public virtual bool IsValidBonemealTarget(IBlock state, World world, Vec3<int> pos) => !IsMaxAge(state);

    public virtual bool IsBonemealSuccess(IBlock state, World world, Vec3<int> pos, RandomSource random) => true;

    public virtual void PerformBonemeal(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        GrowCrops(world, pos, state);
    }

    public virtual BonemealType Type => BonemealType.Grower;
}

/// <summary>
/// <c>BeetrootBlock</c>: four stages, a third of the random ticks passed on, and a third of the bone meal
/// stages, which comes out as zero or one.
/// </summary>
public sealed class BeetrootTickRule : CropTickRule {
    public override BlockClass VanillaClass => BlockClass.BeetrootBlock;

    protected override int MaxAge => 3;

    public override void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (random.NextInt(3) != 0) {
            base.RandomTick(state, world, pos, random);
        }
    }

    protected override int BonemealAgeIncrease(World world) => base.BonemealAgeIncrease(world) / 3;
}

/// <summary>
/// <c>TorchflowerCropBlock</c>. Its age property only goes to one, and the third stage is a different
/// block: <c>getStateForAge(2)</c> is the torchflower itself.
/// </summary>
public sealed class TorchflowerCropTickRule : CropTickRule {
    public override BlockClass VanillaClass => BlockClass.TorchflowerCropBlock;

    protected override int MaxAge => 2;

    protected override IBlock StateForAge(World world, IBlock crop, int age) {
        return age == 2 ? Block.Torchflower : base.StateForAge(world, crop, age);
    }

    public override void RandomTick(IBlock state, World world, Vec3<int> pos, RandomSource random) {
        if (random.NextInt(3) != 0) {
            base.RandomTick(state, world, pos, random);
        }
    }

    protected override int BonemealAgeIncrease(World world) => 1;
}
