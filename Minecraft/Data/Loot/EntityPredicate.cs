using Minecraft.Data.Components;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;

namespace Minecraft.Data.Loot;

/// <summary>
/// Vanilla's <c>EntityPredicate</c>: a map of sub-predicates, all of which must hold. Only the parts the
/// entity tables use are ported; the parser refuses any other key rather than reading it as true.
/// <p/>
/// Every part is a pure test, so the order vanilla sorts them into (<c>PREDICATE_TYPE_ORDER</c>) cannot
/// change an answer and is not kept.
/// </summary>
public sealed record EntityPredicate(IEntitySubPredicate[] Parts) {
    /// <summary><c>EntityPredicate.matches</c>: false for an absent entity, even with no parts.</summary>
    public bool Matches(ILootEntity? entity, LootContext context) {
        if (entity == null) {
            return false;
        }

        foreach (IEntitySubPredicate part in Parts) {
            if (!part.Matches(entity, context)) {
                return false;
            }
        }

        return true;
    }
}

public interface IEntitySubPredicate {
    bool Matches(ILootEntity entity, LootContext context);
}

/// <summary><c>EntityTypePredicate</c>: a list of types or a <c>#tag</c>.</summary>
public sealed record EntityTypeSubPredicate(Identifier[]? Types, Identifier? Tag) : IEntitySubPredicate {
    public bool Matches(ILootEntity entity, LootContext context) {
        if (Tag is { } tag) {
            return context.Registry.EntityTypes.Tags.Contains(context.Registry, tag, entity.Type);
        }

        return Types != null && Types.Contains(entity.Type);
    }
}

/// <summary>
/// <c>EntityFlagsPredicate</c>. The baby and fall flying flags are skipped, not failed, for something
/// that is not living, which is the shape of vanilla's last statement.
/// </summary>
public sealed record EntityFlagsSubPredicate(
    bool? IsOnGround,
    bool? IsOnFire,
    bool? IsCrouching,
    bool? IsSprinting,
    bool? IsSwimming,
    bool? IsFlying,
    bool? IsBaby,
    bool? IsInWater,
    bool? IsFallFlying) : IEntitySubPredicate {

    public bool Matches(ILootEntity entity, LootContext context) {
        if (IsOnGround is { } onGround && entity.IsOnGround != onGround) {
            return false;
        }

        if (IsOnFire is { } onFire && entity.IsOnFire != onFire) {
            return false;
        }

        if (IsCrouching is { } crouching && entity.IsCrouching != crouching) {
            return false;
        }

        if (IsSprinting is { } sprinting && entity.IsSprinting != sprinting) {
            return false;
        }

        if (IsSwimming is { } swimming && entity.IsSwimming != swimming) {
            return false;
        }

        if (IsFlying is { } flying && (entity.IsLiving && entity.IsFlying) != flying) {
            return false;
        }

        if (IsInWater is { } inWater && entity.IsInWater != inWater) {
            return false;
        }

        if (IsFallFlying is { } fallFlying && entity.IsLiving && entity.IsFallFlying != fallFlying) {
            return false;
        }

        return IsBaby is not { } baby || !entity.IsLiving || entity.IsBaby == baby;
    }
}

/// <summary><c>EntityEquipmentPredicate</c>: false for anything not living, whatever the slots ask.</summary>
public sealed record EntityEquipmentSubPredicate((EquipmentSlot Slot, ItemPredicate Predicate)[] Slots)
    : IEntitySubPredicate {

    public bool Matches(ILootEntity entity, LootContext context) {
        if (!entity.IsLiving) {
            return false;
        }

        foreach ((EquipmentSlot slot, ItemPredicate predicate) in Slots) {
            if (!predicate.Test(entity.GetItemBySlot(slot), context.Registry)) {
                return false;
            }
        }

        return true;
    }
}

/// <summary><c>VehiclePredicate</c>: the inner predicate against what the entity rides, so false on foot.</summary>
public sealed record VehicleSubPredicate(EntityPredicate Vehicle) : IEntitySubPredicate {
    public bool Matches(ILootEntity entity, LootContext context) {
        return Vehicle.Matches(entity.Vehicle, context);
    }
}

/// <summary>
/// <c>EntityExactDataComponentsPredicate</c>: every listed component present on the entity with an
/// equal value. An entity without one fails, as an exact match on a missing component does.
/// </summary>
public sealed record EntityComponentsSubPredicate((IDataComponent Component, object Value)[] Expected)
    : IEntitySubPredicate {

    public bool Matches(ILootEntity entity, LootContext context) {
        foreach ((IDataComponent component, object value) in Expected) {
            if (entity.GetComponent(component) is not { } actual || !component.ValuesEqual(actual, value)) {
                return false;
            }
        }

        return true;
    }
}

/// <summary><c>SheepPredicate</c>, <c>minecraft:type_specific/sheep</c>: false for anything not a sheep.</summary>
public sealed record SheepSubPredicate(bool? Sheared) : IEntitySubPredicate {
    public bool Matches(ILootEntity entity, LootContext context) {
        if (entity.Sheared is not { } sheared) {
            return false;
        }

        return Sheared is not { } wanted || sheared == wanted;
    }
}

/// <summary>
/// <c>CubeMobPredicate</c>, <c>minecraft:type_specific/cube_mob</c>: false for anything that is not a slime
/// or a magma cube, then the size against <c>MinMaxBounds.Ints</c>, both ends inclusive.
/// </summary>
public sealed record CubeMobSubPredicate(int? Min, int? Max) : IEntitySubPredicate {
    public bool Matches(ILootEntity entity, LootContext context) {
        if (entity.CubeMobSize is not { } size) {
            return false;
        }

        return (Min is not { } min || size >= min) && (Max is not { } max || size <= max);
    }
}

/// <summary>
/// <c>DamageSourcePredicate</c>. Each tag term is <c>TagPredicate</c>: the type is in the tag exactly
/// when <c>expected</c> says it should be.
/// </summary>
public sealed record DamageSourcePredicate(
    (Identifier Tag, bool Expected)[] Tags,
    EntityPredicate? DirectEntity,
    EntityPredicate? SourceEntity,
    bool? IsDirect) {

    public bool Matches(LootDamageSource source, LootContext context) {
        foreach ((Identifier tag, bool expected) in Tags) {
            if (source.InTag(tag) != expected) {
                return false;
            }
        }

        if (DirectEntity != null && !DirectEntity.Matches(source.DirectEntity, context)) {
            return false;
        }

        if (SourceEntity != null && !SourceEntity.Matches(source.Entity, context)) {
            return false;
        }

        return IsDirect is not { } direct || direct == source.IsDirect;
    }
}

/// <summary>
/// Vanilla's <c>LevelBasedValue</c>, cut to the two shapes the entity tables use. The parser refuses
/// the others.
/// </summary>
public interface ILevelBasedValue {
    float Calculate(int level);
}

public sealed record ConstantLevelValue(float Value) : ILevelBasedValue {
    public float Calculate(int level) => Value;
}

/// <summary><c>LevelBasedValue.Linear</c>: the base at level one, plus a step for each level above it.</summary>
public sealed record LinearLevelValue(float Base, float PerLevelAboveFirst) : ILevelBasedValue {
    public float Calculate(int level) => Base + PerLevelAboveFirst * (level - 1);
}

internal static class LootRegistryExtensions {
    public static bool EnchantmentInTag(this MinecraftRegistry registry, Identifier tag, Identifier enchantment) {
        return registry.Enchantments.Tags.Contains(registry, tag, enchantment);
    }
}
