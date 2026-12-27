using Minecraft.Data.Components.Types;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace Minecraft.Data.Loot;

/// <summary><c>LootItemKilledByPlayerCondition</c>: whether <c>LAST_DAMAGE_PLAYER</c> is set at all.</summary>
public sealed record KilledByPlayerCondition : ILootCondition {
    public static readonly KilledByPlayerCondition Instance = new();

    public bool Test(LootContext context) {
        return context.LastDamagePlayer != null;
    }
}

/// <summary>
/// <c>LootItemEntityPropertyCondition</c> with a predicate. No predicate at all passes whatever the
/// target; an empty one only asks that the target is there, which <see cref="EntityPresentCondition"/>
/// is for a block table.
/// </summary>
public sealed record EntityPropertiesCondition(LootEntityTarget Target, EntityPredicate? Predicate) : ILootCondition {
    public bool Test(LootContext context) {
        return Predicate == null || Predicate.Matches(context.Entity(Target), context);
    }
}

/// <summary>
/// <c>DamageSourceCondition</c>: false without both a damage source and an origin, then the predicate.
/// </summary>
public sealed record DamageSourcePropertiesCondition(DamageSourcePredicate? Predicate) : ILootCondition {
    public bool Test(LootContext context) {
        if (context.DamageSource is not { } source || context.Origin == null) {
            return false;
        }

        return Predicate == null || Predicate.Matches(source, context);
    }
}

/// <summary>
/// <c>LootItemRandomChanceWithEnchantedBonusCondition</c>, looting's chance on a rare drop. The level is
/// read off the attacker, not the tool, and a level of zero takes the unenchanted chance rather than
/// evaluating the formula at zero.
/// </summary>
public sealed record RandomChanceWithEnchantedBonusCondition(
    float UnenchantedChance,
    ILevelBasedValue EnchantedChance,
    Identifier Enchantment) : ILootCondition {

    public bool Test(LootContext context) {
        int level = context.AttackingEntity is { IsLiving: true } attacker ? attacker.EnchantmentLevel(Enchantment) : 0;
        float chance = level > 0 ? EnchantedChance.Calculate(level) : UnenchantedChance;
        return context.Random.NextFloat() < chance;
    }
}

/// <summary>
/// <c>EnchantedCountIncreaseFunction</c>, looting's extra meat. The count provider is only asked when
/// the level is not zero, so an unenchanted kill draws nothing here. The rounding is Java's.
/// </summary>
public sealed record EnchantedCountIncreaseFunction(
    ILootCondition? Condition,
    Identifier Enchantment,
    IContextFloatProvider Count,
    int Limit) : LootFunction(Condition) {

    protected override ItemStack Run(ItemStack stack, LootContext context) {
        if (context.AttackingEntity is not { IsLiving: true } attacker) {
            return stack;
        }

        int level = attacker.EnchantmentLevel(Enchantment);
        if (level == 0) {
            return stack;
        }

        // ItemStack.grow goes through getCount, which reads an emptied stack as zero: a spider eye
        // set to -1 and grown by two is one eye, not none.
        float addition = level * Count.GetFloat(context);
        int count = (stack.IsAir() || stack.Count <= 0 ? 0 : stack.Count) + Mth.JavaRound(addition);

        if (Limit > 0 && count > Limit) {
            count = Limit;
        }

        return stack.WithCount(count);
    }
}

/// <summary>
/// <c>SmeltItemFunction</c>, the cooked drop from something that died burning. One smelt result per
/// input item when <paramref name="UseInputCount"/>, capped at the result's stack size.
/// </summary>
public sealed record FurnaceSmeltFunction(ILootCondition? Condition, bool UseInputCount) : LootFunction(Condition) {
    protected override ItemStack Run(ItemStack stack, LootContext context) {
        if (stack.IsAir() || context.Smelt?.Invoke(stack) is not { } result || result.IsAir()) {
            return stack;
        }

        int count = (UseInputCount ? stack.Count : 1) * result.Count;
        return result.WithCount(Math.Min(count, result.GetMaxStackSize()));
    }
}

