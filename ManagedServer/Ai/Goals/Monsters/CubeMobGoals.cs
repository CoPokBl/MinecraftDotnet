using ManagedServer.Ai.Control;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Fluids;
using Minecraft.Data.Generated;
using Minecraft.Fluids;

namespace ManagedServer.Ai.Goals.Monsters;

/// <summary>
/// <c>AbstractCubeMob.CubeMobAttackGoal</c>: face the target and jump at it, more often when it can
/// hurt. It never touches the target itself; the damage is contact. It gives up after fifteen seconds of
/// selector ticks, at which point the target goal is free to pick the same target again.
/// </summary>
public class CubeMobAttackGoal : Goal {
    private readonly AbstractCubeMob _cube;
    private int _growTiredTimer;

    public CubeMobAttackGoal(AbstractCubeMob cube) {
        _cube = cube;
        SetFlags(GoalFlag.Look);
    }

    public override bool CanUse() {
        return _cube.Target is { } target && _cube.CanAttack(target) && _cube.MoveControl is CubeMobMoveControl;
    }

    public override void Start() {
        _growTiredTimer = ReducedTickDelay(300);
    }

    public override bool CanContinueToUse() {
        return _cube.Target is { } target && _cube.CanAttack(target) && --_growTiredTimer > 0;
    }

    public override bool RequiresUpdateEveryTick => true;

    public override void Tick() {
        if (_cube.Target is { } target) {
            Ai.Util.MobRotation.LookAtInstantly(_cube, target, 10.0f, 10.0f);
        }

        if (_cube.MoveControl is CubeMobMoveControl control) {
            control.SetDirection(_cube.Yaw.DegreesF, _cube.CanDealDamage);
        }
    }
}

/// <summary><c>AbstractCubeMob.CubeMobFloatGoal</c>: jump four ticks in five while in water or lava.</summary>
public class CubeMobFloatGoal : Goal {
    private readonly AbstractCubeMob _cube;

    public CubeMobFloatGoal(AbstractCubeMob cube) {
        _cube = cube;
        SetFlags(GoalFlag.Jump | GoalFlag.Move);
        cube.Navigation.CanFloat = true;
    }

    public override bool CanUse() {
        return IsInLiquid(_cube) && _cube.MoveControl is CubeMobMoveControl;
    }

    public override bool RequiresUpdateEveryTick => true;

    public override void Tick() {
        if (_cube.Random.NextFloat() < 0.8f) {
            _cube.JumpControl.Jump();
        }

        if (_cube.MoveControl is CubeMobMoveControl control) {
            control.SetWantedMovement(1.2);
        }
    }

    internal static bool IsInLiquid(Entity entity) {
        return entity.World is { } world
               && (EntityFluids.IsIn(world, entity, FluidKind.Water) || EntityFluids.IsIn(world, entity, FluidKind.Lava));
    }
}

/// <summary>
/// <c>AbstractCubeMob.CubeMobKeepOnJumpingGoal</c>: always asking to move, which is the only thing that
/// counts the jump delay down. Ticked every other tick, as it does not ask for every one.
/// </summary>
public class CubeMobKeepOnJumpingGoal : Goal {
    private readonly AbstractCubeMob _cube;

    public CubeMobKeepOnJumpingGoal(AbstractCubeMob cube) {
        _cube = cube;
        SetFlags(GoalFlag.Jump | GoalFlag.Move);
    }

    /// <summary>Never a passenger here.</summary>
    public override bool CanUse() => true;

    public override void Tick() {
        if (_cube.MoveControl is CubeMobMoveControl control) {
            control.SetWantedMovement(1.0);
        }
    }
}

/// <summary>
/// <c>AbstractCubeMob.CubeMobRandomDirectionGoal</c>: with nothing to fight, a new heading every two to
/// five seconds while on the ground or in a liquid.
/// </summary>
public class CubeMobRandomDirectionGoal : Goal {
    private readonly AbstractCubeMob _cube;
    private float _chosenDegrees;
    private int _nextRandomizeTime;

    public CubeMobRandomDirectionGoal(AbstractCubeMob cube) {
        _cube = cube;
        SetFlags(GoalFlag.Look);
    }

    public override bool CanUse() {
        return _cube.Target == null
               && (_cube.OnGround || CubeMobFloatGoal.IsInLiquid(_cube) || _cube.Effects.Has(PotionEffectType.Levitation))
               && _cube.MoveControl is CubeMobMoveControl;
    }

    public override void Tick() {
        if (--_nextRandomizeTime <= 0) {
            _nextRandomizeTime = AdjustedTickDelay(40 + _cube.Random.NextInt(60));
            _chosenDegrees = _cube.Random.NextInt(360);
        }

        if (_cube.MoveControl is CubeMobMoveControl control) {
            control.SetDirection(_chosenDegrees, false);
        }
    }
}
