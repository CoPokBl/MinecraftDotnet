using System.Text.Json;
using ManagedServer.Terrain.Features.Values;
using Minecraft.Data.Enchantments;
using Minecraft.Data.Generated;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Tags;

namespace ManagedServer.Spawning;

/// <summary>
/// An <c>enchantment_provider</c>: <c>by_cost_with_difficulty</c>, <c>by_cost</c> or <c>single</c>, as the
/// pack writes it.
/// </summary>
public abstract record EnchantmentProvider {
    public static EnchantmentProvider Parse(JsonElement element) {
        string type = Identifier.Parse(element.GetProperty("type").GetString()!).Key;
        return type switch {
            "by_cost_with_difficulty" => new ByCostWithDifficulty(HolderSetOf(element.GetProperty("enchantments")),
                element.GetProperty("min_cost").GetInt32(), element.GetProperty("max_cost_span").GetInt32()),
            "by_cost" => new ByCost(HolderSetOf(element.GetProperty("enchantments")), ValueParser.ParseInt(element.GetProperty("cost"))),
            "single" => new Single(Identifier.Parse(element.GetProperty("enchantment").GetString()!),
                ValueParser.ParseInt(element.GetProperty("level"))),
            _ => throw new FormatException($"There is no enchantment provider type \"{type}\".")
        };
    }

    private static HolderSet HolderSetOf(JsonElement element) {
        if (element.ValueKind == JsonValueKind.String) {
            string value = element.GetString()!;
            return value.StartsWith('#')
                ? new HolderSet.Tag(Identifier.Parse(value[1..]))
                : new HolderSet.Direct([Identifier.Parse(value)]);
        }

        return new HolderSet.Direct(element.EnumerateArray().Select(e => Identifier.Parse(e.GetString()!)).ToArray());
    }

    /// <summary><c>EnchantmentsByCostWithDifficulty</c>: a cost from the minimum up by the special multiplier's share of the span.</summary>
    public sealed record ByCostWithDifficulty(HolderSet Enchantments, int MinCost, int MaxCostSpan) : EnchantmentProvider;

    /// <summary><c>EnchantmentsByCost</c>.</summary>
    public sealed record ByCost(HolderSet Enchantments, IIntProvider Cost) : EnchantmentProvider;

    /// <summary><c>SingleEnchantment</c>.</summary>
    public sealed record Single(Identifier Enchantment, IIntProvider Level) : EnchantmentProvider;
}

/// <summary>
/// <c>EnchantmentHelper.enchantItemFromProvider</c> and <c>selectEnchantment</c>, which is how a spawned
/// mob's equipment is enchanted.
/// </summary>
/// <remarks>
/// The candidates are walked in the holder set's order, which for a tag is the order its file lists
/// them, because the weighted draw walks the same list.
/// </remarks>
public static class MobEnchanting {
    /// <summary>Well known providers, <c>VanillaEnchantmentProviders</c>.</summary>
    public static readonly Identifier MobSpawnEquipment = "minecraft:mob_spawn_equipment";

    public static readonly Identifier PillagerSpawnCrossbow = "minecraft:pillager_spawn_crossbow";

    /// <summary>
    /// <c>enchantItemFromProvider</c>: the stack with the provider's enchantments upgraded into the ones it
    /// already had. A provider the pack lacks leaves it alone.
    /// </summary>
    public static ItemStack EnchantFromProvider(ItemStack stack, Identifier providerId, VanillaSpawnData data,
        DifficultyInstance difficulty, RandomSource random) {

        if (data.GetEnchantmentProvider(providerId) is not { } provider) {
            return stack;
        }

        MinecraftRegistry registry = data.Registry;
        List<(IEnchantment Enchantment, int Level)> enchantments = [..stack.GetOrDefault(DataComponent.Enchantments, [])];
        switch (provider) {
            case EnchantmentProvider.ByCostWithDifficulty byDifficulty: {
                float modifier = difficulty.SpecialMultiplier;
                int cost = random.NextIntBetweenInclusive(byDifficulty.MinCost, byDifficulty.MinCost + (int)(modifier * byDifficulty.MaxCostSpan));
                foreach ((IEnchantment enchantment, int level) in SelectEnchantment(registry, random, stack, cost, Resolve(registry, byDifficulty.Enchantments))) {
                    Upgrade(enchantments, enchantment, level);
                }

                break;
            }
            case EnchantmentProvider.ByCost byCost: {
                int cost = byCost.Cost.Sample(random);
                foreach ((IEnchantment enchantment, int level) in SelectEnchantment(registry, random, stack, cost, Resolve(registry, byCost.Enchantments))) {
                    Upgrade(enchantments, enchantment, level);
                }

                break;
            }
            case EnchantmentProvider.Single single: {
                IEnchantment enchantment = registry.Enchantments[single.Enchantment];
                Upgrade(enchantments, enchantment, Math.Clamp(single.Level.Sample(random), 1, enchantment.MaxLevel));
                break;
            }
        }

        return stack.With(DataComponent.Enchantments, enchantments.ToArray());
    }

    /// <summary><c>ItemEnchantments.Mutable.upgrade</c>: the higher of the two levels, capped at 255.</summary>
    private static void Upgrade(List<(IEnchantment Enchantment, int Level)> enchantments, IEnchantment enchantment, int level) {
        if (level <= 0) {
            return;
        }

        int capped = Math.Min(level, 255);
        int at = enchantments.FindIndex(e => e.Enchantment.Identifier == enchantment.Identifier);
        if (at < 0) {
            enchantments.Add((enchantment, capped));
        } else {
            enchantments[at] = (enchantment, Math.Max(enchantments[at].Level, capped));
        }
    }

