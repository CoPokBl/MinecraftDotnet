using ManagedServer.Entities.Types;
using ManagedServer.Fluids;
using Minecraft.Fluids;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Keep jumping while in deep water, vanilla's <c>FloatGoal</c>. It drives the jump control and
/// nothing else, so how far it gets a mob is up to the physics: the fluid jump in
/// <c>LivingEntity.aiStep</c> is not modelled, and a mob in water only jumps when it is also standing on
/// something.
/// </summary>
public class FloatGoal : Goal {
    private readonly Mob _mob;

    /// <summary>Also <c>setCanFloat(true)</c> on the navigation, as vanilla's constructor does.</summary>
    public FloatGoal(Mob mob) {
        _mob = mob;
        SetFlags(GoalFlag.Jump);
        mob.Navigation.CanFloat = true;
    }

    /// <summary>
    /// <c>isInFluidDeeperThan(getFluidJumpThreshold(), ENTITY_FLOATABLE) || isInLava()</c>. The tag is
    /// water alone, and the threshold is 0.4 for anything whose eyes are at least that high.
    /// </summary>
    public override bool CanUse() {
        if (_mob.World is not { } world) {
            return false;
        }

        double threshold = _mob.Type.EyeHeight < 0.4 ? 0.0 : 0.4;
        return EntityFluids.FluidHeight(world, _mob, FluidKind.Water) > threshold
               || EntityFluids.IsIn(world, _mob, FluidKind.Lava);
    }

    public override bool RequiresUpdateEveryTick => true;

    public override void Tick() {
        if (_mob.Random.NextFloat() < 0.8f) {
            _mob.JumpControl.Jump();
        }
    }
}
