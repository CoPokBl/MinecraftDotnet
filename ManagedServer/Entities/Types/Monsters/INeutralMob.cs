using ManagedServer.Worlds;
using Minecraft.Schemas;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>
/// Vanilla's <c>EntityReference</c>: a UUID with the entity it last resolved to, so a reference to
/// something that left and came back finds it again.
/// </summary>
public sealed class EntityReference(Guid uuid, LivingEntity? entity = null) {
    public Guid Uuid { get; } = uuid;

    private LivingEntity? _cached = entity;

    public static EntityReference Of(LivingEntity entity) => new(entity.Uuid, entity);

    public bool Matches(Entity entity) => entity.Uuid == Uuid;

    /// <summary><c>EntityReference.getLivingEntity</c>: the entity in this world with the UUID, or null.</summary>
    public LivingEntity? Resolve(World world) {
        if (_cached != null && _cached.World == world) {
            return _cached;
        }

        _cached = world.Entities.GetEntities().OfType<LivingEntity>().FirstOrDefault(Matches);
        return _cached;
    }
}

/// <summary>
/// Vanilla's <c>NeutralMob</c>: a target turned into a grudge with an expiry in game ticks, which is
/// what keeps an enderman after a player who has stopped looking at it. The game rules it reads are at
/// their defaults, since there are none here: <c>universal_anger</c> off, <c>forgive_dead_players</c>
/// on (<c>NeutralMobForgivenessFeature</c> is that half). The game time is the server's tick count.
/// </summary>
public interface INeutralMob {
    /// <summary><c>NO_ANGER_END_TIME</c>.</summary>
    public const long NoAngerEndTime = -1L;

    long PersistentAngerEndTime { get; set; }
    EntityReference? PersistentAngerTarget { get; set; }

    void StartPersistentAngerTimer();

    private Mob Self => (Mob)this;

    private static long GameTime(Mob mob) => (long)mob.Server.CurrentTick;

    public void SetTimeToRemainAngry(long remainingTime) {
        PersistentAngerEndTime = GameTime(Self) + remainingTime;
    }

    public bool IsAngry {
        get {
            long endTime = PersistentAngerEndTime;
            return endTime > 0L && endTime - GameTime(Self) > 0L;
        }
    }

    /// <summary><c>isAngryAt</c>: universal anger is off, so it is the grudge alone.</summary>
    public bool IsAngryAt(LivingEntity entity) {
        return Self.CanAttack(entity) && PersistentAngerTarget is { } target && target.Matches(entity);
    }

    /// <summary>
    /// <c>updatePersistentAnger</c>: a new target becomes the grudge and refreshes the timer, an expired
    /// grudge with nothing worth staying angry at is dropped, and so is one held against a creative or
    /// spectating player.
    /// </summary>
    public void UpdatePersistentAnger(World world, bool stayAngryIfTargetPresent) {
        Mob mob = Self;
        LivingEntity? previous = mob.TargetUnchecked;
        EntityReference? grudge = PersistentAngerTarget;

        if (previous != null && previous.Health <= 0.0f && grudge != null
            && grudge.Matches(previous) && previous is Mob) {
            StopBeingAngry();
            return;
        }

        LivingEntity? target = mob.Target;
        if (target != null) {
            bool newTarget = grudge == null || !grudge.Matches(target);
            if (newTarget) {
                PersistentAngerTarget = EntityReference.Of(target);
            }

            if (newTarget || stayAngryIfTargetPresent) {
                StartPersistentAngerTimer();
            }
        }

        if (grudge != null && !IsAngry && (target == null || !IsValidPlayerTarget(target) || !stayAngryIfTargetPresent)) {
            StopBeingAngry();
        }

        if (grudge?.Resolve(world) is Player { GameMode: GameMode.Creative or GameMode.Spectator }) {
            StopBeingAngry();
        }
    }

    private static bool IsValidPlayerTarget(LivingEntity target) {
        return target is Player { GameMode: not (GameMode.Creative or GameMode.Spectator) };
    }

    /// <summary><c>stopBeingAngry</c>.</summary>
    public void StopBeingAngry() {
        Mob mob = Self;
        mob.LastHurtByMob = null;
        PersistentAngerTarget = null;
        mob.Target = null;
        PersistentAngerEndTime = NoAngerEndTime;
    }

    /// <summary><c>playerDied</c> with <c>forgive_dead_players</c> on.</summary>
    public void PlayerDied(Player player) {
        if (PersistentAngerTarget is { } target && target.Matches(player)) {
            StopBeingAngry();
        }
    }
}