    private static IEnumerable<IEnchantment> Resolve(MinecraftRegistry registry, HolderSet set) {
        IEnumerable<Identifier> ids = set switch {
            HolderSet.Tag tag => registry.Enchantments.Tags.Contains(tag.TagName)
                ? registry.Enchantments.Tags[tag.TagName].GetValueIds(registry)
                : [],
            HolderSet.Direct direct => direct.Entries,
            _ => []
        };
        return ids.Where(registry.Enchantments.Contains).Select(id => registry.Enchantments[id]);
    }

    /// <summary>
    /// <c>EnchantmentHelper.selectEnchantment</c>: the cost moved by the item's enchantability and a
    /// spread, the first pick by weight, then more while <c>nextInt(50)</c> stays within a halving cost,
    /// each after dropping what is incompatible with the last pick.
    /// </summary>
    public static List<(IEnchantment Enchantment, int Level)> SelectEnchantment(MinecraftRegistry registry, RandomSource random,
        ItemStack stack, int cost, IEnumerable<IEnchantment> source) {

        List<(IEnchantment Enchantment, int Level)> results = [];
        if (!stack.Has(DataComponent.Enchantable)) {
            return results;
        }

        int enchantable = stack.Get(DataComponent.Enchantable);
        cost += 1 + random.NextInt(enchantable / 4 + 1) + random.NextInt(enchantable / 4 + 1);
        float randomSpan = (random.NextFloat() + random.NextFloat() - 1.0f) * 0.15f;
        cost = Math.Clamp(JavaRound(cost + cost * randomSpan), 1, int.MaxValue);

        List<(IEnchantment Enchantment, int Level)> available = AvailableEnchantmentResults(registry, cost, stack, source);
        if (available.Count == 0) {
            return results;
        }

        if (WeightedPick(random, available) is { } first) {
            results.Add(first);
        }

        while (random.NextInt(50) <= cost) {
            if (results.Count > 0) {
                (IEnchantment last, _) = results[^1];
                available.RemoveAll(e => !AreCompatible(registry, last, e.Enchantment));
            }

            if (available.Count == 0) {
                break;
            }

            if (WeightedPick(random, available) is { } next) {
                results.Add(next);
            }

            cost /= 2;
        }

        return results;
    }

    /// <summary><c>Math.round(float)</c>: floor of the value plus a half.</summary>
    private static int JavaRound(float value) => (int)MathF.Floor(value + 0.5f);

    /// <summary><c>WeightedRandom.getRandomItem</c>: no draw for a zero total.</summary>
    private static (IEnchantment, int)? WeightedPick(RandomSource random, List<(IEnchantment Enchantment, int Level)> items) {
        int total = items.Sum(item => item.Enchantment.Weight);
        if (total == 0) {
            return null;
        }

        int selection = random.NextInt(total);
        foreach ((IEnchantment enchantment, int level) in items) {
            selection -= enchantment.Weight;
            if (selection < 0) {
                return (enchantment, level);
            }
        }

        return null;
    }

    /// <summary>
    /// <c>getAvailableEnchantmentResults</c>: each enchantment the stack is a primary item for, at the
    /// highest level whose cost range holds the cost.
    /// </summary>
    private static List<(IEnchantment, int)> AvailableEnchantmentResults(MinecraftRegistry registry, int cost, ItemStack stack, IEnumerable<IEnchantment> source) {
        List<(IEnchantment, int)> results = [];
        bool isBook = stack.Type.Identifier == Item.Book.Identifier;
        foreach (IEnchantment enchantment in source) {
            if (!IsPrimaryItem(registry, enchantment, stack) && !isBook) {
                continue;
            }

            for (int level = enchantment.MaxLevel; level >= 1; level--) {
                if (cost >= MinCost(enchantment, level) && cost <= MaxCost(enchantment, level)) {
                    results.Add((enchantment, level));
                    break;
                }
            }
        }

        return results;
    }

    private static int MinCost(IEnchantment enchantment, int level) {
        return enchantment.MinCost.Base + enchantment.MinCost.PerLevelAboveFirst * (level - 1);
    }

    private static int MaxCost(IEnchantment enchantment, int level) {
        return enchantment.MaxCost.Base + enchantment.MaxCost.PerLevelAboveFirst * (level - 1);
    }

    /// <summary><c>Enchantment.isPrimaryItem</c>: supported, and in the primary items when it names any.</summary>
    private static bool IsPrimaryItem(MinecraftRegistry registry, IEnchantment enchantment, ItemStack stack) {
        Identifier item = stack.Type.Identifier;
        return InSet(registry, registry.Items.Tags, enchantment.SupportedItems, item)
               && (enchantment.PrimaryItems is null || InSet(registry, registry.Items.Tags, enchantment.PrimaryItems, item));
    }

    /// <summary><c>Enchantment.areCompatible</c>: not the same, and neither excludes the other.</summary>
    private static bool AreCompatible(MinecraftRegistry registry, IEnchantment a, IEnchantment b) {
        return a.Identifier != b.Identifier
               && (a.ExclusiveSet is null || !InSet(registry, registry.Enchantments.Tags, a.ExclusiveSet, b.Identifier))
               && (b.ExclusiveSet is null || !InSet(registry, registry.Enchantments.Tags, b.ExclusiveSet, a.Identifier));
    }

    private static bool InSet(MinecraftRegistry registry, Minecraft.Registry.Tags.RegistryTagContainer tags, HolderSet set, Identifier id) {
        return set switch {
            HolderSet.Tag tag => TagSets.Of(registry, tags, tag.TagName).Contains(id),
            HolderSet.Direct direct => direct.Entries.Contains(id),
            _ => false
        };
    }
}
