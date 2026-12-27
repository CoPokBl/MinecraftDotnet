using ManagedServer.Ai.Navigation;
using ManagedServer.Entities.Types;
using Minecraft.Data.Generated;
using Minecraft.Physics;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>FollowMobGoal</c>: follow the first visible mob of another class in the area, keeping
/// the stop distance, and back off when too close.
/// </summary>
public class FollowMobGoal : Goal {
    private readonly Mob _mob;
    private readonly double _speedModifier;
    private readonly float _stopDistance;
    private readonly float _areaSize;
    private Mob? _followingMob;
    private int _timeToRecalcPath;
    private float _oldWaterCost;

    public FollowMobGoal(Mob mob, double speedModifier, float stopDistance, float areaSize) {
        _mob = mob;
        _speedModifier = speedModifier;
        _stopDistance = stopDistance;
        _areaSize = areaSize;
        SetFlags(GoalFlag.Move | GoalFlag.Look);
        if (mob.Navigation is not (GroundPathNavigation or FlyingPathNavigation)) {
            throw new ArgumentException("Unsupported mob type for FollowMobGoal");
        }
    }

    public override bool CanUse() {
        if (_mob.Manager == null) {
            return false;
        }

        Box box = new Box(_mob.BoundingBox).Translate(_mob.Position).Inflate(_areaSize);
        foreach (Entity entity in _mob.Manager.GetEntitiesInBox(box)) {
            if (entity is Mob other && other.GetType() != _mob.GetType() && !other.Effects.Has(PotionEffectType.Invisibility)) {
                _followingMob = other;
                return true;
            }
        }

        return false;
    }

    public override bool CanContinueToUse() {
        return _followingMob != null && !_mob.Navigation.IsDone && DistanceSqr(_followingMob) > _stopDistance * _stopDistance;
    }

    public override void Start() {
        _timeToRecalcPath = 0;
        _oldWaterCost = _mob.GetPathfindingMalus(PathType.Water);
        _mob.SetPathfindingMalus(PathType.Water, 0.0f);
    }

    public override void Stop() {
        _followingMob = null;
        _mob.Navigation.Stop();
        _mob.SetPathfindingMalus(PathType.Water, _oldWaterCost);
    }

    public override void Tick() {
        if (_followingMob == null) {
            return;
        }

        _mob.LookControl.SetLookAt(_followingMob, 10.0f, _mob.MaxHeadXRot);
        if (--_timeToRecalcPath > 0) {
            return;
        }

        _timeToRecalcPath = AdjustedTickDelay(10);
        double distSqr = DistanceSqr(_followingMob);
        if (!(distSqr <= _stopDistance * _stopDistance)) {
            _mob.Navigation.MoveTo(_followingMob, _speedModifier);
            return;
        }

        _mob.Navigation.Stop();
        Ai.Control.LookControl look = _followingMob.LookControl;
        if (distSqr <= _stopDistance || (look.WantedX == _mob.Position.X && look.WantedY == _mob.Position.Y && look.WantedZ == _mob.Position.Z)) {
            double deltaX = _followingMob.Position.X - _mob.Position.X;
            double deltaZ = _followingMob.Position.Z - _mob.Position.Z;
            _mob.Navigation.MoveTo(_mob.Position.X - deltaX, _mob.Position.Y, _mob.Position.Z - deltaZ, _speedModifier);
        }
    }

    private double DistanceSqr(Entity other) {
        double dx = _mob.Position.X - other.Position.X, dy = _mob.Position.Y - other.Position.Y, dz = _mob.Position.Z - other.Position.Z;
        return dx * dx + dy * dy + dz * dz;
    }
}
