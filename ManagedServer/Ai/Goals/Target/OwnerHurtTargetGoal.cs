using ManagedServer.Ai.Targeting;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Tamable;

namespace ManagedServer.Ai.Goals.Target;

/// <summary>
/// Vanilla's <c>OwnerHurtTargetGoal</c>: a tame pet not ordered to sit goes for whatever its owner last hit,
/// once per hit. What the owner last hit is <see cref="LivingEntity.LastAttacked"/>.
/// </summary>
public class OwnerHurtTargetGoal : TargetGoal {
    private readonly TamableAnimal _tameAnimal;
    private LivingEntity? _ownerLastHurt;
    private int _timestamp;

    public OwnerHurtTargetGoal(TamableAnimal tameAnimal) : base(tameAnimal, false) {
        _tameAnimal = tameAnimal;
        SetFlags(GoalFlag.Target);
    }

    public override bool CanUse() {
        if (!_tameAnimal.IsTame || _tameAnimal.OrderedToSit || _tameAnimal.Owner is not { } owner) {
            return false;
        }

        _ownerLastHurt = owner.LastAttacked;
        return owner.LastAttackedTimestamp != _timestamp
               && CanAttack(_ownerLastHurt, TargetingConditions.ForCombat())
               && _tameAnimal.WantsToAttack(_ownerLastHurt!, owner);
    }

    public override void Start() {
        Mob.Target = _ownerLastHurt;
        if (_tameAnimal.Owner is { } owner) {
            _timestamp = owner.LastAttackedTimestamp;
        }

        base.Start();
    }
}
