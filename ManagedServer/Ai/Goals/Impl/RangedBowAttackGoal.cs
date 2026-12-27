using ManagedServer.Ai.Util;
using ManagedServer.Entities.Types;
using ManagedServer.Projectiles;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>RangedBowAttackGoal</c>: close in until the target has been in sight for a second and
/// within range, then strafe around it, drawing for a full second and loosing, with
/// <see cref="AttackIntervalMin"/> ticks between shots.
/// </summary>
/// <remarks>
/// The draw is the mob's own use of its bow (<see cref="LivingEntity.StartUsingItem"/>), which is what
/// the client animates, and the power is <see cref="ProjectileWeapons.GetPowerForTime"/> of how long it
/// was held.
/// </remarks>
public class RangedBowAttackGoal : Goal {
    private readonly Mob _mob;
    private readonly IRangedAttackMob _shooter;
    private readonly double _speedModifier;
    private readonly float _attackRadiusSqr;
    private int _attackTime = -1;
    private int _seeTime;
    private bool _strafingClockwise;
    private bool _strafingBackwards;
    private int _strafingTime = -1;

    public RangedBowAttackGoal(Mob mob, IRangedAttackMob shooter, double speedModifier, int attackIntervalMin, float attackRadius) {
        _mob = mob;
        _shooter = shooter;
        _speedModifier = speedModifier;
        AttackIntervalMin = attackIntervalMin;
        _attackRadiusSqr = attackRadius * attackRadius;
        SetFlags(GoalFlag.Move | GoalFlag.Look);
    }

    /// <summary><c>setMinAttackInterval</c>: what a skeleton sets from the difficulty.</summary>
    public int AttackIntervalMin { get; set; }

    public override bool CanUse() {
        return _mob.Target != null && IsHoldingBow();
    }

    protected virtual bool IsHoldingBow() {
        return _mob.GetItemInHand(Hand.MainHand).Type.Identifier == Item.Bow.Identifier
               || _mob.GetItemInHand(Hand.OffHand).Type.Identifier == Item.Bow.Identifier;
    }

    public override bool CanContinueToUse() {
        return (CanUse() || !_mob.Navigation.IsDone) && IsHoldingBow();
    }

    public override void Start() {
        _mob.Aggressive = true;
    }

    public override void Stop() {
        _mob.Aggressive = false;
        _seeTime = 0;
        _attackTime = -1;
        _mob.StopUsingItem();
    }

    public override bool RequiresUpdateEveryTick => true;

    public override void Tick() {
        if (_mob.Target is not { } target) {
            return;
        }

        double dx = target.Position.X - _mob.Position.X;
        double dy = target.Position.Y - _mob.Position.Y;
        double dz = target.Position.Z - _mob.Position.Z;
        double targetDistSqr = dx * dx + dy * dy + dz * dz;
        bool hasLineOfSight = _mob.Sensing.HasLineOfSight(target);
        bool hadLineOfSight = _seeTime > 0;
        if (hasLineOfSight != hadLineOfSight) {
            _seeTime = 0;
        }

        if (hasLineOfSight) {
            _seeTime++;
        }
        else {
            _seeTime--;
        }

        if (!(targetDistSqr > _attackRadiusSqr) && _seeTime >= 20) {
            _mob.Navigation.Stop();
            _strafingTime++;
        }
        else {
            _mob.Navigation.MoveTo(target, _speedModifier);
            _strafingTime = -1;
        }

        if (_strafingTime >= 20) {
            if (_mob.Random.NextFloat() < 0.3) {
                _strafingClockwise = !_strafingClockwise;
            }

            if (_mob.Random.NextFloat() < 0.3) {
                _strafingBackwards = !_strafingBackwards;
            }

            _strafingTime = 0;
        }

        if (_strafingTime > -1) {
            if (targetDistSqr > _attackRadiusSqr * 0.75f) {
                _strafingBackwards = false;
            }
            else if (targetDistSqr < _attackRadiusSqr * 0.25f) {
                _strafingBackwards = true;
            }

            _mob.MoveControl.Strafe(_strafingBackwards ? -0.5f : 0.5f, _strafingClockwise ? 0.5f : -0.5f);
            _mob.LookAtInstantly(target, 30.0f, 30.0f);
        }
        else {
            _mob.LookControl.SetLookAt(target, 30.0f, 30.0f);
        }

        if (_mob.IsUsingItem) {
            if (!hasLineOfSight && _seeTime < -60) {
                _mob.StopUsingItem();
            }
            else if (hasLineOfSight) {
                int pullTime = _mob.TicksUsingItem;
                if (pullTime >= 20) {
                    _mob.StopUsingItem();
                    _shooter.PerformRangedAttack(target, ProjectileWeapons.GetPowerForTime(pullTime));
                    _attackTime = AttackIntervalMin;
                }
            }
        }
        else if (--_attackTime <= 0 && _seeTime >= -60) {
            _mob.StartUsingItem(ProjectileWeapons.WeaponHoldingHand(_mob, Item.Bow.Identifier));
        }
    }
}
