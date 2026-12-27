using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Fluids;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Explosions;

/// <summary>
/// Vanilla's <c>ExplosionDamageCalculator</c>: how hard a block resists, whether it goes, and what an
/// entity takes. The base class is the one an explosion with no source entity uses.
/// </summary>
public class ExplosionDamageCalculator {
    /// <summary>The fluids' own <c>getExplosionResistance</c>: water and lava both answer 100, nothing else does.</summary>
    private const float FluidExplosionResistance = 100.0f;

    /// <summary>Null for air with no fluid in it, which costs a ray nothing rather than costing it 0.3.</summary>
    public virtual float? GetBlockExplosionResistance(Explosion explosion, World world, Vec3<int> pos, IBlock block,
        FluidState fluid) {
        if (block.Air && fluid.IsEmpty) {
            return null;
        }

        float fluidResistance = fluid.IsEmpty ? 0.0f : FluidExplosionResistance;
        return Math.Max(block.ExplosionResistance, fluidResistance);
    }

    public virtual bool ShouldBlockExplode(Explosion explosion, World world, Vec3<int> pos, IBlock block, float power) {
        return true;
    }

    public virtual bool ShouldDamageEntity(Explosion explosion, Entity entity) {
        return true;
    }

    public virtual float GetKnockbackMultiplier(Entity entity) {
        return 1.0f;
    }

    public virtual float GetEntityDamageAmount(Explosion explosion, Entity entity, float exposure) {
        float doubleRadius = explosion.Radius * 2.0f;
        Vec3<double> center = explosion.Center;
        double dist = Math.Sqrt(Explosion.DistanceToSqr(entity, center)) / doubleRadius;
        double pow = (1.0 - dist) * exposure;
        return (float)((pow * pow + pow) / 2.0 * 7.0 * doubleRadius + 1.0);
    }
}

/// <summary>
/// <c>EntityBasedExplosionDamageCalculator</c>, what an explosion with a source entity uses: the source
/// may change a block's resistance or spare it, through <see cref="IExplosionSource"/>.
/// </summary>
public class EntityBasedExplosionDamageCalculator(Entity source) : ExplosionDamageCalculator {
    public Entity Source { get; } = source;

    public override float? GetBlockExplosionResistance(Explosion explosion, World world, Vec3<int> pos, IBlock block,
        FluidState fluid) {
        float? resistance = base.GetBlockExplosionResistance(explosion, world, pos, block, fluid);
        if (resistance is not { } value || Source is not IExplosionSource custom) {
            return resistance;
        }

        return custom.GetBlockExplosionResistance(explosion, world, pos, block, fluid, value);
    }

    public override bool ShouldBlockExplode(Explosion explosion, World world, Vec3<int> pos, IBlock block, float power) {
        return Source is not IExplosionSource custom || custom.ShouldBlockExplode(explosion, world, pos, block, power);
    }
}

/// <summary>
/// <c>SimpleExplosionDamageCalculator</c>, the one a wind charge and a mace's smash are built with. An
/// immune set makes every block in it cost a ray 3,600,000 and every other block, air included, cost
/// nothing, which is the shape of the method rather than a slip.
/// </summary>
public class SimpleExplosionDamageCalculator(
    bool explodesBlocks,
    bool damagesEntities,
    float? knockbackMultiplier,
    IReadOnlySet<Identifier>? immuneBlocks) : ExplosionDamageCalculator {

    public override float? GetBlockExplosionResistance(Explosion explosion, World world, Vec3<int> pos, IBlock block,
        FluidState fluid) {
        if (immuneBlocks != null) {
            return immuneBlocks.Contains(block.Identifier) ? 3600000.0f : null;
        }

        return base.GetBlockExplosionResistance(explosion, world, pos, block, fluid);
    }

    public override bool ShouldBlockExplode(Explosion explosion, World world, Vec3<int> pos, IBlock block, float power) {
        return explodesBlocks;
    }

    public override bool ShouldDamageEntity(Explosion explosion, Entity entity) {
        return damagesEntities;
    }

    /// <summary>
    /// Vanilla zeroes this for a flying player. Flying is not tracked on <see cref="Player"/>, so a
    /// creative player is never treated as flying here and is always pushed.
    /// </summary>
    public override float GetKnockbackMultiplier(Entity entity) {
        return knockbackMultiplier ?? base.GetKnockbackMultiplier(entity);
    }
}
