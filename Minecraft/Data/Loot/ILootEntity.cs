using Minecraft.Data.Components;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;

namespace Minecraft.Data.Loot;

/// <summary>
/// What an entity loot table may ask about one of the entities in its context, the slice of vanilla's
/// <c>Entity</c> that <c>EntityPredicate</c> and the enchantment lookups read. The protocol layer has no
/// entity, so the server answers through this.
/// </summary>
public interface ILootEntity {
    Identifier Type { get; }

    /// <summary>Whether it is a <c>LivingEntity</c>, which the equipment, baby and enchantment reads require.</summary>
    bool IsLiving { get; }

    bool IsOnGround { get; }
    bool IsOnFire { get; }
    bool IsCrouching { get; }
    bool IsSprinting { get; }
    bool IsSwimming { get; }
    bool IsInWater { get; }
    bool IsFallFlying { get; }

    /// <summary><c>isFallFlying()</c>, or a player whose abilities say flying.</summary>
    bool IsFlying { get; }

    bool IsBaby { get; }

    ItemStack GetItemBySlot(EquipmentSlot slot);

    ILootEntity? Vehicle { get; }

    /// <summary>
    /// <c>Entity.get(DataComponentType)</c>: the value an entity exposes as a data component, such as a
    /// sheep's colour or a chicken's variant, or null for one it does not have.
    /// </summary>
    object? GetComponent(IDataComponent component);

    /// <summary><c>Sheep.isSheared</c>, null for anything that is not a sheep.</summary>
    bool? Sheared { get; }

    /// <summary><c>AbstractCubeMob.getSize</c>, null for anything that is not a cube mob.</summary>
    int? CubeMobSize => null;

    /// <summary>
    /// <c>EnchantmentHelper.getEnchantmentLevel(Holder, LivingEntity)</c>: the highest level across the
    /// slots the enchantment's definition names. Zero for anything not living.
    /// </summary>
    int EnchantmentLevel(Identifier enchantment);
}

/// <summary>
/// <c>LootContextParams.DAMAGE_SOURCE</c>, as much of a <c>DamageSource</c> as
/// <c>DamageSourcePredicate</c> reads.
/// </summary>
/// <param name="InTag">Whether the source's damage type is in a <c>minecraft:damage_type</c> tag.</param>
/// <param name="IsDirect"><c>DamageSource.isDirect</c>: the causing and direct entities are the same one.</param>
public sealed record LootDamageSource(
    Identifier Type,
    Func<Identifier, bool> InTag,
    ILootEntity? Entity,
    ILootEntity? DirectEntity,
    bool IsDirect);

/// <summary><c>LootContext.EntityTarget</c>: which entity parameter a condition reads.</summary>
public enum LootEntityTarget {
    This,
    Attacker,
    DirectAttacker,
    AttackingPlayer,
    TargetEntity,
    InteractingEntity
}
