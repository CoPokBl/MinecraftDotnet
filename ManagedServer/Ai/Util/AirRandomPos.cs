using ManagedServer.Entities.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Util;

/// <summary>Vanilla's <c>AirRandomPos</c>: <see cref="AirAndWaterRandomPos"/> towards a point, never water.</summary>
public static class AirRandomPos {
    public static Vec3<double>? GetPosTowards(Mob mob, int horizontal, int vertical, int flyingHeight, Vec3<double> towards,
        double maxXzRadiansFromDir) {
        double dx = towards.X - mob.Position.X, dz = towards.Z - mob.Position.Z;
        return RandomPos.GenerateRandomPos(mob, () =>
            AirAndWaterRandomPos.GenerateRandomPos(mob, horizontal, vertical, flyingHeight, dx, dz, maxXzRadiansFromDir) is { } pos
            && !GoalUtils.IsWater(mob, pos)
                ? pos
                : null);
    }
}
