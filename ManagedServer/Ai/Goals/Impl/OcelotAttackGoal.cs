using ManagedServer.Entities.Types;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>OcelotAttackGoal</c>, which cats use too: chase the target, faster when close, and swipe
/// once a second within twice the mob's width.
/// </summary>
public class OcelotAttackGoal : Goal {
    private readonly Mob _mob;
    private LivingEntity? _target;
    private int _attackTime;

    public OcelotAttackGoal(Mob mob) {
        _mob = mob;
        SetFlags(GoalFlag.Move | GoalFlag.Look);
    }

    public override bool CanUse() {
        _target = _mob.Target;
        return _target != null;
    }

    public override bool CanContinueToUse() {
        if (_target is not { IsAlive: true }) {
            return false;
        }

        return !(DistanceSqr(_target) > 225.0) && (!_mob.Navigation.IsDone || CanUse());
    }

    public override void Stop() {
        _target = null;
        _mob.Navigation.Stop();
    }

    public override bool RequiresUpdateEveryTick => true;

    public override void Tick() {
        _mob.LookControl.SetLookAt(_target!, 30.0f, 30.0f);
        double meleeRadiusSqr = _mob.BbWidth * 2.0f * (_mob.BbWidth * 2.0f);
        double distSqr = DistanceSqr(_target!);
        double speedModifier = 0.8;
        if (distSqr > meleeRadiusSqr && distSqr < 16.0) {
            speedModifier = 1.33;
        }
        else if (distSqr < 225.0) {
            speedModifier = 0.6;
        }

        _mob.Navigation.MoveTo(_target!, speedModifier);
        _attackTime = Math.Max(_attackTime - 1, 0);
        if (!(distSqr > meleeRadiusSqr) && _attackTime <= 0) {
            _attackTime = 20;
            _mob.DoHurtTarget(_mob.World!, _target!);
        }
    }

    private double DistanceSqr(Entity other) {
        double dx = _mob.Position.X - other.Position.X, dy = _mob.Position.Y - other.Position.Y, dz = _mob.Position.Z - other.Position.Z;
        return dx * dx + dy * dy + dz * dz;
    }
}
