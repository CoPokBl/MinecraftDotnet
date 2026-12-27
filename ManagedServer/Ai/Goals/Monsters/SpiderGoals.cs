using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Goals.Target;
using ManagedServer.Entities.Types;

namespace ManagedServer.Ai.Goals.Monsters;

/// <summary>
/// <c>Spider.SpiderAttackGoal</c>: a melee chase that follows an unseen target, and which in bright
/// light gives up one tick in a hundred and drops the target with it. That is how a spider goes neutral
/// at dawn without forgetting a fight the instant the sun comes up. The passenger check is left out.
/// </summary>
public class SpiderAttackGoal(Mob mob) : MeleeAttackGoal(mob, 1.0, true) {
    public override bool CanContinueToUse() {
        float brightness = Mob.LightLevelDependentMagicValue;
        if (brightness >= 0.5f && Mob.Random.NextInt(100) == 0) {
            Mob.Target = null;
            return false;
        }

        return base.CanContinueToUse();
    }
}

/// <summary>
/// <c>Spider.SpiderTargetGoal</c>: the nearest target goal, never started in bright light. A spider
/// already fighting keeps the target; this only stops it picking a new one by day.
/// </summary>
public class SpiderTargetGoal(Mob mob, Func<LivingEntity, bool> matches)
    : NearestAttackableTargetGoal(mob, matches, mustSee: true) {
    public override bool CanUse() {
        return Mob.LightLevelDependentMagicValue < 0.5f && base.CanUse();
    }
}
