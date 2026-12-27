using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Fluids;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Explosions;

/// <summary>
/// What an entity overrides upstream to change an explosion it is the source of. Every member defaults
/// to <c>Entity</c>'s body, so an entity that implements nothing explodes as vanilla's base class does.
/// </summary>
public interface IExplosionSource {
    /// <summary>
    /// Who the explosion is credited to, the cases of <c>Explosion.getIndirectSourceEntity</c> other than
    /// a living source (which is credited to itself): a primed TNT's owner, a projectile's owner when it
    /// is alive. Null credits nobody.
    /// </summary>
    public LivingEntity? ExplosionOwner => null;

    /// <summary><c>Entity.getBlockExplosionResistance</c>, given what the block would resist anyway.</summary>
    public float GetBlockExplosionResistance(Explosion explosion, World world, Vec3<int> pos, IBlock block,
        FluidState fluid, float resistance) => resistance;

    /// <summary><c>Entity.shouldBlockExplode</c>.</summary>
    public bool ShouldBlockExplode(Explosion explosion, World world, Vec3<int> pos, IBlock block, float power) => true;
}

/// <summary>
/// What an entity overrides upstream to change how an explosion treats it. Every member defaults to
/// <c>Entity</c>'s body.
/// </summary>
public interface IExplosionTarget {
    /// <summary><c>Entity.ignoreExplosion</c>: skipped whole, neither hurt nor pushed.</summary>
    public bool IgnoreExplosion(Explosion explosion) => false;

    /// <summary>
    /// <c>hurtServer</c> for an entity that is not a <see cref="LivingEntity"/>, which goes through
    /// <see cref="LivingEntity.Damage(Damage.DamageSource,float)"/> instead.
    /// </summary>
    public bool HurtByExplosion(World world, Damage.DamageSource source, float amount) => false;

    /// <summary><c>Entity.onExplosionHit</c>, run for everything in range that was not ignored.</summary>
    public void OnExplosionHit(Entity? causedBy) { }
}
