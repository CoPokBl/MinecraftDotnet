using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Util;

/// <summary>
/// Vanilla's <c>LandRandomPos</c>: a default position moved up out of whatever solid it landed in, and
/// refused if that is water or costs anything. What a mob that avoids water strolls to.
/// </summary>
public static class LandRandomPos {
    public static Vec3<double>? GetPos(Mob mob, int horizontal, int vertical) {
        return GetPos(mob, horizontal, vertical, p => mob.WalkTargetValue(p));
    }

    public static Vec3<double>? GetPos(Mob mob, int horizontal, int vertical, Func<Vec3<int>, double> weight) {
        if (mob.World is not { } world) {
            return null;
        }

        return RandomPos.GenerateRandomPos(() => {
            Vec3<int> direction = RandomPos.GenerateRandomDirection(mob.Random, horizontal, vertical);
            return GenerateRandomPosTowardDirection(world, mob, direction) is { } pos ? MovePosUpOutOfSolid(mob, pos) : null;
        }, weight);
    }

    public static Vec3<double>? GetPosTowards(Mob mob, int horizontal, int vertical, Vec3<double> towards) {
        return GetPosInDirection(mob, 0.0, horizontal, vertical, towards.X - mob.Position.X, towards.Z - mob.Position.Z);
    }

    public static Vec3<double>? GetPosAway(Mob mob, int horizontal, int vertical, Vec3<double> avoid) {
        return GetPosAway(mob, 0.0, horizontal, vertical, avoid);
    }

    /// <summary>A mob standing exactly on the point to avoid picks a random direction first, two draws.</summary>
    public static Vec3<double>? GetPosAway(Mob mob, double minHorizontal, double maxHorizontal, int vertical, Vec3<double> avoid) {
        double dx = mob.Position.X - avoid.X, dy = mob.Position.Y - avoid.Y, dz = mob.Position.Z - avoid.Z;
        if (Math.Sqrt(dx * dx + dy * dy + dz * dz) == 0.0) {
            dx = mob.Random.NextDouble() - 0.5;
            dz = mob.Random.NextDouble() - 0.5;
        }

        return GetPosInDirection(mob, minHorizontal, maxHorizontal, vertical, dx, dz);
    }

    private static Vec3<double>? GetPosInDirection(Mob mob, double minHorizontal, double maxHorizontal, int vertical,
        double dx, double dz) {
        if (mob.World is not { } world) {
            return null;
        }

        return RandomPos.GenerateRandomPos(mob, () => {
            if (RandomPos.GenerateRandomDirectionWithinRadians(mob.Random, minHorizontal, maxHorizontal, vertical, 0, dx, dz,
                    RandomPos.HalfPiF) is not { } direction) {
                return null;
            }

            return GenerateRandomPosTowardDirection(world, mob, direction) is { } pos ? MovePosUpOutOfSolid(mob, pos) : null;
        });
    }

    /// <summary><c>movePosUpOutOfSolid</c>.</summary>
    public static Vec3<int>? MovePosUpOutOfSolid(Mob mob, Vec3<int> pos) {
        pos = RandomPos.MoveUpOutOfSolid(pos, mob.World!.MaxY - 1, p => GoalUtils.IsSolid(mob, p));
        return !GoalUtils.IsWater(mob, pos) && !GoalUtils.HasMalus(mob, pos) ? pos : null;
    }

    /// <summary><c>LandRandomPos.generateRandomPosTowardDirection</c>: limits and stability, not the malus.</summary>
    public static Vec3<int>? GenerateRandomPosTowardDirection(World world, Mob mob, Vec3<int> direction) {
        Vec3<int> pos = RandomPos.GenerateRandomPosTowardDirection(mob, direction);
        return !GoalUtils.IsOutsideLimits(world, pos) && !GoalUtils.IsNotStable(mob, pos) ? pos : null;
    }
}
