using ManagedServer.Worlds;
using Minecraft.Data.ChickenVariant;
using Minecraft.Data.Components;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>Vanilla's <c>Chicken</c>, without the flapping, which is client side, and without jockeys.</summary>
public class Chicken : Animal {
    public Chicken(IEntityType? type = null) : base(type ?? EntityType.Chicken) {
        EggTime = Random.NextInt(6000) + 6000;
        SetPathfindingMalus(PathType.Water, 0.0f);
    }

    public IChickenVariant Variant { get; set; } = ChickenVariant.Temperate;

    /// <summary>Ticks until the next egg, vanilla's <c>eggTime</c>: five to ten minutes.</summary>
    public int EggTime { get; set; }

    public override bool IsFood(ItemStack stack) {
        return IsIn(stack, AnimalTags.ChickenFood);
    }

    /// <summary><c>Chicken.BABY_DIMENSIONS</c>.</summary>
    protected override (float Width, float Height) BabyDimensions => (0.3f, 0.4f);

    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        Chicken baby = new(Type);
        if (partner is Chicken partnerChicken) {
            baby.Variant = Random.NextBoolean() ? Variant : partnerChicken.Variant;
        }

        return baby;
    }

    public override object? GetComponent(IDataComponent component) {
        return component.Equals(DataComponent.ChickenVariant) ? Variant : base.GetComponent(component);
    }
}
