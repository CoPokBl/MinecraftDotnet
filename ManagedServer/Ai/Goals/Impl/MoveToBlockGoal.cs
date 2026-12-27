using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>MoveToBlockGoal</c>: every ten seconds or so, search outwards ring by ring for a block the
/// subclass wants and walk on top of it, giving up after a minute of trying or a random stay.
/// <p/>
/// The search order is the rule a subclass depends on: layers alternate up and down from the start
/// (0, 1, -1, 2, -2, ...), and each ring is walked along x and z alternating sign the same way, so of two
/// equally near blocks the one vanilla picks is the one found here. There is no home restriction, so every
/// position is within it.
/// </summary>
public abstract class MoveToBlockGoal : Goal {
    private const int GiveUpTicks = 1200;

    protected readonly Mob Mob;
    public readonly double SpeedModifier;
    protected int NextStartTick;
    protected int TryTicks;
    private int _maxStayTicks;
    protected Vec3<int> BlockPos = Vec3<int>.Zero;
    private bool _reachedTarget;
    private readonly int _searchRange;
    private readonly int _verticalSearchRange;
    protected int VerticalSearchStart;

    protected MoveToBlockGoal(Mob mob, double speedModifier, int searchRange, int verticalSearchRange = 1) {
        Mob = mob;
        SpeedModifier = speedModifier;
        _searchRange = searchRange;
        _verticalSearchRange = verticalSearchRange;
        SetFlags(GoalFlag.Move | GoalFlag.Jump);
    }

    public override bool CanUse() {
        if (NextStartTick > 0) {
            NextStartTick--;
            return false;
        }

        NextStartTick = NextStartTickFor(Mob);
        return FindNearestBlock();
    }

    protected virtual int NextStartTickFor(Mob mob) {
        return ReducedTickDelay(200 + mob.Random.NextInt(200));
    }

    public override bool CanContinueToUse() {
        return TryTicks >= -_maxStayTicks && TryTicks <= GiveUpTicks && IsValidTarget(Mob.World!, BlockPos);
    }

    public override void Start() {
        MoveMobToBlock();
        TryTicks = 0;
        _maxStayTicks = Mob.Random.NextInt(Mob.Random.NextInt(1200) + 1200) + 1200;
    }

    protected virtual void MoveMobToBlock() {
        Mob.Navigation.MoveTo(BlockPos.X + 0.5, BlockPos.Y + 1, BlockPos.Z + 0.5, SpeedModifier);
    }

    public virtual double AcceptedDistance => 1.0;

    protected virtual Vec3<int> MoveToTarget => new(BlockPos.X, BlockPos.Y + 1, BlockPos.Z);

    public override bool RequiresUpdateEveryTick => true;

    public override void Tick() {
        Vec3<int> target = MoveToTarget;
        double dx = target.X + 0.5 - Mob.Position.X, dy = target.Y + 0.5 - Mob.Position.Y, dz = target.Z + 0.5 - Mob.Position.Z;
        if (!(dx * dx + dy * dy + dz * dz < AcceptedDistance * AcceptedDistance)) {
            _reachedTarget = false;
            TryTicks++;
            if (ShouldRecalculatePath()) {
                Mob.Navigation.MoveTo(target.X + 0.5, target.Y, target.Z + 0.5, SpeedModifier);
            }
        }
        else {
            _reachedTarget = true;
            TryTicks--;
        }
    }

    public virtual bool ShouldRecalculatePath() {
        return TryTicks % 40 == 0;
    }

    protected bool IsReachedTarget => _reachedTarget;

    protected bool FindNearestBlock() {
        World world = Mob.World!;
        Vec3<int> mobPos = Mob.Position.ToBlockPos();
        for (int y = VerticalSearchStart; y <= _verticalSearchRange; y = y > 0 ? -y : 1 - y) {
            for (int r = 0; r < _searchRange; r++) {
                for (int x = 0; x <= r; x = x > 0 ? -x : 1 - x) {
                    for (int z = x < r && x > -r ? r : 0; z <= r; z = z > 0 ? -z : 1 - z) {
                        Vec3<int> pos = new(mobPos.X + x, mobPos.Y + y - 1, mobPos.Z + z);
                        if (IsValidTarget(world, pos)) {
                            BlockPos = pos;
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    protected abstract bool IsValidTarget(World world, Vec3<int> pos);
}
