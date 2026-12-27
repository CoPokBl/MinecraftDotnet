using Minecraft.Schemas;

namespace ManagedServer.Entities.Types.Animals;

/// <summary>
/// The <c>minecraft:item</c> and <c>minecraft:block</c> tags the farm animals ask about, vanilla's
/// <c>ItemTags</c> and <c>BlockTags</c> members of the same names.
/// </summary>
public static class AnimalTags {
    public static readonly Identifier CowFood = "minecraft:cow_food";
    public static readonly Identifier PigFood = "minecraft:pig_food";
    public static readonly Identifier SheepFood = "minecraft:sheep_food";
    public static readonly Identifier ChickenFood = "minecraft:chicken_food";

    /// <summary>The block tag <c>EatBlockGoal</c> eats from at the sheep's feet.</summary>
    public static readonly Identifier EdibleForSheep = "minecraft:edible_for_sheep";
}
