using ManagedServer.Entities.Types;
using ManagedServer.Pathfinding;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Util;

/// <summary>
/// Where a wandering mob decides to go, vanilla's <c>RandomPos</c> and <c>DefaultRandomPos</c>.
/// </summary>
public static class RandomPos {
    /// <summary>How many candidates a choice draws from, <c>RandomPos.generateRandomPos</c>.</summary>
    private const int Attempts = 10;

    /// <summary>
    /// <c>RandomPos.generateRandomDirection</c>: a uniform offset in a box, exactly as upstream. Note
    /// the range is inclusive on both sides, hence the <c>2 * radius + 1</c>, and the three draws
    /// happen in x, y, z order, which is what makes a seeded mob wander the same way vanilla's does.
    /// </summary>
    public static Vec3<int> GenerateRandomDirection(RandomSource random, int horizontal, int vertical) {
        int x = random.NextInt(2 * horizontal + 1) - horizontal;
        int y = random.NextInt(2 * vertical + 1) - vertical;
        int z = random.NextInt(2 * horizontal + 1) - horizontal;
        return new Vec3<int>(x, y, z);
    }

    /// <summary>
    /// Somewhere to stroll to, <c>DefaultRandomPos.getPos</c>.
    /// <p/>
    /// Ten candidates are drawn and the best scoring one by <see cref="Mob.WalkTargetValue"/> wins, so
    /// this is a preference rather than a filter. The draw always happens ten times whatever the answers
    /// are, which matters for anything replaying a seeded random.
    /// <p/>
    /// A candidate is rejected outright when it is outside the world, is not somewhere a mob could be
    /// left standing, or <b>costs anything at all</b>. That last test is
    /// <c>getPathfindingMalus(...) != 0</c>, not <c>&lt; 0</c>: water costs 8 and is refused as a
    /// destination even though a mob will happily path through it on the way to somewhere else.
    /// <p/>
    /// <c>PathfinderMob</c>'s home restriction is not modelled, so <c>GoalUtils.mobRestricted</c> is
    /// always false and no candidate is pulled towards a home.
    /// </summary>
    public static Vec3<double>? GetPos(Mob mob, int horizontal, int vertical) {
        if (mob.World is not { } world) {
            return null;
        }

        return GenerateRandomPos(mob, () => {
            Vec3<int> direction = GenerateRandomDirection(mob.Random, horizontal, vertical);
            return DefaultTowardDirection(world, mob, direction);
        });
    }

    /// <summary><c>DefaultRandomPos.getPosTowards</c>.</summary>
    public static Vec3<double>? GetPosTowards(Mob mob, int horizontal, int vertical, Vec3<double> towards,
        double maxXzRadiansFromDir) {
        if (mob.World is not { } world) {
            return null;
        }

        double dx = towards.X - mob.Position.X, dz = towards.Z - mob.Position.Z;
        return GenerateRandomPos(mob, () =>
            GenerateRandomDirectionWithinRadians(mob.Random, 0.0, horizontal, vertical, 0, dx, dz, maxXzRadiansFromDir)
                is { } direction
                ? DefaultTowardDirection(world, mob, direction)
                : null);
    }

    /// <summary><c>DefaultRandomPos.getPosAway</c>: within a quarter turn either side of directly away.</summary>
    public static Vec3<double>? GetPosAway(Mob mob, int horizontal, int vertical, Vec3<double> avoid) {
        if (mob.World is not { } world) {
            return null;
        }

        double dx = mob.Position.X - avoid.X, dz = mob.Position.Z - avoid.Z;
        return GenerateRandomPos(mob, () =>
            GenerateRandomDirectionWithinRadians(mob.Random, 0.0, horizontal, vertical, 0, dx, dz, HalfPiF)
                is { } direction
                ? DefaultTowardDirection(world, mob, direction)
                : null);
    }

    /// <summary><c>(float)(Math.PI / 2)</c>, widened where it is passed as a double.</summary>
    public const double HalfPiF = (float)(Math.PI / 2);

    /// <summary><c>Mth.SQRT_OF_TWO</c>, a float.</summary>
    private const float SqrtOfTwo = 1.4142135f;

    /// <summary><c>DefaultRandomPos.generateRandomPosTowardDirection</c>.</summary>
    private static Vec3<int>? DefaultTowardDirection(World world, Mob mob, Vec3<int> direction) {
        Vec3<int> pos = GenerateRandomPosTowardDirection(mob, direction);
        return !GoalUtils.IsOutsideLimits(world, pos) && !GoalUtils.IsNotStable(mob, pos) && !GoalUtils.HasMalus(mob, pos)
            ? pos
            : null;
    }

    /// <summary>
    /// <c>RandomPos.generateRandomPos(mob, supplier)</c>: ten draws, the highest walk target value kept,
    /// the first on a tie. A null draw still counts as one of the ten.
    /// </summary>
    public static Vec3<double>? GenerateRandomPos(Mob mob, Func<Vec3<int>?> supplier) {
        return GenerateRandomPos(supplier, p => mob.WalkTargetValue(p));
    }

