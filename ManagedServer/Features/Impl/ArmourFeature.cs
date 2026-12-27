using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Items;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Armour points soak damage, <c>LivingEntity.getDamageAfterArmorAbsorb</c> and the
/// <c>CombatRules.getDamageAfterAbsorb</c> it calls. Registered as the
/// <see cref="DamageStage.Armour"/> link of the damage pipeline, so it applies to everything that
/// hurts rather than to combat alone, which is what vanilla armour does.
/// <p/>
/// The points themselves come from the <c>minecraft:armor</c> and <c>minecraft:armor_toughness</c>
/// attributes, which is what <see cref="Basic.AttributeModifiersFeature"/> puts on a player from the
/// armour they are wearing. Without that feature registered nothing sets them and this reduces
/// nothing.
/// <p/>
/// The armour effectiveness enchantments read off the weapon are not here; they need the weapon's
/// enchantment effects, which nothing evaluates.
/// </summary>
public class ArmourFeature : ScopedFeature, IDamageModifier {
    /// <summary>Vanilla's <c>CombatRules</c> constants.</summary>
    private const float MaxArmour = 20f;
    private const float ArmourProtectionDivider = 25f;
    private const float BaseArmourToughness = 2f;
    private const float MinArmourRatio = 0.2f;

    /// <summary>
    /// Whether a hit wears the armour that soaks it, <c>Player.hurtArmor</c>. Off by default, so a
    /// minigame's armour lasts unless it asks otherwise. It lives here rather than in a feature of its
    /// own because vanilla wears the armour by the amount <i>entering</i> this stage, which a second
    /// modifier in the same stage only sees if it happens to have registered first.
    /// </summary>
    public bool DamageArmour { get; init; }

    public DamageStage Stage => DamageStage.Armour;

    public override void Register() {
        AddDamageModifier(this);
    }

    public float Modify(LivingEntity entity, DamageSource source, float amount) {
        if (source.IsIn(entity.Server.Registry, DamageTypeTags.BypassesArmor)) {
            return amount;
        }

        if (DamageArmour && entity is Player player) {
            HurtArmour(player, source, amount);
        }

        // getArmorValue floors to a whole point, toughness is used as it comes.
        float armour = (float)Math.Floor(entity.GetAttributeValue(Attribute.Armor));
        float toughness = (float)entity.GetAttributeValue(Attribute.ArmorToughness);
        return DamageAfterAbsorb(amount, armour, toughness);
    }

    /// <summary>
    /// <c>CombatRules.getDamageAfterAbsorb</c>. Note the incoming damage is part of working out what
    /// the armour is worth, which is why armour has to run before anything else reduces a hit and why
    /// a big hit gets through proportionally more of it.
    /// </summary>
    public static float DamageAfterAbsorb(float amount, float armour, float toughness) {
        float divider = BaseArmourToughness + toughness / 4f;
        float effective = Clamp(armour - amount / divider, armour * MinArmourRatio, MaxArmour);
        return amount * (1f - effective / ArmourProtectionDivider);
    }

    /// <summary>
    /// <c>LivingEntity.doHurtEquipment</c> over the four armour slots, feet first as
    /// <c>Player.hurtArmor</c> lists them. A quarter of the hit, never less than one point, to each
    /// piece that is worn on hurt and not resistant to this damage. Only a player's armour wears:
    /// <c>hurtArmor</c> is empty on <c>LivingEntity</c>, so a zombie's helmet lasts forever.
    /// </summary>
    public static void HurtArmour(Player player, DamageSource source, float damage) {
        if (damage <= 0f) {
            return;
        }

        int durabilityDamage = (int)Math.Max(1.0f, damage / 4.0f);
        foreach (EquipmentSlot slot in ArmourSlots) {
            ItemStack item = ItemDurability.GetItemBySlot(player, slot);
            if (item.GetOrNull(DataComponent.Equippable) is { DamageOnHurt: true }
                && item.IsDamageableItem()
                && item.CanBeHurtBy(source, player.Server.Registry)) {
                player.HurtAndBreak(slot, durabilityDamage);
            }
        }
    }

    private static readonly EquipmentSlot[] ArmourSlots =
        [EquipmentSlot.Boots, EquipmentSlot.Leggings, EquipmentSlot.Chestplate, EquipmentSlot.Helmet];

    /// <summary>
    /// <c>Mth.clamp</c>, which lets the minimum win over the maximum rather than throwing the way
    /// <see cref="Math.Clamp(float,float,float)"/> does.
    /// </summary>
    private static float Clamp(float value, float min, float max) {
        return value < min ? min : Math.Min(value, max);
    }
}
