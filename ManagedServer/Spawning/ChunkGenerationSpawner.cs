using ManagedServer.Terrain.Features;
using ManagedServer.Terrain.Features.Values;
using Minecraft.Data.Blocks;
using Minecraft.Data.Entities;
using Minecraft.Physics;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Spawning;

/// <summary>
/// <c>NoiseBasedChunkGenerator.spawnOriginalMobs</c> and <c>NaturalSpawner.spawnMobsForChunkGeneration</c>:
/// the animals a chunk is given once, when it is generated.
/// </summary>
/// <remarks>
/// Pure over its inputs: a level to read, the pack's spawn data, the world seed and the chunk. The
/// spawner's own random is a <see cref="WorldgenRandom"/> over a legacy source seeded with the chunk's
/// decoration seed, and the level random that the spawn rules and every <c>finalizeSpawn</c> draw from is
/// <c>WorldGenRegion</c>'s, the world's <c>worldgen_region_random</c> factory at the chunk's corner. Both
/// are functions of the seed and the chunk, so a chunk spawns the same animals whenever it is spawned.
/// <p/>
/// Entity collisions are never in the way, which is <c>WorldGenRegion</c>'s: its <c>getEntities</c> is
/// empty, so neither <c>noCollision</c> nor <c>isUnobstructed</c> sees another mob. Nor is the world
/// border, which no chunk anyone generates reaches.
/// </remarks>
public static class ChunkGenerationSpawner {
    /// <summary>The name of the level random's factory, <c>WorldGenRegion.WORLDGEN_REGION_RANDOM</c>.</summary>
    public static readonly Identifier RegionRandomName = "minecraft:worldgen_region_random";

    /// <summary>What one chunk spawned, and whether a type with no transcribed finalizer cut it short.</summary>
    public sealed record Outcome(IReadOnlyList<SpawnedMob> Mobs, bool Diverged);

    /// <param name="levelRandom">
    /// The region random: <c>randomState.getOrCreateRandomFactory(WORLDGEN_REGION_RANDOM)</c> at the chunk's
    /// minimum corner, y zero.
    /// </param>
    public static Outcome SpawnOriginalMobs(ISpawnLevel level, VanillaSpawnData data, RandomSource levelRandom,
        long seed, int chunkX, int chunkZ) {

        int xo = chunkX << 4;
        int zo = chunkZ << 4;
        WorldgenRandom random = new(new LegacyRandomSource(0L));
        random.SetDecorationSeed(seed, xo, zo);

        // getValue(attribute, BlockPos) samples at the block's centre: the full resolution attribute goes
        // through the zoom at the floored centre, which is the corner again, and the other reads the cell.
        int sourceY = level.MinY + level.Height - 1;
        BiomeSpawns spawns = data.For(level.DimensionType, level.GetBiome(xo, sourceY, zo));
        float creatureProbability = data.For(level.DimensionType,
            level.GetNoiseBiome(xo >> 2, sourceY >> 2, zo >> 2)).CreatureProbability;

        WeightedList<SpawnerData> mobs = spawns.Spawns.MobsToSpawn(MobCategory.Creature);
        List<SpawnedMob> spawned = [];
        if (mobs.TotalWeight == 0) {
            return new Outcome(spawned, false);
        }

        MobFinalizers.Context context = new(level, data, levelRandom);

        while (random.NextFloat() < creatureProbability) {
            SpawnerData spawnerData = mobs.GetRandomOrThrow(random);
            IEntityType type = spawnerData.Type;
            int count = spawnerData.Count.Sample(random);
            MobFinalizers.GroupData? groupData = null;
            int x = xo + random.NextInt(16);
            int z = zo + random.NextInt(16);
            int startX = x;
            int startZ = z;

            for (int i = 0; i < count; i++) {
                bool success = false;

                for (int attempts = 0; !success && attempts < 4; attempts++) {
                    Vec3<int> pos = GetTopNonCollidingPos(level, type, x, z);
                    if (SpawnRules.IsSpawnPositionOk(level, type, pos)) {
                        float width = (float)type.Width;
                        double fx = Clamp(x, (double)xo + width, xo + 16.0 - width);
                        double fz = Clamp(z, (double)zo + width, zo + 16.0 - width);
                        Vec3<int> containing = new((int)Math.Floor(fx), pos.Y, (int)Math.Floor(fz));
                        if (!NoBlockCollision(level, SpawnBox(type, fx, pos.Y, fz))
                            || !SpawnRules.CheckSpawnRules(level, type, EntitySpawnReason.ChunkGeneration, containing, levelRandom)) {
                            continue;
                        }

                        SpawnedMob mob = new() {
                            Type = type,
                            Position = new Vec3<double>(fx, pos.Y, fz),
                            Yaw = random.NextFloat() * 360.0f
                        };

                        if (SpawnRules.CheckMobSpawnRules(level, type, containing) && CheckSpawnObstruction(level, type, fx, pos.Y, fz)) {
                            MobFinalizers.Result result = MobFinalizers.Finalize(context, mob, groupData);
                            spawned.Add(mob);
                            if (result.Diverged) {
                                return new Outcome(spawned, true);
                            }

                            groupData = result.Group;
                            success = true;
                        }
                    }

                    x += random.NextInt(5) - random.NextInt(5);

                    for (z += random.NextInt(5) - random.NextInt(5);
                         x < xo || x >= xo + 16 || z < zo || z >= zo + 16;
                         z = startZ + random.NextInt(5) - random.NextInt(5)) {
                        x = startX + random.NextInt(5) - random.NextInt(5);
                    }
                }
            }
        }

        return new Outcome(spawned, false);
    }

