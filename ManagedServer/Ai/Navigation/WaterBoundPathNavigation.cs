using ManagedServer.Entities.Types;
using ManagedServer.Pathfinding;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Navigation;

/// <summary>
/// A navigation for something that lives in water, vanilla's <c>WaterBoundPathNavigation</c>: A* over
/// <see cref="SwimNodeEvaluator"/>, searching only while the mob is in a liquid, and aiming at each node's
/// own height rather than a floor under it.
/// <p/>
/// Breaching (air directly above water counted as a node, and searching from out of the water) is on for
/// a dolphin alone, decided by the entity type when the path finder is built, as upstream.
/// </summary>
public class WaterBoundPathNavigation(Mob mob, World world) : PathNavigation(mob, world) {
    private bool _allowBreaching;

    protected override PathFinder CreatePathFinder(int maxVisitedNodes) {
        _allowBreaching = Mob.Type.Identifier == EntityType.Dolphin.Identifier;
        NodeEvaluator = new SwimNodeEvaluator(_allowBreaching) { CanPassDoors = false };
        return new PathFinder(NodeEvaluator, maxVisitedNodes);
    }

    protected override bool CanUpdatePath() {
        return _allowBreaching || Mob.IsInLiquid;
    }

    protected override Vec3<double> GetTempMobPos() {
        return new Vec3<double>(Mob.Position.X, Mob.Position.Y + Mob.BbHeight * 0.5, Mob.Position.Z);
    }

    protected override double GroundY(Vec3<double> target) {
        return target.Y;
    }

    protected override bool CanMoveDirectly(Vec3<double> from, Vec3<double> to) {
        return IsClearForMovementBetween(Mob, from, to, false);
    }

    /// <summary>Anything that is not a full opaque cube, the position itself rather than below it.</summary>
    public override bool IsStableDestination(Vec3<int> pos) {
        return !BlockPathData.IsSolidRender(World.GetBlockOr(pos, Block.Air));
    }

    public override bool CanFloat {
        get => base.CanFloat;
        set { }
    }

    public override bool CanNavigateGround => false;

    public override float MaxVerticalDistanceToWaypoint => 0.5f;
}
