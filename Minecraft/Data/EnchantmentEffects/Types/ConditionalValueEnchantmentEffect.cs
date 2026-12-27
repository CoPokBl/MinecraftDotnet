using Minecraft.Data.Loot;
using Minecraft.Registry;
using NBT;
using NBT.Tags;

namespace Minecraft.Data.EnchantmentEffects.Types;

/// <summary>
/// An effect component holding vanilla's <c>List&lt;ConditionalEffect&lt;EnchantmentValueEffect&gt;&gt;</c>:
/// value steps applied in order to a number, each only when its requirements hold against the item.
/// <c>minecraft:item_damage</c> (Unbreaking) and <c>minecraft:repair_with_xp</c> (Mending) are this shape,
/// and so are the other item filtered counts, which take one more entry in <see cref="Components"/>.
/// <p/>
/// The requirements are kept as the tag they arrived in as well as parsed, because this travels to the
/// client inside the enchantment registry and a condition written back from its parse would have to
/// restate every condition type exactly.
/// </summary>
public record ConditionalValueEnchantmentEffect(string Id, ConditionalValueEnchantmentEffect.Entry[] Entries)
    : IEnchantmentEffect {

    /// <summary><c>EnchantmentEffectComponents.ITEM_DAMAGE</c>, what one point of wear becomes.</summary>
    public const string ItemDamage = "minecraft:item_damage";

    /// <summary><c>EnchantmentEffectComponents.REPAIR_WITH_XP</c>, what one point of experience repairs.</summary>
    public const string RepairWithXp = "minecraft:repair_with_xp";

    /// <summary><c>AMMO_USE</c>, how much ammunition a shot spends, which is Infinity.</summary>
    public const string AmmoUse = "minecraft:ammo_use";

    /// <summary><c>PROJECTILE_PIERCING</c>, how many entities a shot passes through.</summary>
    public const string ProjectilePiercing = "minecraft:projectile_piercing";

    /// <summary><c>PROJECTILE_COUNT</c>, how many projectiles a shot fires, which is Multishot.</summary>
    public const string ProjectileCount = "minecraft:projectile_count";

    /// <summary><c>PROJECTILE_SPREAD</c>, the angle in degrees the extra projectiles fan out over.</summary>
    public const string ProjectileSpread = "minecraft:projectile_spread";

    /// <summary><c>DAMAGE</c>, what a hit is worth, which is Sharpness, Smite, Power and the rest.</summary>
    public const string Damage = "minecraft:damage";

    /// <summary><c>KNOCKBACK</c>, how hard a hit pushes, which is Knockback and Punch.</summary>
    public const string Knockback = "minecraft:knockback";

    /// <summary>
    /// The components parsed into this type. They share a shape and differ in the context their
    /// requirements are tested in, which is the caller's: the item ones in <c>enchanted_item</c>, damage
    /// and knockback in <c>enchanted_damage</c>, the projectile count and spread in <c>enchanted_entity</c>.
    /// </summary>
    public static readonly IReadOnlySet<string> Components = new HashSet<string> {
        ItemDamage, RepairWithXp, AmmoUse, ProjectilePiercing, ProjectileCount, ProjectileSpread, Damage, Knockback
    };

    /// <summary><c>ConditionalEffect</c>. A null <see cref="Requirements"/> always matches.</summary>
    public record Entry(IEnchantmentValueEffect Effect, ILootCondition? Requirements, INbtTag? RequirementsTag) {
        public bool Matches(LootContext context) {
            return Requirements == null || Requirements.Test(context);
        }
    }

    /// <exception cref="ArgumentOutOfRangeException">A value effect or a requirement this library does not know.</exception>
    public static IEnchantmentEffect ParseData(string id, INbtTag tag, MinecraftRegistry reg) {
        return new ConditionalValueEnchantmentEffect(id, tag.AsList()
            .Select(entry => {
                CompoundTag compound = entry.GetCompound();
                INbtTag? requirements = compound["requirements"];
                return new Entry(
                    IEnchantmentValueEffect.FromNbt(compound["effect"].ThrowIfNull()),
                    requirements == null ? null : EnchantmentRequirements.Parse(requirements),
                    requirements);
            })
            .ToArray());
    }

    public INbtTag SerialiseData() {
        return new ListTag(Entries.Select(INbtTag (entry) => entry.RequirementsTag == null
            ? new CompoundTag(("effect", entry.Effect.ToNbt()))
            : new CompoundTag(("effect", entry.Effect.ToNbt()), ("requirements", entry.RequirementsTag))).ToArray());
    }
}
