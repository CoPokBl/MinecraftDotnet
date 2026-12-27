using ManagedServer.Entities.Types;
using Minecraft.Schemas;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>RangedAttackGoal</c>: close to within range with the target in sight for a quarter
/// second, then fire on an interval scaled by how far the target is, at a power that is the same
/// fraction. A drowned's trident.
/// </summary>
public class RangedAttackGoal : Goal {
    private readonly Mob _mob;
    private readonly IRangedAttackMob _rangedAttackMob;
    private LivingEntity? _target;
    private int _attackTime = -1;
    private readonly double _speedModifier;
    private int _seeTime;
    private readonly int _attackIntervalMin;
    private readonly int _attackIntervalMax;
    private readonly float _attackRadius;
    private readonly float _attackRadiusSqr;

    public RangedAttackGoal(Mob mob, IRangedAttackMob rangedAttackMob, double speedModifier, int attackIntervalMin,
        int attackIntervalMax, float attackRadius) {
        _mob = mob;
        _rangedAttackMob = rangedAttackMob;
        _speedModifier = speedModifier;
        _attackIntervalMin = attackIntervalMin;
        _attackIntervalMax = attackIntervalMax;
        _attackRadius = attackRadius;
        _attackRadiusSqr = attackRadius * attackRadius;
        SetFlags(GoalFlag.Move | GoalFlag.Look);
    }

    public override bool CanUse() {
        if (_mob.Target is { IsAlive: true } target) {
            _target = target;
            return true;
        }

        return false;
    }

    public override bool CanContinueToUse() {
        return CanUse() || _target is { IsAlive: true } && !_mob.Navigation.IsDone;
    }

    public override void Stop() {
        _target = null;
        _seeTime = 0;
        _attackTime = -1;
    }

    public override bool RequiresUpdateEveryTick => true;

    public override void Tick() {
        if (_target is not { } target) {
            return;
        }

        double dx = target.Position.X - _mob.Position.X;
        double dy = target.Position.Y - _mob.Position.Y;
        double dz = target.Position.Z - _mob.Position.Z;
        double targetDistSqr = dx * dx + dy * dy + dz * dz;
        bool hasLineOfSight = _mob.Sensing.HasLineOfSight(target);
        _seeTime = hasLineOfSight ? _seeTime + 1 : 0;

        if (!(targetDistSqr > _attackRadiusSqr) && _seeTime >= 5) {
            _mob.Navigation.Stop();
        }
        else {
            _mob.Navigation.MoveTo(target, _speedModifier);
        }

        _mob.LookControl.SetLookAt(target, 30.0f, 30.0f);
        if (--_attackTime == 0) {
            if (!hasLineOfSight) {
                return;
            }

            float dist = (float)Math.Sqrt(targetDistSqr) / _attackRadius;
            float power = Math.Clamp(dist, 0.1f, 1.0f);
            _rangedAttackMob.PerformRangedAttack(target, power);
            _attackTime = Mth.Floor(dist * (_attackIntervalMax - _attackIntervalMin) + _attackIntervalMin);
        }
        else if (_attackTime < 0) {
            _attackTime = Mth.Floor(Mth.Lerp(Math.Sqrt(targetDistSqr) / _attackRadius, _attackIntervalMin, (double)_attackIntervalMax));
        }
    }
}
