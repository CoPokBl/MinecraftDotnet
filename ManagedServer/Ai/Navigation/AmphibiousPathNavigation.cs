using ManagedServer.Entities.Types;
using ManagedServer.Pathfinding;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Navigation;

/// <summary>
/// A navigation for something equally at home walking and swimming, vanilla's
/// <c>AmphibiousPathNavigation</c>: <see cref="AmphibiousNodeEvaluator"/>, searching from anywhere, and
/// cutting straight to the next node only while in a liquid.
/// </summary>
public class AmphibiousPathNavigation(Mob mob, World world) : PathNavigation(mob, world) {
    /// <summary>Whether the evaluator charges for deep water. False here; the turtle's navigation sets it.</summary>
    protected virtual bool PrefersShallowSwimming => false;

    protected override PathFinder CreatePathFinder(int maxVisitedNodes) {
        NodeEvaluator = new AmphibiousNodeEvaluator(PrefersShallowSwimming);
        return new PathFinder(NodeEvaluator, maxVisitedNodes);
    }

    protected override bool CanUpdatePath() {
        return true;
    }

    protected override Vec3<double> GetTempMobPos() {
        return new Vec3<double>(Mob.Position.X, Mob.Position.Y + Mob.BbHeight * 0.5, Mob.Position.Z);
    }

    protected override double GroundY(Vec3<double> target) {
        return target.Y;
    }

    protected override bool CanMoveDirectly(Vec3<double> from, Vec3<double> to) {
        return Mob.IsInLiquid && IsClearForMovementBetween(Mob, from, to, false);
    }

    /// <summary>Anything but air below.</summary>
    public override bool IsStableDestination(Vec3<int> pos) {
        return !World.GetBlockOr(new Vec3<int>(pos.X, pos.Y - 1, pos.Z), Block.Air).Air;
    }

    public override bool CanFloat {
        get => base.CanFloat;
        set { }
    }

    public override bool CanNavigateGround => true;
}
