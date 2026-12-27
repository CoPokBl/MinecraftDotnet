using ManagedServer.Events;
using ManagedServer.Explosions;
using ManagedServer.Physics;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Sound;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>Creeper</c>: the swell and the explosion at the end of it. What starts it swelling is
/// <c>SwellGoal</c> (one of the goals <c>MobAiRegistry</c> gives a creeper) or <see cref="Ignite"/>.
/// <p/>
/// Not ported: the lingering cloud of a creeper's own effects (there is no area effect cloud entity),
/// the head a powered creeper's kill drops (<c>killedEntity</c> rolls the victim's
/// <c>charged_creeper</c> table, which no feature reads), the thunder hit that powers one (there is no
/// lightning entity to hit it), and the hurt and death sounds.
/// </summary>
public class Creeper : Monster, IPreLivingTick {
    /// <summary><c>DEFAULT_MAX_SWELL</c>, saved as <c>Fuse</c>.</summary>
    public const short DefaultMaxSwell = 30;

    /// <summary><c>DEFAULT_EXPLOSION_RADIUS</c>.</summary>
    public const byte DefaultExplosionRadius = 3;

    public Creeper(IEntityType type) : base(type, new CreeperMeta(-1, false, false)) {
        // causeFallDamage, which a fall reaches whether or not anything turns it into damage.
        Events.AddListener<EntityLandEvent>(e => {
            Swell += (int)(e.FallDistance * 1.5);
            if (Swell > MaxSwell - 5) {
                Swell = MaxSwell - 5;
            }
        });
    }

    public new CreeperMeta Meta {
        get => (CreeperMeta)base.Meta;
        set => base.Meta = value;
    }

    /// <summary>How far along the fuse is, in ticks. Not synchronised: the client counts its own.</summary>
    public int Swell { get; set; }

    /// <summary>Last tick's <see cref="Swell"/>, which the client interpolates from.</summary>
    public int OldSwell { get; private set; }

    /// <summary>How many ticks of swelling set it off.</summary>
    public int MaxSwell { get; set; } = DefaultMaxSwell;

    public int ExplosionRadius { get; set; } = DefaultExplosionRadius;

    /// <summary><c>DATA_SWELL_DIR</c>: 1 while swelling, -1 while settling back.</summary>
    public int SwellDir {
        get => Meta.SwellDir ?? -1;
        set {
            if (SwellDir != value) {
                Meta = Meta with { SwellDir = value };
            }
        }
    }

    /// <summary><c>DATA_IS_POWERED</c>, which doubles the radius.</summary>
    public bool Powered {
        get => Meta.Powered ?? false;
        set => Meta = Meta with { Powered = value };
    }

    /// <summary><c>DATA_IS_IGNITED</c>: swelling regardless of any target, as after a flint and steel.</summary>
    public bool Ignited => Meta.Ignited ?? false;

    /// <summary><c>Creeper.ignite</c>.</summary>
    public void Ignite() {
        Meta = Meta with { Ignited = true };
    }

    /// <summary>The swell half of <c>Creeper.tick</c>, which runs before <c>super.tick</c>.</summary>
    public void PreLivingTick(World world) {
        if (!IsAlive) {
            return;
        }

        OldSwell = Swell;
        if (Ignited) {
            SwellDir = 1;
        }

        int swellDir = SwellDir;
        if (swellDir > 0 && Swell == 0) {
            if (Meta.Silent != true) {
                world.GetAudienceOf(Position.ToBlockPos()).PlaySound(SoundType.CreeperPrimed, Position,
                    SoundCategory.Hostile, 1.0f, 0.5f);
            }
        }

        Swell += swellDir;
        if (Swell < 0) {
            Swell = 0;
        }

        if (Swell >= MaxSwell) {
            Swell = MaxSwell;
            ExplodeCreeper(world);
        }
    }

    /// <summary><c>explodeCreeper</c>. The creeper goes with the blast, so no death is announced for it.</summary>
    private void ExplodeCreeper(World world) {
        float explosionMultiplier = Powered ? 2.0f : 1.0f;
        IsDead = true;
        world.Explode(this, Position, ExplosionRadius * explosionMultiplier, ExplosionInteraction.Mob);
        Despawn();
    }

    /// <summary><c>Creeper.getMaxFallDistance</c>: with a target it will drop as far as one health short of dying.</summary>
    public override int MaxFallDistance => Target == null ? ComfortableFall(0.0f) : ComfortableFall(Health - 1.0f);

    private static int ComfortableFall(float allowedDamage) => Mth.Floor(allowedDamage + 3.0f);

    /// <summary><c>Creeper.doHurtTarget</c>: the melee goal only walks it in, the swell is the attack.</summary>
    public override bool DoHurtTarget(World world, LivingEntity target) {
        return true;
    }

    /// <summary>
    /// <c>Creeper.setTarget</c> ignores a goat. Upstream the old target is kept; the target property
    /// here runs every assignment through this, so a goat clears it instead.
    /// </summary>
    protected override LivingEntity? AsValidTarget(LivingEntity? target) {
        return target?.Type.Identifier == EntityType.Goat.Identifier ? null : base.AsValidTarget(target);
    }
}
