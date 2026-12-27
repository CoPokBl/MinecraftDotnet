using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Explosions;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>SwellGoal</c>: a creeper within three blocks of its target stops and swells, and keeps
/// swelling while the target stays within seven and in sight. It decides the direction alone; the count
/// and the explosion are <see cref="Creeper"/>'s.
/// </summary>
public class SwellGoal : Goal {
    private readonly Creeper _creeper;
    private LivingEntity? _target;

    public SwellGoal(Creeper creeper) {
        _creeper = creeper;
        SetFlags(GoalFlag.Move);
    }

    public override bool CanUse() {
        LivingEntity? target = _creeper.Target;
        return _creeper.SwellDir > 0
               || (target != null && !IsDeadOrDying(target) && DistanceToSqr(_creeper, target) < 9.0);
    }

    public override void Start() {
        _creeper.Navigation.Stop();
        _target = _creeper.Target;
    }

    public override void Stop() {
        _target = null;
    }

    public override bool RequiresUpdateEveryTick => true;

    public override void Tick() {
        if (_target == null || IsDeadOrDying(_target)) {
            _creeper.SwellDir = -1;
        }
        else if (DistanceToSqr(_creeper, _target) > 49.0) {
            _creeper.SwellDir = -1;
        }
        else if (!_creeper.Sensing.HasLineOfSight(_target)) {
            _creeper.SwellDir = -1;
        }
        else {
            _creeper.SwellDir = 1;
        }
    }

    /// <summary><c>LivingEntity.isDeadOrDying</c>.</summary>
    private static bool IsDeadOrDying(LivingEntity entity) => entity.Health <= 0.0f;

    private static double DistanceToSqr(Entity a, Entity b) => Explosion.DistanceToSqr(a, b.Position);
}
