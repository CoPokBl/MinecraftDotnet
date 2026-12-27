using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Attribute = Minecraft.Data.Generated.Attribute;
using Item = Minecraft.Data.Generated.Item;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>Monster</c>, the base of every hostile mob: five experience before equipment, a
/// preference for the dark when it picks somewhere to walk, and boredom that builds faster in light.
/// </summary>
public class Monster : Mob {
    public Monster(IEntityType type, LivingEntityMeta? meta = null) : base(type, meta) {
        XpReward = 5;
        Health = (float)GetAttributeValue(Attribute.MaxHealth);
    }

    /// <summary>
    /// <c>updateNoActionTime</c>: two more idle ticks for every tick in a light worth more than half.
    /// Vanilla runs it at the top of <c>aiStep</c>, before the goals; it runs here from
    /// <see cref="Mob.CustomServerAiStep"/>, after them, since nothing earlier in the step can be
    /// overridden. A goal reading <see cref="LivingEntity.NoActionTime"/> sees the increase a tick late.
    /// </summary>
    protected virtual void UpdateNoActionTime(World world) {
        if (LightLevelDependentMagicValue > 0.5f) {
            NoActionTime += 2;
        }
    }

    protected override void CustomServerAiStep(World world) {
        base.CustomServerAiStep(world);
        UpdateNoActionTime(world);
    }

    /// <summary>
    /// <c>Monster.getWalkTargetValue</c>: darker is better, which is why a zombie wanders into a cave mouth
    /// and not across a field.
    /// </summary>
    public override float WalkTargetValue(Vec3<int> pos) {
        return World is { } world ? -PathfindingCostFromLightLevels(world, pos) : 0.0f;
    }

    /// <summary>
    /// <c>LevelReader.getLightLevelDependentMagicValue</c>: the brightness as a fraction, bent toward the
    /// top, then lifted by the dimension's ambient light. All float.
    /// </summary>
    public static float LevelLightLevelDependentMagicValue(World world, Vec3<int> pos) {
        return LevelLightLevelDependentMagicValue(world.GetMaxLocalRawBrightness(pos), world.Dimension.AmbientLight);
    }

    /// <inheritdoc cref="LevelLightLevelDependentMagicValue(World, Vec3{int})"/>
    public static float LevelLightLevelDependentMagicValue(int maxLocalRawBrightness, float ambientLight) {
        float v = maxLocalRawBrightness / 15.0f;
        float curved = v / (4.0f - 3.0f * v);
        return Mth.Lerp(ambientLight, curved, 1.0f);
    }

    /// <summary>
    /// <c>Monster.getProjectile</c>: for a bow or crossbow, what it holds in either hand that the weapon
    /// fires, and a plain arrow when it holds none. A monster never runs out.
    /// </summary>
    public virtual ItemStack GetProjectile(ItemStack weapon) {
        bool crossbow = weapon.Type.Identifier == Item.Crossbow.Identifier;
        if (weapon.Type.Identifier != Item.Bow.Identifier && !crossbow) {
            return ItemStack.Air;
        }

        foreach (Hand hand in (Hand[])[Hand.OffHand, Hand.MainHand]) {
            ItemStack held = GetItemInHand(hand);
            if (ManagedServer.Projectiles.ProjectileWeapons.IsArrow(this, held)
                || crossbow && held.Type.Identifier == Item.FireworkRocket.Identifier) {
                return held;
            }
        }

        return new ItemStack(Item.Arrow);
    }
}
