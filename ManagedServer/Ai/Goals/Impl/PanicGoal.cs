using ManagedServer.Ai.Util;
using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Run from a recent hit, vanilla's <c>PanicGoal</c>: for two seconds after damage of a type in
/// <c>minecraft:panic_causes</c>, pick a spot five blocks out and make for it.
/// <p/>
/// <b>Divergence:</b> a burning mob looks for the nearest water first upstream
/// (<c>lookForWater</c>, a Manhattan walk five out and one up or down); that branch is left out, so a
/// burning animal runs to a random spot like any other panicking one.
/// </summary>
public class PanicGoal : Goal {
    protected readonly Mob Mob;
    protected readonly double SpeedModifier;
    private readonly Identifier _panicCauses;
    protected Vec3<double> _target;

    public PanicGoal(Mob mob, double speedModifier) : this(mob, speedModifier, DamageTypeTags.PanicCauses) { }

    public PanicGoal(Mob mob, double speedModifier, Identifier panicCauses) {
        Mob = mob;
        SpeedModifier = speedModifier;
        _panicCauses = panicCauses;
        SetFlags(GoalFlag.Move);
    }

    public bool IsRunning { get; private set; }

    public override bool CanUse() {
        return ShouldPanic() && FindRandomPosition();
    }

    protected virtual bool ShouldPanic() {
        return Mob.World is { } world && Mob.GetLastDamageSource() is { } source
                                      && source.IsIn(world.Server.Registry, _panicCauses);
    }

    protected virtual bool FindRandomPosition() {
        if (RandomPos.GetPos(Mob, 5, 4) is not { } pos) {
            return false;
        }

        _target = pos;
        return true;
    }

    public override void Start() {
        Mob.Navigation.MoveTo(_target.X, _target.Y, _target.Z, SpeedModifier);
        IsRunning = true;
    }

    public override void Stop() {
        IsRunning = false;
    }

    public override bool CanContinueToUse() {
        return !Mob.Navigation.IsDone;
    }

    /// <summary>
    /// <c>Mob.isPanicking</c> for a goal driven mob: a running <see cref="PanicGoal"/>. The brain's
    /// panic memory has no port.
    /// </summary>
    public static bool IsPanicking(Mob mob) {
        foreach (WrappedGoal goal in mob.Goals.AvailableGoals) {
            if (goal.IsRunning && goal.Goal is PanicGoal) {
                return true;
            }
        }

        return false;
    }
}
