using ManagedServer.Terrain.Features.Values;
using Minecraft.Data.Entities;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Spawning;

/// <summary>
/// <c>NaturalSpawner</c>'s ongoing half: the mobs a ticking chunk near a player is given, category by
/// category, against the caps the level's current mobs leave.
/// </summary>
/// <remarks>
/// Pure over an <see cref="INaturalSpawnLevel"/>: what it decides comes back as <see cref="SpawnedMob"/>s
/// through the callback, which is where something puts them into the world, and the level has to see a
/// mob the moment it is handed over, since the next one in the cluster is obstructed by it.
/// <p/>
/// Every draw is the level random's, in vanilla's order, except what a mob's <c>finalizeSpawn</c> takes
/// from its own random, which <c>newMobRandom</c> supplies once the mob has passed every check.
/// </remarks>
public static class NaturalSpawner {
    /// <summary><c>NaturalSpawner.MAGIC_NUMBER</c>: the 17 by 17 chunks a player's caps are spread over.</summary>
    public const int MagicNumber = 289;

    /// <summary><c>NaturalSpawner.SPAWN_DISTANCE_CHUNK</c>.</summary>
    public const int SpawnDistanceChunk = 8;

    /// <summary><c>INSCRIBED_SQUARE_SPAWN_DISTANCE_CHUNK</c>, <c>Mth.floor(8.0F / Mth.SQRT_OF_TWO)</c>.</summary>
    public const int InscribedSquareSpawnDistanceChunk = 5;

    /// <summary>Everything a spawn needs that is not the level: the pack's tables and the mob's own random.</summary>
    public sealed record Context(INaturalSpawnLevel Level, VanillaSpawnData Data, Func<RandomSource> NewMobRandom) {
        /// <summary>The random of a mob another's <c>finalizeSpawn</c> builds, a jockey or a rider.</summary>
        public Func<RandomSource>? NewCompanionRandom { get; init; }
    }

    /// <summary><c>NaturalSpawner.SpawnPredicate</c>, the spawn state's potential test.</summary>
    public delegate bool SpawnPredicate(IEntityType type, Vec3<int> pos);

    /// <summary><c>NaturalSpawner.AfterSpawnCallback</c>, with the chunk the spawn was for.</summary>
    public delegate void AfterSpawnCallback(SpawnedMob mob, int chunkX, int chunkZ);

    /// <summary>
    /// <c>getFilteredSpawningCategories</c>: each category in order, kept when enemies or friendliness
    /// allows it, when this is a persistent tick or the category is not persistent, and when the global
    /// cap has room.
    /// </summary>
    public static List<MobCategory> FilteredSpawningCategories(SpawnState state, bool spawnEnemies, bool spawnPersistent) {
        List<MobCategory> categories = new(MobCategories.Spawning.Length);
        foreach (MobCategory category in MobCategories.Spawning) {
            if ((spawnEnemies || category.IsFriendly()) && (spawnPersistent || !category.IsPersistent())
                && state.CanSpawnForCategoryGlobal(category)) {
                categories.Add(category);
            }
        }

        return categories;
    }

    /// <summary><c>spawnForChunk</c>.</summary>
    public static void SpawnForChunk(Context context, int chunkX, int chunkZ, SpawnState state,
        IReadOnlyList<MobCategory> categories, Action<SpawnedMob> spawn) {

        foreach (MobCategory category in categories) {
            if (state.CanSpawnForCategoryLocal(category, chunkX, chunkZ)) {
                SpawnCategoryForChunk(context, category, chunkX, chunkZ, state.CanSpawn, (mob, _, _) => {
                    spawn(mob);
                    state.AfterSpawn(mob);
                });
            }
        }
    }

    /// <summary><c>spawnCategoryForChunk</c>: a start at a random column and height, never the bottom block.</summary>
    public static void SpawnCategoryForChunk(Context context, MobCategory category, int chunkX, int chunkZ,
        SpawnPredicate extraTest, AfterSpawnCallback callback) {

        Vec3<int> start = RandomPosWithin(context.Level, chunkX, chunkZ);
        if (start.Y >= context.Level.MinY + 1) {
            SpawnCategoryForPosition(context, category, chunkX, chunkZ, start, extraTest, callback);
        }
    }

    /// <summary>
    /// <c>getRandomPosWithin</c>: a column of the chunk, and a height from the bottom of the world to one
    /// above the top non-air block, through the unguarded <c>randomBetweenInclusive</c>.
    /// </summary>
    public static Vec3<int> RandomPosWithin(INaturalSpawnLevel level, int chunkX, int chunkZ) {
        RandomSource random = level.Random;
        int x = (chunkX << 4) + random.NextInt(16);
        int z = (chunkZ << 4) + random.NextInt(16);
        // ChunkAccess.getHeight is the top block, one below what the level's is, so the + 1 vanilla adds
        // to it lands on the level's.
        int topEmptyY = level.GetHeight(HeightmapType.WorldSurface, x, z);
        int y = random.NextIntBetweenInclusive(level.MinY, topEmptyY);
        return new Vec3<int>(x, y, z);
    }

