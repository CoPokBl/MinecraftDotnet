using ManagedServer.Damage;
using ManagedServer.Explosions;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types;

/// <summary>
/// Vanilla's <c>EndCrystal</c>, as far as being destroyed goes: any hit that is not itself an explosion
/// sets off a radius six <c>BLOCK</c> explosion credited to whoever landed it. Not ported: its tick (the
/// fire it keeps under itself during a dragon fight) and the dragon fight it reports to, so a dragon's
/// own hit is not refused either.
/// </summary>
public class EndCrystal() : Entity(EntityType.EndCrystal, new EndCrystalMeta(new Optional<Vec3<int>>(false, default), true)),
    IExplosionTarget {
    /// <summary>The power of the explosion, the literal in <c>hurtServer</c>.</summary>
    public const float ExplosionPower = 6.0f;

    public new EndCrystalMeta Meta {
        get => (EndCrystalMeta)base.Meta;
        set => base.Meta = value;
    }

    /// <summary><c>DATA_BEAM_TARGET</c>, where the beam points, or null for none.</summary>
    public Vec3<int>? BeamTarget {
        get => Meta.BeamTarget is { Present: true } target ? target.Value : null;
        set => Meta = Meta with { BeamTarget = new Optional<Vec3<int>>(value != null, value ?? default) };
    }

    /// <summary><c>DATA_SHOW_BOTTOM</c>, the bedrock base under it.</summary>
    public bool ShowBottom {
        get => Meta.ShowBottom ?? true;
        set => Meta = Meta with { ShowBottom = value };
    }

    /// <summary>
    /// <c>EndCrystal.hurtServer</c>: always destroyed, and exploding unless the hit was an explosion,
    /// which is what stops two crystals setting each other off forever.
    /// </summary>
    public bool Hurt(World world, DamageSource source) {
        if (World == null) {
            return false;
        }

        Vec3<double> position = Position;
        Despawn();
        if (!source.IsIn(world.Server.Registry, DamageTypeTags.IsExplosion)) {
            DamageSource? damage = source.Attacker != null ? Explosion.DefaultDamageSource(this, source.Attacker) : null;
            world.Explode(this, position, ExplosionPower, ExplosionInteraction.Block, damageSource: damage);
        }

        return true;
    }

    bool IExplosionTarget.HurtByExplosion(World world, DamageSource source, float amount) => Hurt(world, source);
}
