using Minecraft.Data.Components;
using Minecraft.Data.Enchantments;
using Minecraft.Data.Generated;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace Minecraft.Data.Recipes;

/// <summary>
/// <c>RepairItemRecipe</c>, the special <c>crafting_special_repairitem</c> type: two of the same
/// damageable item anywhere in the grid make one with both durabilities added and a twentieth of the
/// maximum on top. Every enchantment except a curse is lost.
/// </summary>
/// <remarks>
/// The check is for the two durability components and not for <c>isDamageableItem</c>, so an
/// unbreakable pair still combines. Bound to <paramref name="registry"/> for the curse tag, as the
/// other recipe types are for their ingredients.
/// </remarks>
public sealed class RepairItemRecipe(Identifier id, MinecraftRegistry registry) : ICraftingRecipe {
    private static readonly Identifier CurseTag = "minecraft:curse";

    public Identifier Id { get; } = id;

    public PlacementInfo PlacementInfo => PlacementInfo.NotPlaceable;

    public bool Matches(CraftingInput input) {
        return ItemsToCombine(input) != null;
    }

    public ItemStack Assemble(CraftingInput input) {
        if (ItemsToCombine(input) is not var (first, second)) {
            return ItemStack.Air;
        }

        int durability = Math.Max(first.GetMaxDamage(), second.GetMaxDamage());
        int remaining1 = first.GetMaxDamage() - first.GetDamageValue();
        int remaining2 = second.GetMaxDamage() - second.GetDamageValue();
        int remaining = remaining1 + remaining2 + durability * 5 / 100;

        ItemStack result = new ItemStack(first.Type).WithPatched(DataComponent.MaxDamage, durability);
        result = result.WithDamageValue(Math.Max(durability - remaining, 0));

        (IEnchantment, int)[] firstEnchantments = EnchantmentsForCrafting(first);
        (IEnchantment, int)[] secondEnchantments = EnchantmentsForCrafting(second);

        // Sets.union: the first's in order, then the second's that the first does not have.
        List<(IEnchantment, int)> kept = [];
        foreach (IEnchantment enchantment in firstEnchantments.Select(e => e.Item1)
                     .Concat(secondEnchantments.Select(e => e.Item1)
                         .Where(e => firstEnchantments.All(f => f.Item1.Identifier != e.Identifier)))) {
            if (!registry.Enchantments.Tags.Contains(registry, CurseTag, enchantment.Identifier)) {
                continue;
            }

            int level = Math.Max(LevelOf(firstEnchantments, enchantment), LevelOf(secondEnchantments, enchantment));
            if (level > 0) {
                kept.Add((enchantment, Math.Min(level, 255)));
            }
        }

        return kept.Count == 0
            ? result
            : result.With(EnchantmentsComponentOf(result), kept.ToArray());
    }

    /// <summary><c>getItemsToCombine</c>: exactly two items, the second compared against the first.</summary>
    private static (ItemStack, ItemStack)? ItemsToCombine(CraftingInput input) {
        if (input.IngredientCount != 2) {
            return null;
        }

        ItemStack? first = null;
        for (int i = 0; i < input.Size; i++) {
            ItemStack stack = input[i];
            if (stack.IsAir()) {
                continue;
            }

            if (first != null) {
                return CanCombine(first, stack) ? (first, stack) : null;
            }

            first = stack;
        }

        return null;
    }

    private static bool CanCombine(ItemStack first, ItemStack second) {
        return second.Type.Identifier == first.Type.Identifier
               && first.Count == 1
               && second.Count == 1
               && first.Has(DataComponent.MaxDamage)
               && second.Has(DataComponent.MaxDamage)
               && first.Has(DataComponent.Damage)
               && second.Has(DataComponent.Damage);
    }

    /// <summary><c>EnchantmentHelper.getEnchantmentsForCrafting</c>: a book's stored ones, anything else's own.</summary>
    private static (IEnchantment, int)[] EnchantmentsForCrafting(ItemStack item) {
        return item.GetOrDefault(EnchantmentsComponentOf(item), []);
    }

    private static IDataComponent<(IEnchantment, int)[]> EnchantmentsComponentOf(ItemStack item) {
        return item.Type.Identifier == Item.EnchantedBook.Identifier
            ? DataComponent.StoredEnchantments
            : DataComponent.Enchantments;
    }

    private static int LevelOf((IEnchantment, int)[] enchantments, IEnchantment enchantment) {
        foreach ((IEnchantment present, int level) in enchantments) {
            if (present.Identifier == enchantment.Identifier) {
                return level;
            }
        }

        return 0;
    }
}
