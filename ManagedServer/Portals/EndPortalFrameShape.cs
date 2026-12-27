using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Schemas.Blocks.BlockEnums;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Portals;

/// <summary>
/// <c>EndPortalFrameBlock.getOrCreatePortalShape</c> searched with <c>BlockPattern.find</c>: a ring of
/// twelve filled frames, each facing into the ring, with the corners free.
/// <p/>
/// The pattern is one aisle of five rows of five, and <c>find</c> tries it at every position of the five
/// cube from the clicked frame upwards in every orientation, in <c>Direction.values()</c> order for both
/// forwards and up, and stops at the first match. Only orientations with a vertical forwards lay the ring
/// flat, and the facings then fix it, so the first match is always the one whose front top left is the
/// ring's corner of greatest x and z, three blocks out from the portal's own corner.
/// </summary>
public static class EndPortalFrameShape {
    private static readonly string[] Rows = ["?vvv?", ">???<", ">???<", ">???<", "?^^^?"];

    /// <summary><c>Direction.values()</c>: down, up, north, south, west, east, as unit steps.</summary>
    private static readonly Vec3<int>[] Values = [
        new(0, -1, 0), new(0, 1, 0), new(0, 0, -1), new(0, 0, 1), new(-1, 0, 0), new(1, 0, 0)
    ];

    /// <summary>The match's front top left, or null when the frame is not complete.</summary>
    public static Vec3<int>? Find(World level, Vec3<int> origin) {
        const int dist = 5;
        foreach (Vec3<int> testPos in Minecraft.Portals.PortalShape.BetweenClosed(origin,
                     new Vec3<int>(origin.X + dist - 1, origin.Y + dist - 1, origin.Z + dist - 1))) {
            foreach (Vec3<int> forwards in Values) {
                foreach (Vec3<int> up in Values) {
                    if (up == forwards || up == forwards * -1) {
                        continue;
                    }

                    if (Matches(level, testPos, forwards, up)) {
                        return testPos;
                    }
                }
            }
        }

        return null;
    }

    private static bool Matches(World level, Vec3<int> origin, Vec3<int> forwards, Vec3<int> up) {
        for (int x = 0; x < 5; x++) {
            for (int y = 0; y < 5; y++) {
                if (!Test(Rows[y][x], level, TranslateAndRotate(origin, forwards, up, x, y, 0))) {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// <c>BlockPattern.translateAndRotate</c>: right is forwards cross up, and a row index counts down.
    /// </summary>
    private static Vec3<int> TranslateAndRotate(Vec3<int> origin, Vec3<int> forwards, Vec3<int> up, int right, int down,
        int forward) {
        Vec3<int> rightVector = new(
            forwards.Y * up.Z - forwards.Z * up.Y,
            forwards.Z * up.X - forwards.X * up.Z,
            forwards.X * up.Y - forwards.Y * up.X);
        return new Vec3<int>(
            origin.X + up.X * -down + rightVector.X * right + forwards.X * forward,
            origin.Y + up.Y * -down + rightVector.Y * right + forwards.Y * forward,
            origin.Z + up.Z * -down + rightVector.Z * right + forwards.Z * forward);
    }

    /// <summary>
    /// The pattern's predicates. A cell in a chunk that is not loaded has no state, which only <c>?</c>
    /// accepts, as <c>BlockInWorld</c> leaves its state null without loading the chunk.
    /// </summary>
    private static bool Test(char key, World level, Vec3<int> pos) {
        if (key == '?') {
            return true;
        }

        if (!level.IsInBounds(pos) || !level.IsBlockLoaded(pos)) {
            return false;
        }

        IBlock state = level.GetBlock(pos);
        Direction facing = key switch {
            '^' => Direction.South,
            '>' => Direction.West,
            'v' => Direction.North,
            '<' => Direction.East,
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, null)
        };
        return state is EndPortalFrameBlock { Eye: true } frame && frame.Facing == facing;
    }
}
