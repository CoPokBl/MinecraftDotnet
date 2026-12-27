using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Tamable;

namespace ManagedServer.Ai.Goals.Target;

/// <summary>
/// Vanilla's <c>NonTameRandomTargetGoal</c>: a wild pet hunts, one selection in ten, and keeps a target
/// only while the targeting conditions still pass.
/// </summary>
public class NonTameRandomTargetGoal(TamableAnimal mob, Func<LivingEntity, bool> matches, bool mustSee,
    Func<LivingEntity, bool>? selector = null) : NearestAttackableTargetGoal(mob, matches, mustSee, false, 10, selector) {
    public override bool CanUse() => !mob.IsTame && base.CanUse();

    public override bool CanContinueToUse() {
        return Mob.Target is { } target && TargetConditions.Test(Mob, target);
    }
}
