using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Data.Particles;
using Minecraft.Data.Sounds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Explosions;

/// <summary>
/// What the clients are shown: the particle at the centre, picked by <see cref="Explosion.IsSmall"/>,
/// the weighted particles thrown from the blocks, and the sound. <see cref="Default"/> is
/// <c>Level.explode</c>'s; a wind charge or a mace passes its own.
/// </summary>
public sealed record ExplosionEffects(
    IParticle SmallParticle,
    IParticle LargeParticle,
    ClientBoundExplosionPacket.BlockParticle[] BlockParticles,
    ISoundType Sound) {

    /// <summary>
    /// <c>ParticleTypes.EXPLOSION</c>, <c>EXPLOSION_EMITTER</c>, <c>DEFAULT_EXPLOSION_BLOCK_PARTICLES</c>
    /// (poof at half scale and smoke, one each) and <c>SoundEvents.GENERIC_EXPLODE</c>.
    /// </summary>
    public static ExplosionEffects Default { get; } = new(
        Particle.Explosion,
        Particle.ExplosionEmitter,
        [
            new ClientBoundExplosionPacket.BlockParticle(Particle.Poof, 0.5f, 1.0f, 1),
            new ClientBoundExplosionPacket.BlockParticle(Particle.Smoke, 1.0f, 1.0f, 1)
        ],
        SoundType.GenericExplode);
}

/// <summary>
/// <c>Level.explode</c> and <c>ServerLevel.explode</c>: the game rules turned into what happens to
/// blocks, the explosion run, and every player within 64 blocks told.
/// </summary>
public static class WorldExplosions {
    /// <summary>
    /// Explodes at <paramref name="center"/>. This is the call for anything that blows up, a projectile's
    /// hit included: pass the projectile as <paramref name="source"/> (implementing
    /// <see cref="IExplosionSource.ExplosionOwner"/> credits its shooter) and the
    /// <see cref="ExplosionInteraction"/> its vanilla class passes.
    /// </summary>
    /// <param name="damageSource">Null for <c>Explosion.getDefaultDamageSource</c> of the source.</param>
    /// <param name="calculator">Null for the source based one, or the plain one without a source.</param>
    public static Explosion Explode(this World world, Entity? source, Vec3<double> center, float radius,
        ExplosionInteraction interaction, bool fire = false, DamageSource? damageSource = null,
        ExplosionDamageCalculator? calculator = null, ExplosionEffects? effects = null) {
        effects ??= ExplosionEffects.Default;
        GameRules rules = world.Server.GameRules;

        BlockInteraction blockInteraction = interaction switch {
            ExplosionInteraction.None => BlockInteraction.Keep,
            ExplosionInteraction.Block => DestroyType(rules.BlockExplosionDropDecay),
            ExplosionInteraction.Mob => rules.MobGriefing ? DestroyType(rules.MobExplosionDropDecay) : BlockInteraction.Keep,
            ExplosionInteraction.Tnt => DestroyType(rules.TntExplosionDropDecay),
            ExplosionInteraction.Trigger => BlockInteraction.TriggerBlock,
            _ => throw new ArgumentOutOfRangeException(nameof(interaction))
        };

        Explosion explosion = new(world, source, damageSource ?? Explosion.DefaultDamageSource(source), calculator,
            center, radius, fire, blockInteraction);
        int blockCount = explosion.Explode();
        IParticle particle = explosion.IsSmall ? effects.SmallParticle : effects.LargeParticle;
        bool playSound = source == null || source.Meta.Silent != true;

        foreach (Player player in world.Players) {
            if (Explosion.DistanceToSqr(player, center) >= 4096.0) {
                continue;
            }

            player.SendPacket(new ClientBoundExplosionPacket {
                Center = center,
                Radius = radius,
                BlockCount = blockCount,
                PlayerKnockback = explosion.HitPlayers.TryGetValue(player, out Vec3<double> knockback) ? knockback : null,
                ExplosionParticle = particle,
                SoundType = effects.Sound,
                BlockParticles = effects.BlockParticles,
                PlaySound = playSound
            });
        }

        return explosion;
    }

    private static BlockInteraction DestroyType(bool decay) {
        return decay ? BlockInteraction.DestroyWithDecay : BlockInteraction.Destroy;
    }
}