    /// <summary><c>Mth.clamp(double, double, double)</c>, which tests the minimum first.</summary>
    private static double Clamp(double value, double min, double max) {
        return value < min ? min : Math.Min(value, max);
    }

    /// <summary><c>NaturalSpawner.getTopNonCollidingPos</c>.</summary>
    public static Vec3<int> GetTopNonCollidingPos(ISpawnLevel level, IEntityType type, int x, int z) {
        int y = level.GetHeight(SpawnRules.For(type).Heightmap, x, z);
        if (level.HasCeiling) {
            do {
                y--;
            } while (!Air(level, x, y, z));

            do {
                y--;
            } while (Air(level, x, y, z) && y > level.MinY);
        }

        return SpawnRules.AdjustSpawnPosition(level, type, new Vec3<int>(x, y, z));
    }

    private static bool Air(ISpawnLevel level, int x, int y, int z) {
        return level.Registry.Blocks.GetByStateId(level.GetState(x, y, z)).Air;
    }

    /// <summary>
    /// <c>EntityType.getSpawnAABB</c>, with the half width worked out in float as vanilla does. The spawn
    /// dimension scale is one for every creature.
    /// </summary>
    private static Box SpawnBox(IEntityType type, double x, double y, double z) {
        float halfWidth = (float)type.Width / 2.0f;
        float height = (float)type.Height;
        return new Box(x - halfWidth, y, z - halfWidth, x + halfWidth, y + height, z + halfWidth);
    }

    /// <summary>
    /// <c>Mob.checkSpawnObstruction</c>: no liquid anywhere in the blocks the bounding box touches, its
    /// maximum corner included. A strider overrides it to ask only about other entities, of which there
    /// are none here.
    /// </summary>
    private static bool CheckSpawnObstruction(ISpawnLevel level, IEntityType type, double x, double y, double z) {
        if (type.Identifier == Minecraft.Data.Generated.EntityType.Strider.Identifier) {
            return true;
        }

        Box box = SpawnBox(type, x, y, z);
        int minY = Math.Max(level.MinY, (int)Math.Floor(box.MinY));
        int maxY = Math.Min(level.MinY + level.Height - 1, (int)Math.Floor(box.MaxY));
        for (int bx = (int)Math.Floor(box.MinX); bx <= (int)Math.Floor(box.MaxX); bx++) {
            for (int by = minY; by <= maxY; by++) {
                for (int bz = (int)Math.Floor(box.MinZ); bz <= (int)Math.Floor(box.MaxZ); bz++) {
                    if (level.Registry.Blocks.GetByStateId(level.GetState(bx, by, bz)).Fluid is not null) {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private const double Epsilon = 1.0E-7;

    /// <summary>
    /// <c>CollisionGetter.noCollision</c> with no entity, over blocks alone: every block the box touches,
    /// and a one block shell around it from which only a shape leaving its own cube (a fence, a wall) can
    /// reach in. Touching is not overlapping.
    /// </summary>
    internal static bool NoBlockCollision(ISpawnLevel level, Box query) {
        MinecraftRegistry registry = level.Registry;
        int x0 = (int)Math.Floor(query.MinX - Epsilon), x1 = (int)Math.Floor(query.MaxX + Epsilon);
        int y0 = (int)Math.Floor(query.MinY - Epsilon), y1 = (int)Math.Floor(query.MaxY + Epsilon);
        int z0 = (int)Math.Floor(query.MinZ - Epsilon), z1 = (int)Math.Floor(query.MaxZ + Epsilon);

        for (int x = x0 - 1; x <= x1 + 1; x++) {
            for (int y = y0 - 1; y <= y1 + 1; y++) {
                for (int z = z0 - 1; z <= z1 + 1; z++) {
                    int outside = (x < x0 || x > x1 ? 1 : 0) + (y < y0 || y > y1 ? 1 : 0) + (z < z0 || z > z1 ? 1 : 0);
                    if (outside > 1) {
                        continue;
                    }

                    if (y < level.MinY || y >= level.MinY + level.Height) {
                        continue;
                    }

                    BlockPhysicsData.Entry entry = BlockPhysicsData.Get(registry, level.GetState(x, y, z));
                    if (entry.Collision.Length == 0 || (outside == 1 && !entry.LargeCollisionShape)) {
                        continue;
                    }

                    Vec3<double> offset = entry.Offsets?.ShapeOffset(new Vec3<int>(x, y, z)) ?? Vec3<double>.Zero;
                    foreach (Box local in entry.Collision) {
                        if (query.Intersects(local.Translate(x + offset.X, y + offset.Y, z + offset.Z))) {
                            return false;
                        }
                    }
                }
            }
        }

        return true;
    }
}
