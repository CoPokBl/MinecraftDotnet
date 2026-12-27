using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Schemas.Vec;

namespace SurvivalServer;

/// <summary>
/// Picks the world spawn on a new world: the column nearest the origin whose top block is full ground,
/// so not leaves or water, with two blocks of air above it.
/// </summary>
/// <remarks>
/// <b>Not vanilla's spawn.</b> Vanilla starts from <c>NoiseSpawnFinder.findSpawnPosition</c>, a climate
/// search for a point that is inland and not too high, then walks a spiral from it for a block a player
/// can stand on. Neither is ported, so a seed spawns somewhere other than where vanilla would put it, and
/// often on a beach or in a forest vanilla's climate search would have steered away from. Nothing else
/// reads this: the stronghold rings are laid out around chunk zero, where vanilla centres them on the
/// chunk its spawn search found.
/// </remarks>
public static class SpawnFinder {
    private const int SearchRadiusChunks = 8;

    public static async Task<SpawnPoint> Find(World world, int fallbackY) {
        for (int ring = 0; ring <= SearchRadiusChunks; ring++) {
            foreach (Vec2<int> chunk in Ring(ring)) {
                await world.LoadChunk(chunk);

                foreach ((int x, int z) in ColumnsNearestCentre()) {
                    int blockX = chunk.X * 16 + x, blockZ = chunk.Y * 16 + z;
                    if (StandableTop(world, blockX, blockZ) is { } y) {
                        return new SpawnPoint(blockX, y, blockZ);
                    }
                }
            }
        }

        return new SpawnPoint(0, fallbackY, 0);
    }

    private static int? StandableTop(World world, int x, int z) {
        for (int y = world.MaxY - 1; y > world.MinY; y--) {
            IBlock block = world.GetBlock(new Vec3<int>(x, y, z));
            if (block.Air) {
                continue;
            }

            bool ground = block is { Occludes: true, Liquid: false }
                          && world.GetBlock(new Vec3<int>(x, y + 1, z)).Air
                          && world.GetBlock(new Vec3<int>(x, y + 2, z)).Air;

            return ground ? y + 1 : null;
        }

        return null;
    }

    private static IEnumerable<Vec2<int>> Ring(int radius) {
        if (radius == 0) {
            yield return new Vec2<int>(0, 0);
            yield break;
        }

        for (int i = -radius; i <= radius; i++) {
            yield return new Vec2<int>(i, -radius);
            yield return new Vec2<int>(i, radius);
        }

        for (int i = -radius + 1; i < radius; i++) {
            yield return new Vec2<int>(-radius, i);
            yield return new Vec2<int>(radius, i);
        }
    }

    private static IEnumerable<(int X, int Z)> ColumnsNearestCentre() {
        List<(int X, int Z)> columns = [];
        for (int x = 0; x < 16; x++) {
            for (int z = 0; z < 16; z++) {
                columns.Add((x, z));
            }
        }

        return columns.OrderBy(c => (c.X - 8) * (c.X - 8) + (c.Z - 8) * (c.Z - 8));
    }
}
