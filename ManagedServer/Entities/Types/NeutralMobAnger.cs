using ManagedServer.Worlds;
using Minecraft.Schemas;

namespace ManagedServer.Entities.Types;

/// <summary>
/// Vanilla's <c>NeutralMob</c>, the persistent anger a wolf, a polar bear and the other neutral mobs keep:
/// an end time in game ticks and the UUID of whoever caused it. The end time's storage is the mob's, since
/// a wolf synchs it and a polar bear does not.
/// <p/>
/// Universal anger and forgiving dead players are game rules, off by default, and are not modelled; nor is
/// peaceful difficulty.
/// </summary>
public sealed class NeutralMobAnger(Mob mob, Func<long> getEndTime, Action<long> setEndTime) {
    public const long NoAngerEndTime = -1L;

    public long EndTime {
        get => getEndTime();
        set => setEndTime(value);
    }

    /// <summary><c>persistentAngerTarget</c>.</summary>
    public Guid? Target { get; set; }

    private long GameTime => mob.World is { } world ? (long)world.Server.CurrentTick : 0L;

    public bool IsAngry {
        get {
            long endTime = EndTime;
            return endTime > 0L && endTime - GameTime > 0L;
        }
    }

    /// <summary><c>startPersistentAngerTimer</c>: <c>TimeUtil.rangeOfSeconds(20, 39)</c>, from the mob's random.</summary>
    public void StartTimer() {
        EndTime = GameTime + mob.Random.NextIntBetweenInclusive(20 * 20, 39 * 20);
    }

    public void StopBeingAngry() {
        mob.LastHurtByMob = null;
        Target = null;
        mob.Target = null;
        EndTime = NoAngerEndTime;
    }

    /// <summary><c>isAngryAt</c>: only the remembered target, universal anger being off.</summary>
    public bool IsAngryAt(LivingEntity entity) {
        return mob.CanAttack(entity) && Target is { } id && entity.Uuid == id;
    }

    /// <summary><c>updatePersistentAnger(level, stayAngryIfTargetPresent)</c>.</summary>
    public void Update(bool stayAngryIfTargetPresent) {
        LivingEntity? previous = mob.TargetUnchecked;
        Guid? remembered = Target;
        if (previous is { IsAlive: false } && remembered is { } id && previous.Uuid == id && previous is Mob) {
            StopBeingAngry();
            return;
        }

        if (mob.Target is { } target) {
            bool newTarget = remembered == null || target.Uuid != remembered.Value;
            if (newTarget) {
                Target = target.Uuid;
            }

            if (newTarget || stayAngryIfTargetPresent) {
                StartTimer();
            }
        }

        if (remembered != null && !IsAngry && (mob.Target == null || !IsValidPlayerTarget(mob.Target) || !stayAngryIfTargetPresent)) {
            StopBeingAngry();
        }

        if (remembered is { } angryAt && mob.World is { } world
            && world.Players.FirstOrDefault(p => p.Uuid == angryAt) is { GameMode: GameMode.Creative or GameMode.Spectator }) {
            StopBeingAngry();
        }
    }

    private static bool IsValidPlayerTarget(LivingEntity target) {
        return target is Player { GameMode: not (GameMode.Creative or GameMode.Spectator) };
    }
}
