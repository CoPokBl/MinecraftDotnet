using ManagedServer.Ai.Navigation;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Tamable;
using Minecraft.Data.Generated;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>FollowOwnerGoal</c>: once the owner is further than the start distance, walk to it,
/// re-pathing every ten ticks, until within the stop distance; twelve blocks behind, teleport instead.
/// Water costs nothing while it runs.
/// </summary>
public class FollowOwnerGoal : Goal {
    private readonly TamableAnimal _tamable;
    private readonly double _speedModifier;
    private readonly float _stopDistance;
    private readonly float _startDistance;
    private LivingEntity? _owner;
    private int _timeToRecalcPath;
    private float _oldWaterCost;

    public FollowOwnerGoal(TamableAnimal tamable, double speedModifier, float startDistance, float stopDistance) {
        _tamable = tamable;
        _speedModifier = speedModifier;
        _startDistance = startDistance;
        _stopDistance = stopDistance;
        SetFlags(GoalFlag.Move | GoalFlag.Look);
        if (tamable.Navigation is not (GroundPathNavigation or FlyingPathNavigation)) {
            throw new ArgumentException("Unsupported mob type for FollowOwnerGoal");
        }
    }

    public override bool CanUse() {
        if (_tamable.Owner is not { } owner || _tamable.UnableToMoveToOwner) {
            return false;
        }

        if (DistanceSqr(owner) < _startDistance * _startDistance) {
            return false;
        }

        _owner = owner;
        return true;
    }

    public override bool CanContinueToUse() {
        if (_tamable.Navigation.IsDone || _tamable.UnableToMoveToOwner) {
            return false;
        }

        return !(DistanceSqr(_owner!) <= _stopDistance * _stopDistance);
    }

    public override void Start() {
        _timeToRecalcPath = 0;
        _oldWaterCost = _tamable.GetPathfindingMalus(PathType.Water);
        _tamable.SetPathfindingMalus(PathType.Water, 0.0f);
    }

    public override void Stop() {
        _owner = null;
        _tamable.Navigation.Stop();
        _tamable.SetPathfindingMalus(PathType.Water, _oldWaterCost);
    }

    public override void Tick() {
        bool isOwnerFarAway = _tamable.ShouldTryTeleportToOwner;
        if (!isOwnerFarAway) {
            _tamable.LookControl.SetLookAt(_owner!, 10.0f, _tamable.MaxHeadXRot);
        }

        if (--_timeToRecalcPath <= 0) {
            _timeToRecalcPath = AdjustedTickDelay(10);
            if (isOwnerFarAway) {
                _tamable.TryToTeleportToOwner();
            }
            else {
                _tamable.Navigation.MoveTo(_owner!, _speedModifier);
            }
        }
    }

    private double DistanceSqr(Entity other) {
        double dx = other.Position.X - _tamable.Position.X, dy = other.Position.Y - _tamable.Position.Y, dz = other.Position.Z - _tamable.Position.Z;
        return dx * dx + dy * dy + dz * dz;
    }
}
