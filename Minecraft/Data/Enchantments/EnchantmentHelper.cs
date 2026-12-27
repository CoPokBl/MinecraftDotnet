using Minecraft.Data.EnchantmentEffects;
using Minecraft.Data.EnchantmentEffects.Types;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace Minecraft.Data.Enchantments;

/// <summary>
/// The item filtered halves of vanilla's <c>EnchantmentHelper</c>: a number run through every
/// enchantment on one stack, each applying the entries of one effect component whose requirements the
/// stack meets. What an enchantment does is the registry's statement, never this class's.
/// <p/>
/// The random source is the level's own upstream (<c>serverLevel.getRandom()</c>), and it
/// is the one both the requirements and the value steps draw from.
/// </summary>
public static class EnchantmentHelper {
    /// <summary>
    /// <c>EnchantmentHelper.processDurabilityChange</c>: how much of <paramref name="amount"/> wear
    /// actually lands, which is Unbreaking. Truncated to an int at the end, not per enchantment.
    /// </summary>
    public static int ProcessDurabilityChange(ItemStack item, int amount, RandomSource random,
        MinecraftRegistry registry) {
        return (int)ModifyItemFilteredCount(ConditionalValueEnchantmentEffect.ItemDamage, item, amount, random,
            registry);
    }

    /// <summary>
    /// <c>EnchantmentHelper.modifyDurabilityToRepairFromXp</c>: how many points of damage
    /// <paramref name="durability"/> experience repairs, which is Mending's doubling. Never negative.
    /// </summary>
    public static int ModifyDurabilityToRepairFromXp(ItemStack item, int durability, RandomSource random,
        MinecraftRegistry registry) {
        return Math.Max(0, (int)ModifyItemFilteredCount(ConditionalValueEnchantmentEffect.RepairWithXp, item,
            durability, random, registry));
    }

    /// <summary>
    /// <c>processAmmoUse</c>: how much of <paramref name="ammo"/> a shot from <paramref name="weapon"/>
    /// spends. The enchantments are the weapon's and the requirements are tested on the ammunition, which
    /// is how Infinity spares arrows and not tipped ones.
    /// </summary>
    public static int ProcessAmmoUse(ItemStack weapon, ItemStack ammo, int count, RandomSource random,
        MinecraftRegistry registry) {
        return (int)ModifyItemFilteredCount(ConditionalValueEnchantmentEffect.AmmoUse, weapon, ammo, count, random, registry);
    }

    /// <summary><c>getPiercingCount</c>: Piercing's level from the weapon, tested on the ammunition.</summary>
    public static int GetPiercingCount(ItemStack weapon, ItemStack ammo, RandomSource random, MinecraftRegistry registry) {
        return (int)ModifyItemFilteredCount(ConditionalValueEnchantmentEffect.ProjectilePiercing, weapon, ammo, 0,
            random, registry);
    }

    /// <summary>
    /// <c>modifyDamage</c>, <c>modifyKnockback</c>, <c>processProjectileCount</c> and
    /// <c>processProjectileSpread</c>: <paramref name="value"/> through every enchantment on
    /// <paramref name="item"/> that carries <paramref name="component"/>, its requirements tested against
    /// <paramref name="context"/>. The context is the caller's to build, since the entities in it are not
    /// this library's: a damage context holds the victim as <c>this</c> and the source's two entities.
    /// </summary>
    public static float ModifyFilteredValue(string component, ItemStack item, LootContext context, float value,
        RandomSource random) {
        foreach ((IEnchantment enchantment, int level) in item.GetOrDefault(DataComponent.Enchantments, [])) {
            foreach (IEnchantmentEffect effect in enchantment.Effects) {
                if (effect is not ConditionalValueEnchantmentEffect conditional || conditional.Id != component) {
                    continue;
                }

                foreach (ConditionalValueEnchantmentEffect.Entry entry in conditional.Entries) {
                    if (entry.Matches(context)) {
                        value = entry.Effect.Process(level, random, value);
                    }
                }
            }
        }

        return value;
    }

    /// <summary>
    /// <c>onProjectileSpawned</c> reduced to what <see cref="ProjectileSpawnedEnchantmentEffect"/> can
    /// hold: how many seconds the projectile is set alight for, the longest of every matching ignite, or
    /// zero.
    /// </summary>
    public static float ProjectileIgniteSeconds(ItemStack weapon, LootContext context) {
        float seconds = 0;
        foreach ((IEnchantment enchantment, int level) in weapon.GetOrDefault(DataComponent.Enchantments, [])) {
            foreach (IEnchantmentEffect effect in enchantment.Effects) {
                if (effect is not ProjectileSpawnedEnchantmentEffect spawned) {
                    continue;
                }

                foreach (ProjectileSpawnedEnchantmentEffect.Entry entry in spawned.Entries) {
                    if (entry.Matches(context)) {
                        seconds = Math.Max(seconds, entry.IgniteSeconds.Calculate(level));
                    }
                }
            }
        }

        return seconds;
    }

    private static float ModifyItemFilteredCount(string component, ItemStack enchanted, ItemStack tested, float value,
        RandomSource random, MinecraftRegistry registry) {
        LootContext context = new(Block.Air, Vec3<int>.Zero, random, registry) { Tool = tested };
        return ModifyFilteredValue(component, enchanted, context, value, random);
    }

    /// <summary><c>effects().has(component)</c>: whether the enchantment carries the component at all, with entries or not.</summary>
    public static bool Has(IEnchantment enchantment, string component) {
        return enchantment.Effects.Any(effect => effect.Id == component);
    }

    /// <summary>
    /// <c>runIterationOnItem</c> over <c>Enchantment.modifyItemFilteredCount</c>. The requirements are
    /// tested in the <c>enchanted_item</c> context, which holds the tool and nothing else; the block and
    /// position on <see cref="LootContext"/> are unused by every condition
    /// <see cref="EnchantmentRequirements"/> accepts.
    /// </summary>
    private static float ModifyItemFilteredCount(string component, ItemStack item, float value,
        RandomSource random, MinecraftRegistry registry) {
        LootContext context = new(Block.Air, Vec3<int>.Zero, random, registry) { Tool = item };

        foreach ((IEnchantment enchantment, int level) in item.GetOrDefault(DataComponent.Enchantments, [])) {
            foreach (IEnchantmentEffect effect in enchantment.Effects) {
                if (effect is not ConditionalValueEnchantmentEffect conditional || conditional.Id != component) {
                    continue;
                }

                foreach (ConditionalValueEnchantmentEffect.Entry entry in conditional.Entries) {
                    if (entry.Matches(context)) {
                        value = entry.Effect.Process(level, random, value);
                    }
                }
            }
        }

        return value;
    }
}
