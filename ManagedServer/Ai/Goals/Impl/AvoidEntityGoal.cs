using ManagedServer.Ai.Targeting;
using ManagedServer.Ai.Util;
using ManagedServer.Entities.Types;
using ManagedServer.Explosions;
using ManagedServer.Pathfinding;
using Minecraft.Physics;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>AvoidEntityGoal</c>: run from the nearest entity of a kind within range, walking while it
/// is further than seven blocks and sprinting once it is closer. The kind is a predicate where vanilla
/// takes a class, so <see cref="OfType"/> is the class form.
/// </summary>
public class AvoidEntityGoal : Goal {
    protected readonly Mob Mob;
    private readonly Func<LivingEntity, bool> _avoidClass;
    private readonly double _walkSpeedModifier;
    private readonly double _sprintSpeedModifier;
    private readonly TargetingConditions _avoidEntityTargeting;
    protected readonly float MaxDist;
    protected LivingEntity? ToAvoid;
    protected Pathfinding.Path? Path;

    /// <param name="avoidClass">Vanilla's class argument: which entities count at all.</param>
    /// <param name="predicateOnAvoidEntity">
    /// Defaults to <see cref="EntitySelectors.NoCreativeOrSpectator"/>. Last of the six, as in vanilla's
    /// shorter constructor, so a positional sixth argument lands here.
    /// </param>
    /// <param name="avoidPredicate">A further filter, true for everything by default.</param>
    public AvoidEntityGoal(Mob mob, Func<LivingEntity, bool> avoidClass, float maxDist, double walkSpeedModifier,
        double sprintSpeedModifier, Func<Entity, bool>? predicateOnAvoidEntity = null,
        Func<LivingEntity, bool>? avoidPredicate = null) {
        Mob = mob;
        _avoidClass = avoidClass;
        MaxDist = maxDist;
        _walkSpeedModifier = walkSpeedModifier;
        _sprintSpeedModifier = sprintSpeedModifier;
        Func<Entity, bool> onEntity = predicateOnAvoidEntity ?? EntitySelectors.NoCreativeOrSpectator;
        Func<LivingEntity, bool> predicate = avoidPredicate ?? (_ => true);
        SetFlags(GoalFlag.Move);
        _avoidEntityTargeting = TargetingConditions.ForCombat()
            .WithRange(maxDist)
            .Selecting(target => onEntity(target) && predicate(target));
    }

    /// <summary>The class argument for an entity type and everything that extends it in the jar.</summary>
    public static Func<LivingEntity, bool> OfType(Minecraft.Data.Generated.EntityClass entityClass) {
        return entity => Minecraft.Data.Generated.EntityClasses.Is(entity.Type.Identifier, entityClass);
    }

    public override bool CanUse() {
        ToAvoid = NearestToAvoid();
        if (ToAvoid == null) {
            return false;
        }

        Vec3<double>? pos = RandomPos.GetPosAway(Mob, 16, 7, ToAvoid.Position);
        if (pos is not { } away) {
            return false;
        }

        if (Explosion.DistanceToSqr(ToAvoid, away) < Explosion.DistanceToSqr(ToAvoid, Mob.Position)) {
            return false;
        }

        Path = Mob.Navigation.CreatePath(away.X, away.Y, away.Z, 0);
        return Path != null;
    }

    /// <summary>
    /// <c>getNearestEntity</c> over <c>getEntitiesOfClass</c> with the box grown by the range across and
    /// three up and down, nearest by the squared distance from the mob's feet, the first of a tie kept.
    /// </summary>
    private LivingEntity? NearestToAvoid() {
        if (Mob.Manager == null) {
            return null;
        }

        Box area = new Box(Mob.BoundingBox).Translate(Mob.Position).Inflate(MaxDist, 3.0, MaxDist);
        LivingEntity? best = null;
        double bestDist = -1.0;
        foreach (Entity entity in Mob.Manager.GetEntitiesInBox(area)) {
            if (entity is not LivingEntity candidate || !_avoidClass(candidate)
                || !_avoidEntityTargeting.Test(Mob, candidate)) {
                continue;
            }

            double dist = Explosion.DistanceToSqr(candidate, Mob.Position);
            if (bestDist == -1.0 || dist < bestDist) {
                bestDist = dist;
                best = candidate;
            }
        }

        return best;
    }

    public override bool CanContinueToUse() {
        return !Mob.Navigation.IsDone;
    }

    public override void Start() {
        Mob.Navigation.MoveTo(Path, _walkSpeedModifier);
    }

    public override void Stop() {
        ToAvoid = null;
    }

    public override void Tick() {
        if (ToAvoid != null && Explosion.DistanceToSqr(Mob, ToAvoid.Position) < 49.0) {
            Mob.Navigation.SetSpeedModifier(_sprintSpeedModifier);
        }
        else {
            Mob.Navigation.SetSpeedModifier(_walkSpeedModifier);
        }
    }
}