    public static Vec3<double>? GenerateRandomPos(Func<Vec3<int>?> supplier, Func<Vec3<int>, double> weight) {
        double bestWeight = double.NegativeInfinity;
        Vec3<int>? best = null;

        for (int i = 0; i < Attempts; i++) {
            if (supplier() is not { } pos) {
                continue;
            }

            double value = weight(pos);
            if (value > bestWeight) {
                bestWeight = value;
                best = pos;
            }
        }

        // Vec3.atBottomCenterOf: the middle of the block's floor.
        return best is { } chosen ? new Vec3<double>(chosen.X + 0.5, chosen.Y, chosen.Z + 0.5) : null;
    }

    /// <summary>
    /// <c>RandomPos.generateRandomPosTowardDirection</c> without a home: the offset from the mob's
    /// position, floored.
    /// </summary>
    public static Vec3<int> GenerateRandomPosTowardDirection(Mob mob, Vec3<int> direction) {
        return new Vec3<int>(
            Mth.Floor(direction.X + mob.Position.X),
            Mth.Floor(direction.Y + mob.Position.Y),
            Mth.Floor(direction.Z + mob.Position.Z));
    }

    /// <summary>
    /// <c>RandomPos.generateRandomDirectionWithinRadians</c>: a direction within an arc of the given one,
    /// at a square rooted lerp of the two distances times the float root two, refused when either axis
    /// lands past the maximum. The y draw happens only for an accepted direction.
    /// </summary>
    public static Vec3<int>? GenerateRandomDirectionWithinRadians(RandomSource random, double minHorizontalDist,
        double maxHorizontalDist, int verticalDist, int flyingHeight, double xDir, double zDir, double maxXzRadiansFromDir) {
        double yRadiansCenter = Mth.Atan2(zDir, xDir) - (float)(Math.PI / 2);
        double yRadians = yRadiansCenter + (2.0f * random.NextFloat() - 1.0f) * maxXzRadiansFromDir;
        double dist = Mth.Lerp(Math.Sqrt(random.NextDouble()), minHorizontalDist, maxHorizontalDist) * SqrtOfTwo;
        double xt = -dist * Math.Sin(yRadians);
        double zt = dist * Math.Cos(yRadians);
        if (Math.Abs(xt) > maxHorizontalDist || Math.Abs(zt) > maxHorizontalDist) {
            return null;
        }

        int yt = random.NextInt(2 * verticalDist + 1) - verticalDist + flyingHeight;
        return new Vec3<int>(Mth.Floor(xt), yt, Mth.Floor(zt));
    }

    /// <summary><c>RandomPos.moveUpOutOfSolid</c>: the first block up the column the test refuses.</summary>
    public static Vec3<int> MoveUpOutOfSolid(Vec3<int> pos, int maxY, Func<Vec3<int>, bool> solid) {
        if (!solid(pos)) {
            return pos;
        }

        Vec3<int> up = new(pos.X, pos.Y + 1, pos.Z);
        while (up.Y <= maxY && solid(up)) {
            up = new Vec3<int>(up.X, up.Y + 1, up.Z);
        }

        return up;
    }

    /// <summary>
    /// <c>RandomPos.moveUpToAboveSolid</c>: out of the solid, then up to <paramref name="aboveSolidAmount"/>
    /// more, stopping under the next solid.
    /// </summary>
    public static Vec3<int> MoveUpToAboveSolid(Vec3<int> pos, int aboveSolidAmount, int maxY, Func<Vec3<int>, bool> solid) {
        if (aboveSolidAmount < 0) {
            throw new ArgumentOutOfRangeException(nameof(aboveSolidAmount));
        }

        if (!solid(pos)) {
            return pos;
        }

        int x = pos.X, y = pos.Y + 1, z = pos.Z;
        while (y <= maxY && solid(new Vec3<int>(x, y, z))) {
            y++;
        }

        int firstNonSolidY = y;
        while (y <= maxY && y - firstNonSolidY < aboveSolidAmount) {
            y++;
            if (solid(new Vec3<int>(x, y, z))) {
                y--;
                break;
            }
        }

        return new Vec3<int>(x, y, z);
    }

    /// <summary>
    /// <c>BehaviorUtils.getRandomSwimmablePos</c>: a default position, redrawn up to ten more times while
    /// the block there is not pathfindable for a swimmer.
    /// </summary>
    public static Vec3<double>? GetRandomSwimmablePos(Mob mob, int horizontal, int vertical) {
        if (mob.World is not { } world) {
            return null;
        }

        Vec3<double>? target = GetPos(mob, horizontal, vertical);
        int count = 0;
        while (target is { } t && !world.GetBlockOr(t.ToBlockPos(), Block.Air).PathfindableWater && count++ < 10) {
            target = GetPos(mob, horizontal, vertical);
        }

        return target;
    }
}
