using ManagedServer.Entities.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Util;

/// <summary>
/// Vanilla's <c>HoverRandomPos</c>: a stable land position in an arc, lifted a random height between the
/// two limits above whatever solid it is in.
/// </summary>
public static class HoverRandomPos {
    public static Vec3<double>? GetPos(Mob mob, int horizontal, int vertical, double xDir, double zDir,
        float maxXzRadiansDifference, int hoverMaxHeight, int hoverMinHeight) {
        if (mob.World is not { } world) {
            return null;
        }

        return RandomPos.GenerateRandomPos(mob, () => {
            if (RandomPos.GenerateRandomDirectionWithinRadians(mob.Random, 0.0, horizontal, vertical, 0, xDir, zDir,
                    maxXzRadiansDifference) is not { } direction) {
                return null;
            }

            if (LandRandomPos.GenerateRandomPosTowardDirection(world, mob, direction) is not { } pos) {
                return null;
            }

            pos = RandomPos.MoveUpToAboveSolid(pos, mob.Random.NextInt(hoverMaxHeight - hoverMinHeight + 1) + hoverMinHeight,
                world.MaxY - 1, p => GoalUtils.IsSolid(mob, p));
            return !GoalUtils.IsWater(mob, pos) && !GoalUtils.HasMalus(mob, pos) ? pos : null;
        });
    }
}