    /// <summary>
    /// <c>spawnCategoryForPosition</c>: three groups from one start, each wandering up to four steps
    /// (then the spawner entry's count) of up to five blocks, keeping the start's height.
    /// </summary>
    /// <remarks>
    /// A failed step does not end its group: the step is spent and the wander continues from where it
    /// got to. The first step that passes the distance tests picks the group's entry, and a position
    /// with nothing to spawn ends the group there. The cluster ends when the mob's
    /// <c>getMaxSpawnClusterSize</c> is reached, counted over all three groups.
    /// </remarks>
    public static void SpawnCategoryForPosition(Context context, MobCategory category, int chunkX, int chunkZ,
        Vec3<int> start, SpawnPredicate extraTest, AfterSpawnCallback callback) {

        INaturalSpawnLevel level = context.Level;
        RandomSource random = level.Random;
        int yStart = start.Y;
        if (Block(level, start.X, start.Y, start.Z).RedstoneConductor) {
            return;
        }

        int clusterSize = 0;
        for (int groupCount = 0; groupCount < 3; groupCount++) {
            int x = start.X;
            int z = start.Z;
            SpawnerData? currentSpawnData = null;
            MobFinalizers.GroupData? groupData = null;
            int max = (int)Math.Ceiling(random.NextFloat() * 4.0f);
            int groupSize = 0;

            for (int ll = 0; ll < max; ll++) {
                x += random.NextInt(6) - random.NextInt(6);
                z += random.NextInt(6) - random.NextInt(6);
                Vec3<int> pos = new(x, yStart, z);
                double xx = x + 0.5;
                double zz = z + 0.5;
                SpawnPlayer? nearestPlayer = level.NearestPlayer(xx, yStart, zz, -1.0);
                if (nearestPlayer is not { } player) {
                    continue;
                }

                double distSqr = DistanceSqr(player.Position, xx, yStart, zz);
                if (!IsRightDistanceToPlayerAndSpawnPoint(level, chunkX, chunkZ, pos, distSqr)) {
                    continue;
                }

                if (currentSpawnData == null) {
                    SpawnerData? next = RandomSpawnMobAt(context, category, random, pos);
                    if (next == null) {
                        break;
                    }

                    currentSpawnData = next;
                    max = currentSpawnData.Count.Sample(random);
                }

                if (!IsValidSpawnPositionForType(context, category, currentSpawnData, pos, distSqr)
                    || !extraTest(currentSpawnData.Type, pos)) {
                    continue;
                }

                IEntityType type = currentSpawnData.Type;
                Vec3<double> position = new(xx, yStart, zz);
                float yaw = random.NextFloat() * 360.0f;
                if (!IsValidPositionForMob(level, type, position, distSqr)) {
                    continue;
                }

                SpawnedMob mob = new() { Type = type, Position = position, Yaw = yaw };
                MobFinalizers.Context finalizing = new(level, context.Data, random) {
                    MobRandom = context.NewMobRandom(),
                    Reason = EntitySpawnReason.Natural,
                    Difficulty = level.CurrentDifficultyAt(BlockX(position), yStart, BlockZ(position)),
                    NewMobRandom = context.NewCompanionRandom ?? context.NewMobRandom
                };
                MobFinalizers.Result result = MobFinalizers.Finalize(finalizing, mob, groupData);
                groupData = result.Group;
                clusterSize++;
                groupSize++;
                callback(mob, chunkX, chunkZ);
                if (clusterSize >= MobSpawnChecks.MaxSpawnClusterSize(type)) {
                    return;
                }

                if (MobSpawnChecks.IsMaxGroupSizeReached(mob, groupSize)) {
                    break;
                }
            }
        }
    }

    /// <summary>
    /// The order vanilla puts a spawn's entities into the level: what a <c>finalizeSpawn</c> adds as it goes
    /// (a jockey's chicken, a husk's camel and its second rider), then the mob, then whatever rides it.
    /// </summary>
    public static List<SpawnedMob> AddOrder(SpawnedMob mob) {
        List<SpawnedMob> order = [];
        AddCreated(mob, order);
        order.Add(mob);
        AddPassengers(mob, mob, order);
        return order;
    }

    private static void AddCreated(SpawnedMob owner, List<SpawnedMob> order) {
        foreach (SpawnedMob companion in owner.Companions) {
            AddCreated(companion, order);
            if (!ReferenceEquals(companion.Riding, owner)) {
                order.Add(companion);
            }
        }
    }

