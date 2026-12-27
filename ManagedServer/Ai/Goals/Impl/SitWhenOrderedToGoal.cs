using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Tamable;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>SitWhenOrderedToGoal</c>: a pet ordered to sit does, on the ground and out of water; a
/// tame one with no owner here sits whatever it was told, and one whose nearby owner is under attack
/// gets up.
/// </summary>
public class SitWhenOrderedToGoal : Goal {
    private readonly TamableAnimal _mob;

    public SitWhenOrderedToGoal(TamableAnimal mob) {
        _mob = mob;
        SetFlags(GoalFlag.Jump | GoalFlag.Move);
    }

    public override bool CanContinueToUse() {
        return _mob.OrderedToSit;
    }

    public override bool CanUse() {
        bool orderedToSit = _mob.OrderedToSit;
        if (!orderedToSit && !_mob.IsTame) {
            return false;
        }

        if (_mob.IsInWater || !_mob.OnGround) {
            return false;
        }

        if (_mob.Owner is not { } owner || owner.World != _mob.World) {
            return true;
        }

        double dx = owner.Position.X - _mob.Position.X, dy = owner.Position.Y - _mob.Position.Y, dz = owner.Position.Z - _mob.Position.Z;
        return (dx * dx + dy * dy + dz * dz < 144.0 && owner.LastHurtByMob != null) ? false : orderedToSit;
    }

    public override void Start() {
        _mob.Navigation.Stop();
        _mob.InSittingPose = true;
    }

    public override void Stop() {
        _mob.InSittingPose = false;
    }
}
