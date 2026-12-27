using ManagedServer.Entities.Types;
using ManagedServer.Pathfinding;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Placement.Helpers;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using Path = ManagedServer.Pathfinding.Path;

namespace ManagedServer.Ai.Navigation;

/// <summary>
/// A navigation for something that flies, vanilla's <c>FlyingPathNavigation</c>: A* over
/// <see cref="FlyNodeEvaluator"/>, handing the move control each node's own position (no floor lookup),
/// and cutting a corner whenever the straight line to the next node is clear of blocks and fluids.
/// </summary>
public class FlyingPathNavigation(Mob mob, World world) : PathNavigation(mob, world) {
    protected override PathFinder CreatePathFinder(int maxVisitedNodes) {
        NodeEvaluator = new FlyNodeEvaluator();
        return new PathFinder(NodeEvaluator, maxVisitedNodes);
    }

    protected override bool CanMoveDirectly(Vec3<double> from, Vec3<double> to) {
        return IsClearForMovementBetween(Mob, from, to, true);
    }

    /// <summary>Nothing here rides anything, so <c>!isPassenger()</c> is always true.</summary>
    protected override bool CanUpdatePath() {
        return true;
    }

    protected override Vec3<double> GetTempMobPos() {
        return Mob.Position;
    }

    public override Path? CreatePath(Entity target, int reachRange) {
        return CreatePath(target.Position.ToBlockPos(), reachRange);
    }

    /// <summary>
    /// <c>FlyingPathNavigation.tick</c>: the base tick with the airborne advance replaced by "the mob is in
    /// the node's block", and no ground height.
    /// </summary>
    public override void Tick() {
        Tick_++;
        if (HasDelayedRecomputation) {
            RecomputePath();
        }

        if (IsDone) {
            return;
        }

        if (CanUpdatePath()) {
            FollowThePath();
        }
        else if (CurrentPath is { IsDone: false }) {
            Vec3<double> pos = CurrentPath.GetNextEntityPos(Mob);
            if (Mth.Floor(Mob.Position.X) == Mth.Floor(pos.X) && Mth.Floor(Mob.Position.Y) == Mth.Floor(pos.Y)
                && Mth.Floor(Mob.Position.Z) == Mth.Floor(pos.Z)) {
                CurrentPath.Advance();
            }
        }

        if (IsDone) {
            return;
        }

        Vec3<double> target = CurrentPath!.GetNextEntityPos(Mob);
        Mob.MoveControl.SetWantedPosition(target.X, target.Y, target.Z, SpeedModifier);
    }

    /// <summary>
    /// <c>BlockState.entityCanStandOn</c>: the block's own <b>collision</b> shape has a full top face. Not
    /// <c>isFaceSturdy</c>, which reads the support shape.
    /// </summary>
    public override bool IsStableDestination(Vec3<int> pos) {
        return ShapeSupport.IsFaceFull(World.GetBlockOr(pos, Block.Air).CollisionShape, BlockFace.PosY);
    }

    public override bool CanNavigateGround => false;
}