/// <summary>
/// <c>SetPotionFunction</c>: put a registry potion on the stack's <c>minecraft:potion_contents</c>,
/// keeping whatever custom colour, effects and name it already had.
/// </summary>
public sealed record SetPotionFunction(ILootCondition? Condition, Identifier Potion) : LootFunction(Condition) {
    protected override ItemStack Run(ItemStack stack, LootContext context) {
        PotionContentsComponent.Data current = stack.GetOrNull(DataComponent.PotionContents) ?? new PotionContentsComponent.Data();
        return stack.With(DataComponent.PotionContents, current with { Potion = context.Registry.Potions[Potion] });
    }
}

/// <summary><c>EmptyLootItem</c>: a weighted chance of nothing.</summary>
public sealed record EmptyLootEntry(
    ILootCondition? Condition,
    int Weight,
    int Quality,
    LootFunction? Modifier) : LootSingletonEntry(Condition, Weight, Quality, Modifier) {

    public override void CreateItemStack(Action<ItemStack> output, LootContext context) { }
}

/// <summary>
/// Vanilla's <c>ExpandableContainerBase</c>: one entry for the whole set, or with <c>expand</c> one per
/// member, each carrying the container's weight and quality.
/// </summary>
public abstract record ExpandableLootEntry(
    bool Expanded,
    int Weight,
    int Quality,
    ILootCondition? Condition,
    LootFunction? Modifier) : LootEntryContainer(Condition, Modifier) {

    protected override bool ExpandRaw(LootContext context, List<ILootEntry> output) {
        if (!Expanded) {
            output.Add(new Member(this, CreateAll));
            return true;
        }

        foreach (Action<Action<ItemStack>, LootContext> member in Members(context)) {
            output.Add(new Member(this, member));
        }

        return true;
    }

    /// <summary>What each member produces, in the set's order.</summary>
    protected abstract IEnumerable<Action<Action<ItemStack>, LootContext>> Members(LootContext context);

    private void CreateAll(Action<ItemStack> output, LootContext context) {
        foreach (Action<Action<ItemStack>, LootContext> member in Members(context)) {
            member(output, context);
        }
    }

    private sealed record Member(ExpandableLootEntry Container, Action<Action<ItemStack>, LootContext> Create) : ILootEntry {
        public int GetWeight(float luck) {
            return Math.Max(Mth.Floor(Container.Weight + Container.Quality * luck), 0);
        }

        public void CreateItemStack(Action<ItemStack> output, LootContext context) {
            Create(output, context);
        }
    }
}

/// <summary>
/// <c>NestedLootTable</c> naming tables by id: each rolls whole into this pool's output, on the same
/// random. A table the resolver does not have gives nothing.
/// </summary>
public sealed record NestedTableLootEntry(
    Identifier[] Tables,
    bool Expanded,
    int Weight,
    int Quality,
    ILootCondition? Condition,
    LootFunction? Modifier) : ExpandableLootEntry(Expanded, Weight, Quality, Condition, Modifier) {

    protected override IEnumerable<Action<Action<ItemStack>, LootContext>> Members(LootContext context) {
        foreach (Identifier id in Tables) {
            yield return (output, ctx) => ctx.Tables?.Invoke(id)?.GetRandomItemsRaw(output, ctx);
        }
    }
}

/// <summary><c>TagEntry</c>: one stack of each item in an item tag, in the tag's order.</summary>
public sealed record TagLootEntry(
    Identifier Tag,
    bool Expanded,
    int Weight,
    int Quality,
    ILootCondition? Condition,
    LootFunction? Modifier) : ExpandableLootEntry(Expanded, Weight, Quality, Condition, Modifier) {

    protected override IEnumerable<Action<Action<ItemStack>, LootContext>> Members(LootContext context) {
        if (!context.Registry.Items.Tags.Contains(Tag)) {
            yield break;
        }

        foreach (Identifier item in context.Registry.Items.Tags[Tag].GetValueIds(context.Registry)) {
            yield return (output, ctx) => output(new ItemStack(ctx.Registry.Items[item]));
        }
    }
}
