using ManagedServer.Entities.Types;
using ManagedServer.Pathfinding;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Fluids;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Util;

/// <summary>Vanilla's <c>GoalUtils</c>, the tests the random position pickers share.</summary>
public static class GoalUtils {
    /// <summary><c>isOutsideLimits</c>: outside the build height.</summary>
    public static bool IsOutsideLimits(World world, Vec3<int> pos) {
        return pos.Y < world.MinY || pos.Y >= world.MaxY;
    }

    /// <summary><c>isNotStable</c>: the navigation would not leave the mob there.</summary>
    public static bool IsNotStable(Mob mob, Vec3<int> pos) {
        return !mob.Navigation.IsStableDestination(pos);
    }

    /// <summary>
    /// <c>hasMalus</c>: anything but a zero cost, through the static walk classification whatever the
    /// mob's own evaluator is.
    /// </summary>
    public static bool HasMalus(Mob mob, Vec3<int> pos) {
        PathfindingContext context = new(mob.World!, mob);
        return mob.GetPathfindingMalus(WalkNodeEvaluator.GetPathTypeStatic(context, pos.X, pos.Y, pos.Z)) != 0.0f;
    }

    /// <summary><c>isWater</c>: the fluid in the block is water.</summary>
    public static bool IsWater(Mob mob, Vec3<int> pos) {
        return EntityPhysics.FluidAt(mob.World!, pos) == FluidKind.Water;
    }

    /// <summary><c>isSolid</c>: <c>BlockState.isSolid</c>.</summary>
    public static bool IsSolid(Mob mob, Vec3<int> pos) {
        return mob.World!.GetBlockOr(pos, Block.Air).Solid;
    }

    /// <summary><c>hasGroundPathNavigation</c>.</summary>
    public static bool HasGroundPathNavigation(Mob mob) {
        return mob.Navigation.CanNavigateGround;
    }
}
