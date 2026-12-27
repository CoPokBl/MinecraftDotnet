using ManagedServer.Ai.Goals.Monsters;
using ManagedServer.Damage;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>Silverfish</c>. Its body and its yaw are one: <c>tick</c> lines the body up with the
/// yaw, and the body rotation control setting the body turns the yaw with it. A hit with an attacker, or
/// of <c>minecraft:always_triggers_silverfish</c>, tells the wake goal before the hit is judged.
/// </summary>
/// <remarks>
/// <c>getWalkTargetValue</c>'s preference for standing on a host block is not read: the random position
/// search here does not weigh candidates.
/// </remarks>
public class Silverfish : Monster {
    public Silverfish(IEntityType? type = null) : base(type ?? EntityType.Silverfish) {
        Health = (float)GetAttributeValue(Attribute.MaxHealth);
    }

    /// <summary>Vanilla's <c>friendsGoal</c>, set by whatever installs the goals; null on a silverfish given none.</summary>
    public SilverfishWakeUpFriendsGoal? FriendsGoal { get; set; }

    public override Angle BodyYaw {
        get => base.BodyYaw;
        set {
            Yaw = value;
            base.BodyYaw = value;
        }
    }

    protected override void Tick() {
        base.BodyYaw = Yaw;
        base.Tick();
    }

    public override bool Damage(DamageSource source, float amount) {
        if (World is { } world && !IsDead && Health > 0 && FriendsGoal != null
            && (source.Attacker != null || source.IsIn(world.Server.Registry, MonsterTags.AlwaysTriggersSilverfish))) {
            FriendsGoal.NotifyHurt();
        }

        return base.Damage(source, amount);
    }
}

/// <summary>
/// Vanilla's <c>Endermite</c>, which lives two minutes unless something made it persistent:
/// <c>EndermiteLifetimeFeature</c> counts <see cref="Life"/>. Its body and yaw are one, as a
/// silverfish's are.
/// </summary>
public class Endermite : Monster {
    /// <summary><c>MAX_LIFE</c>.</summary>
    public const int MaxLife = 2400;

    public Endermite(IEntityType? type = null) : base(type ?? EntityType.Endermite) {
        Health = (float)GetAttributeValue(Attribute.MaxHealth);
    }

    /// <summary>Ticks lived, vanilla's <c>life</c>, saved as <c>Lifetime</c>.</summary>
    public int Life { get; set; }

    public override Angle BodyYaw {
        get => base.BodyYaw;
        set {
            Yaw = value;
            base.BodyYaw = value;
        }
    }

    protected override void Tick() {
        base.BodyYaw = Yaw;
        base.Tick();
    }

    /// <summary><c>xpReward</c>.</summary>
    public override int BaseExperienceReward() => 3;
}