    /// <summary><c>getIndirectPassengers</c>: each rider, then what rides it.</summary>
    private static void AddPassengers(SpawnedMob owner, SpawnedMob vehicle, List<SpawnedMob> order) {
        foreach (SpawnedMob companion in owner.Companions) {
            if (ReferenceEquals(companion.Riding, vehicle)) {
                order.Add(companion);
                AddPassengers(companion, companion, order);
            }
        }
    }

    private static double DistanceSqr(Vec3<double> from, double x, double y, double z) {
        double dx = from.X - x, dy = from.Y - y, dz = from.Z - z;
        return dx * dx + dy * dy + dz * dz;
    }

    private static int BlockX(Vec3<double> position) => (int)Math.Floor(position.X);

    private static int BlockZ(Vec3<double> position) => (int)Math.Floor(position.Z);

    /// <summary>
    /// <c>isRightDistanceToPlayerAndSpawnPoint</c>: more than 24 blocks from the nearest player and from
    /// the world spawn, in this chunk or one whose entities tick.
    /// </summary>
    private static bool IsRightDistanceToPlayerAndSpawnPoint(INaturalSpawnLevel level, int chunkX, int chunkZ,
        Vec3<int> pos, double distSqr) {

        if (distSqr <= 576.0) {
            return false;
        }

        // BlockPos.closerToCenterThan measures from the block's centre to the point, whose y is not centred.
        if (level.RespawnPosition is { } spawn) {
            double dx = spawn.X + 0.5 - (pos.X + 0.5);
            double dy = spawn.Y + 0.5 - pos.Y;
            double dz = spawn.Z + 0.5 - (pos.Z + 0.5);
            if (dx * dx + dy * dy + dz * dz < 24.0 * 24.0) {
                return false;
            }
        }

        int posChunkX = pos.X >> 4;
        int posChunkZ = pos.Z >> 4;
        return posChunkX == chunkX && posChunkZ == chunkZ || level.CanSpawnEntitiesInChunk(posChunkX, posChunkZ);
    }

    /// <summary><c>isValidSpawnPostitionForType</c>, the typo vanilla's.</summary>
    private static bool IsValidSpawnPositionForType(Context context, MobCategory category, SpawnerData spawnerData,
        Vec3<int> pos, double distSqr) {

        INaturalSpawnLevel level = context.Level;
        IEntityType type = spawnerData.Type;
        MobCategory typeCategory = type.Category();
        if (typeCategory == MobCategory.Misc) {
            return false;
        }

        int despawn = typeCategory.DespawnDistance();
        if (!type.CanSpawnFarFromPlayer() && distSqr > despawn * despawn) {
            return false;
        }

        if (!type.CanSummon() || !MobsAt(context, category, pos).Values.Contains(spawnerData)) {
            return false;
        }

        if (!SpawnRules.IsSpawnPositionOk(level, type, pos)) {
            return false;
        }

        if (!SpawnRules.CheckSpawnRules(level, type, EntitySpawnReason.Natural, pos, level.Random)) {
            return false;
        }

        return NoCollision(level, SpawnBox(type, pos.X + 0.5, pos.Y, pos.Z + 0.5));
    }

    /// <summary>
    /// <c>isValidPositionForMob</c>: a mob that would despawn at this distance is refused, then the mob's
    /// own spawn rule and obstruction test.
    /// </summary>
    private static bool IsValidPositionForMob(INaturalSpawnLevel level, IEntityType type, Vec3<double> position, double distSqr) {
        int despawn = type.Category().DespawnDistance();
        if (distSqr > despawn * despawn && MobSpawnChecks.RemoveWhenFarAway(DespawnSubject.Fresh(type), distSqr)) {
            return false;
        }

        Vec3<int> blockPos = new(BlockX(position), (int)Math.Floor(position.Y), BlockZ(position));
        return SpawnRules.CheckMobSpawnRules(level, type, blockPos)
               && MobSpawnChecks.CheckSpawnObstruction(level, type, EntityBox(type, position), blockPos);
    }

    /// <summary>
    /// <c>getRandomSpawnMobAt</c>: a water ambient position in a biome that reduces them is skipped
    /// 98% of the time before the list is drawn from; an empty list takes no draw.
    /// </summary>
    private static SpawnerData? RandomSpawnMobAt(Context context, MobCategory category, RandomSource random, Vec3<int> pos) {
        INaturalSpawnLevel level = context.Level;
        Identifier biome = level.GetBiome(pos.X, pos.Y, pos.Z);
        if (category == MobCategory.WaterAmbient && level.BiomeIn(ReducedWaterAmbientSpawns, biome) && random.NextFloat() < 0.98f) {
            return null;
        }

        WeightedList<SpawnerData> mobs = MobsAt(context, category, pos);
        return mobs.TotalWeight == 0 ? null : mobs.GetRandomOrThrow(random);
    }

