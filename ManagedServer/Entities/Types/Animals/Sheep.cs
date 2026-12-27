using ManagedServer.Worlds;
using Minecraft.Data.Components;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>Vanilla's <c>Sheep</c>. The colour and the sheared flag share one synched byte.</summary>
public class Sheep(IEntityType? type = null) : Animal(type ?? EntityType.Sheep, new SheepMeta(Wool: 0)) {
    private sbyte Wool => ((SheepMeta)Meta).Wool ?? 0;

    /// <summary><c>getColor</c>/<c>setColor</c>: the low four bits.</summary>
    public DyeColor Color {
        get => (DyeColor)(Wool & 15);
        set => Meta = (SheepMeta)Meta with { Wool = (sbyte)((Wool & 240) | ((int)value & 15)) };
    }

    /// <summary><c>isSheared</c>/<c>setSheared</c>: bit sixteen.</summary>
    public bool Sheared {
        get => (Wool & 16) != 0;
        set => Meta = (SheepMeta)Meta with { Wool = (sbyte)(value ? Wool | 16 : Wool & -17) };
    }

    /// <summary>
    /// The goal that eats grass, vanilla's <c>eatBlockGoal</c> field, which the head animation reads.
    /// Set by whatever installs the goals; null on a sheep given none.
    /// </summary>
    public Ai.Goals.Impl.EatBlockGoal? EatBlockGoal { get; set; }

    public override bool IsFood(ItemStack stack) {
        return IsIn(stack, AnimalTags.SheepFood);
    }

    /// <summary><c>Sheep.BABY_DIMENSIONS</c>.</summary>
    protected override (float Width, float Height) BabyDimensions => (0.45f, 0.65f);

    /// <summary><c>readyForShearing</c>.</summary>
    public bool ReadyForShearing => !Sheared && !IsBaby;

    /// <summary>
    /// <c>Sheep.getBreedOffspring</c>: the lamb's colour is what the two parents' dyes craft into, or one
    /// of theirs at random. <see cref="MixColors"/> is that lookup and is null without recipes, which
    /// leaves the random half alone.
    /// </summary>
    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        Sheep lamb = new(Type);
        DyeColor first = Color;
        DyeColor second = ((Sheep)partner).Color;
        lamb.Color = MixColors?.Invoke(first, second) ?? (world.Random.NextBoolean() ? first : second);
        return lamb;
    }

    /// <summary>
    /// <c>DyeColor.findColorMixInRecipes</c>: what crafting two dyes of these colours together gives,
    /// or null. Supplied by whoever has the recipes; the breeding feature sets it.
    /// </summary>
    public Func<DyeColor, DyeColor, DyeColor?>? MixColors { get; set; }

    /// <summary>
    /// <c>Sheep.ate</c>: eating grass regrows the wool and buys a lamb a minute. <c>Mob.ate</c> is empty.
    /// </summary>
    public void Ate() {
        Sheared = false;
        if (CanAgeUp) {
            AgeUp(60);
        }
    }

    /// <summary>
    /// <c>Sheep.finalizeSpawn</c>: a colour from <c>SheepColorSpawnRules</c>. <b>Divergence:</b> the
    /// table is chosen by whether the biome is in <c>spawns_warm_variant_farm_animals</c> or
    /// <c>spawns_cold_variant_farm_animals</c>, and the world here has no biome lookup, so every sheep
    /// is drawn from the temperate table: mostly white, a few greys, black and brown, one in five
    /// hundred of the white share pink.
    /// </summary>
    public override void FinalizeSpawn(World world) {
        Color = TemperateSpawnColor(world.Random);
        base.FinalizeSpawn(world);
    }

    /// <summary>
    /// <c>SheepColorSpawnRules.TEMPERATE_SPAWN_CONFIGURATION</c>: two nested <c>WeightedList</c> draws.
    /// </summary>
    public static DyeColor TemperateSpawnColor(RandomSource random) {
        int pick = random.NextInt(5 + 5 + 5 + 3 + 82);
        if (pick < 5) {
            return DyeColor.Black;
        }

        if (pick < 10) {
            return DyeColor.Gray;
        }

        if (pick < 15) {
            return DyeColor.LightGray;
        }

        if (pick < 18) {
            return DyeColor.Brown;
        }

        return random.NextInt(499 + 1) < 499 ? DyeColor.White : DyeColor.Pink;
    }

    public override object? GetComponent(IDataComponent component) {
        return component.Equals(DataComponent.SheepColor) ? Color : base.GetComponent(component);
    }
}
