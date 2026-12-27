using Minecraft.Schemas;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// The tags the hostile mob classes, their goals and the projectiles ask about, vanilla's <c>BlockTags</c>,
/// <c>ItemTags</c>, <c>EntityTypeTags</c>, <c>DamageTypeTags</c> and <c>EnchantmentTags</c> entries of
/// the same names. A tag the registry does not have reads as empty.
/// </summary>
public static class MonsterTags {
    /// <summary>Block: what a living entity climbs, <c>BlockTags.CLIMBABLE</c>.</summary>
    public static readonly Identifier Climbable = "minecraft:climbable";

    /// <summary>Block: what a gliding entity passes through without climbing it.</summary>
    public static readonly Identifier CanGlideThrough = "minecraft:can_glide_through";

    /// <summary>Block: what an enderman picks up.</summary>
    public static readonly Identifier EndermanHoldable = "minecraft:enderman_holdable";

    /// <summary>Block: what an enderman will not land on.</summary>
    public static readonly Identifier EndermanDoesNotTeleportTo = "minecraft:enderman_does_not_teleport_to";

    /// <summary>Block: what a random teleport lands on, the first one down its column.</summary>
    public static readonly Identifier EntitiesCanTeleportTo = "minecraft:entities_can_teleport_to";

    /// <summary>Item: a helmet an enderman does not see a stare through, the carved pumpkin among them.</summary>
    public static readonly Identifier GazeDisguiseEquipment = "minecraft:gaze_disguise_equipment";

    /// <summary>Entity type: the undead, whom poison and regeneration skip.</summary>
    public static readonly Identifier IgnoresPoisonAndRegen = "minecraft:ignores_poison_and_regen";

    public static readonly Identifier ImmuneToInfested = "minecraft:immune_to_infested";
    public static readonly Identifier ImmuneToOozing = "minecraft:immune_to_oozing";

    /// <summary>Entity type: what <c>Mob.aiStep</c> sets alight in daylight.</summary>
    public static readonly Identifier BurnInDaylight = "minecraft:burn_in_daylight";

    /// <summary>Entity type: everything that counts as an arrow, which Power and Punch test for.</summary>
    public static readonly Identifier ArrowEntities = "minecraft:arrows";

    /// <summary>Item: what a bow takes ammunition from, <c>ProjectileWeaponItem.ARROW_ONLY</c>.</summary>
    public static readonly Identifier ArrowItems = "minecraft:arrows";

    /// <summary>Damage type: what an enderman dodges by teleporting rather than taking.</summary>
    public static readonly Identifier IsProjectile = "minecraft:is_projectile";

    /// <summary>Damage type: an attackerless hit that still wakes a silverfish's friends.</summary>
    public static readonly Identifier AlwaysTriggersSilverfish = "minecraft:always_triggers_silverfish";

    /// <summary>Enchantment: a tool carrying one breaks an infested block without its silverfish.</summary>
    public static readonly Identifier PreventsInfestedSpawns = "minecraft:prevents_infested_spawns";
}
