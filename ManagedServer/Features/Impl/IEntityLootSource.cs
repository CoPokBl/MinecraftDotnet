using Minecraft.Data.Entities;
using Minecraft.Data.Loot;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Where <see cref="MobLootFeature"/> gets an entity's death loot from, the entity counterpart of
/// <see cref="IBlockLootSource"/> and a seam for the same reason.
/// </summary>
public interface IEntityLootSource {
    /// <summary>
    /// The table a type loots from, vanilla's <c>EntityType.getDefaultLootTable</c>, or null for one
    /// that drops nothing.
    /// </summary>
    LootTable? TableFor(IEntityType type);

    /// <summary>A table by its id, for a <c>loot_table</c> entry naming another.</summary>
    LootTable? Table(Identifier id);

    /// <summary>
    /// What a stack smelts into, for <c>furnace_smelt</c>. Null leaves it raw, which is what vanilla
    /// does for an item with no recipe.
    /// </summary>
    ItemStack? Smelt(ItemStack stack);
}

/// <summary>An <see cref="IEntityLootSource"/> with some types answered from a table of its own.</summary>
public sealed class OverriddenEntityLoot(
    IEntityLootSource inner,
    IReadOnlyDictionary<Identifier, LootTable?> overrides) : IEntityLootSource {

    public LootTable? TableFor(IEntityType type) {
        return overrides.TryGetValue(type.Identifier, out LootTable? table) ? table : inner.TableFor(type);
    }

    public LootTable? Table(Identifier id) {
        return inner.Table(id);
    }

    public ItemStack? Smelt(ItemStack stack) {
        return inner.Smelt(stack);
    }
}
