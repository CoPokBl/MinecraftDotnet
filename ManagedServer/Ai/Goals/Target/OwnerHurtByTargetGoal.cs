using ManagedServer.Ai.Targeting;
using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Tamable;

namespace ManagedServer.Ai.Goals.Target;

/// <summary>
/// Vanilla's <c>OwnerHurtByTargetGoal</c>: a tame pet not ordered to sit goes for whatever last hurt its
/// owner, once per hit, unless the owner's last damage in the past five seconds is one pets do not avenge.
/// </summary>
public class OwnerHurtByTargetGoal : TargetGoal {
    private readonly TamableAnimal _tameAnimal;
    private LivingEntity? _ownerLastHurtBy;
    private int _timestamp;

    public OwnerHurtByTargetGoal(TamableAnimal tameAnimal) : base(tameAnimal, false) {
        _tameAnimal = tameAnimal;
        SetFlags(GoalFlag.Target);
    }

    public override bool CanUse() {
        if (!_tameAnimal.IsTame || _tameAnimal.OrderedToSit || _tameAnimal.Owner is not { } owner) {
            return false;
        }

        if (owner.GetLastDamageSource(100) is not { } source || owner.World is not { } world
            || source.IsIn(world.Server.Registry, NoWolfRetaliation)) {
            return false;
        }

        _ownerLastHurtBy = owner.LastHurtByMob;
        return owner.LastHurtByMobTimestamp != _timestamp
               && CanAttack(_ownerLastHurtBy, TargetingConditions.ForCombat())
               && _tameAnimal.WantsToAttack(_ownerLastHurtBy!, owner);
    }

    public static readonly Minecraft.Schemas.Identifier NoWolfRetaliation = "minecraft:no_wolf_retaliation";

    public override void Start() {
        Mob.Target = _ownerLastHurtBy;
        if (_tameAnimal.Owner is { } owner) {
            _timestamp = owner.LastHurtByMobTimestamp;
        }

        base.Start();
    }
}