    private static readonly Identifier ReducedWaterAmbientSpawns = "minecraft:reduce_water_ambient_spawns";

    /// <summary>
    /// <c>mobsAt</c>: the nether fortress's fixed list on nether bricks inside a fortress, else
    /// <c>ChunkGenerator.getMobsAt</c>: the first structure here whose override for the category covers
    /// the position, by its pieces or its whole box, and otherwise the biome's list.
    /// </summary>
    /// <remarks>
    /// Vanilla walks the chunk's structure references out of a <c>HashMap</c> keyed by the structure
    /// object, whose order is its identity hash. Two structures that both override the same category at
    /// one position would make that order matter; no vanilla pair does, so the starts are walked in the
    /// order the level gives them.
    /// </remarks>
    public static WeightedList<SpawnerData> MobsAt(Context context, MobCategory category, Vec3<int> pos) {
        INaturalSpawnLevel level = context.Level;
        VanillaSpawnData data = context.Data;
        if (IsInNetherFortressBounds(context, category, pos)) {
            return data.FortressEnemies;
        }

        IReadOnlyList<SpawnStructureStart> starts = level.StructureStartsAt(pos.X, pos.Z);
        if (starts.Count > 0) {
            foreach (IGrouping<Identifier, SpawnStructureStart> structure in starts.GroupBy(s => s.Structure)) {
                if (data.SpawnOverride(structure.Key, category) is not { } spawnOverride) {
                    continue;
                }

                foreach (SpawnStructureStart start in structure) {
                    bool inside = spawnOverride.ByPiece
                        ? start.Pieces.Any(piece => piece.IsInside(pos.X, pos.Y, pos.Z))
                        : start.Box.IsInside(pos.X, pos.Y, pos.Z);
                    if (inside) {
                        return spawnOverride.Spawns;
                    }
                }
            }
        }

        return data.For(level.DimensionType, level.GetBiome(pos.X, pos.Y, pos.Z)).Spawns.MobsToSpawn(category);
    }

    private static readonly Identifier Fortress = "minecraft:fortress";

    /// <summary>
    /// <c>isInNetherFortressBounds</c>: a monster spawn on nether bricks inside a fortress's box (the
    /// box, not a piece, unlike the fortress's own override).
    /// </summary>
    public static bool IsInNetherFortressBounds(Context context, MobCategory category, Vec3<int> pos) {
        INaturalSpawnLevel level = context.Level;
        if (category != MobCategory.Monster
            || Block(level, pos.X, pos.Y - 1, pos.Z).Identifier != Minecraft.Data.Generated.Block.NetherBricks.Identifier
            || !context.Data.HasStructure(Fortress)) {
            return false;
        }

        foreach (SpawnStructureStart start in level.StructureStartsAt(pos.X, pos.Z)) {
            if (start.Structure == Fortress && start.Box.IsInside(pos.X, pos.Y, pos.Z)) {
                return true;
            }
        }

        return false;
    }

    /// <summary><c>EntityType.getSpawnAABB</c>, in float as vanilla works it out, at the spawn scale.</summary>
    public static Box SpawnBox(IEntityType type, double x, double y, double z) {
        float scale = type.SpawnDimensionsScale();
        float halfWidth = scale * (float)type.Width / 2.0f;
        float height = scale * (float)type.Height;
        return new Box(x - halfWidth, y, z - halfWidth, x + halfWidth, y + height, z + halfWidth);
    }

    /// <summary><c>EntityDimensions.makeBoundingBox</c> of a fresh mob of the type.</summary>
    public static Box EntityBox(IEntityType type, Vec3<double> position) {
        float halfWidth = (float)type.Width / 2.0f;
        float height = (float)type.Height;
        return new Box(position.X - halfWidth, position.Y, position.Z - halfWidth,
            position.X + halfWidth, position.Y + height, position.Z + halfWidth);
    }

    /// <summary>
    /// <c>CollisionGetter.noCollision(null, box)</c>: the blocks, then any entity that can be collided
    /// with within the box grown by 1e-7. A box with no extent never collides with an entity.
    /// </summary>
    public static bool NoCollision(INaturalSpawnLevel level, Box box) {
        if (!ChunkGenerationSpawner.NoBlockCollision(level, box)) {
            return false;
        }

        if ((box.MaxX - box.MinX + box.MaxY - box.MinY + box.MaxZ - box.MinZ) / 3.0 < 1.0E-7) {
            return true;
        }

        foreach (ISpawnEntity entity in level.EntitiesIn(box.Inflate(1.0E-7))) {
            if (entity.CanBeCollidedWith) {
                return false;
            }
        }

        return true;
    }

    private static Minecraft.Data.Blocks.IBlock Block(ISpawnLevel level, int x, int y, int z) {
        return level.Registry.Blocks.GetByStateId(level.GetState(x, y, z));
    }
}
