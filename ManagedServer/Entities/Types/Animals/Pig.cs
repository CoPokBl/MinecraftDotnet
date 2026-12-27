using ManagedServer.Worlds;
using Minecraft.Data.Components;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.PigVariant;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// Vanilla's <c>Pig</c>, without the saddle and the riding: nothing here rides anything.
/// </summary>
public class Pig(IEntityType? type = null) : Animal(type ?? EntityType.Pig) {
    public IPigVariant Variant { get; set; } = PigVariant.Temperate;

    public override bool IsFood(ItemStack stack) {
        return IsIn(stack, AnimalTags.PigFood);
    }

    /// <summary><c>Pig.BABY_DIMENSIONS</c>.</summary>
    protected override (float Width, float Height) BabyDimensions => (0.45f, 0.45f);

    public override AgeableMob GetBreedOffspring(World world, AgeableMob partner) {
        Pig baby = new(Type);
        if (partner is Pig partnerPig) {
            baby.Variant = Random.NextBoolean() ? Variant : partnerPig.Variant;
        }

        return baby;
    }

    public override object? GetComponent(IDataComponent component) {
        return component.Equals(DataComponent.PigVariant) ? Variant : base.GetComponent(component);
    }
}
