using ManagedServer.Entities.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Util;

/// <summary>Vanilla's <c>AirAndWaterRandomPos</c>: anywhere in an arc, out of any solid, costing nothing.</summary>
public static class AirAndWaterRandomPos {
    public static Vec3<double>? GetPos(Mob mob, int horizontal, int vertical, int flyingHeight, double xDir, double zDir,
        double maxXzRadiansDifference) {
        return RandomPos.GenerateRandomPos(mob,
            () => GenerateRandomPos(mob, horizontal, vertical, flyingHeight, xDir, zDir, maxXzRadiansDifference));
    }

    public static Vec3<int>? GenerateRandomPos(Mob mob, int horizontal, int vertical, int flyingHeight, double xDir,
        double zDir, double maxXzRadiansDifference) {
        if (RandomPos.GenerateRandomDirectionWithinRadians(mob.Random, 0.0, horizontal, vertical, flyingHeight, xDir, zDir,
                maxXzRadiansDifference) is not { } direction) {
            return null;
        }

        Vec3<int> pos = RandomPos.GenerateRandomPosTowardDirection(mob, direction);
        if (GoalUtils.IsOutsideLimits(mob.World!, pos)) {
            return null;
        }

        pos = RandomPos.MoveUpOutOfSolid(pos, mob.World!.MaxY - 1, p => GoalUtils.IsSolid(mob, p));
        return GoalUtils.HasMalus(mob, pos) ? null : pos;
    }
}
