using ManagedServer.Terrain.Features.Values;
using ManagedServer.Terrain.Structures;
using ManagedServer.Worlds;
using Minecraft.Data.Entities;
using Minecraft.Data.GameTests;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Spawning;

/// <summary>Vanilla's <c>EntitySpawnReason</c>, for the reasons a spawn rule or a finalizer tells apart.</summary>
public enum EntitySpawnReason {
    Natural,
    ChunkGeneration,
    Spawner,
    Structure,
    Breeding,
    MobSummoned,
    Jockey,
    Event,
    Conversion,
    Reinforcement,
    Triggered,
    Bucket,
    SpawnItemUse,
    Command,
    Dispenser,
    Patrol,
    TrialSpawner,
    Load,
    DimensionTravel
}

public static class EntitySpawnReasons {
    /// <summary><c>EntitySpawnReason.isSpawner</c>.</summary>
    public static bool IsSpawner(this EntitySpawnReason reason) => reason is EntitySpawnReason.Spawner or EntitySpawnReason.TrialSpawner;

    /// <summary><c>EntitySpawnReason.ignoresLightRequirements</c>.</summary>
    public static bool IgnoresLightRequirements(this EntitySpawnReason reason) => reason == EntitySpawnReason.TrialSpawner;
}

/// <summary>An entity as the natural spawner sees it: where it is and what it blocks.</summary>
public interface ISpawnEntity {
    IEntityType Type { get; }

    /// <summary>The bounding box in world coordinates.</summary>
    Box BoundingBox { get; }

    /// <summary><c>Entity.blocksBuilding</c>: a living entity, a boat, a minecart and a few others.</summary>
    bool BlocksBuilding { get; }

    /// <summary><c>Entity.canBeCollidedWith</c>: a boat, a minecart, a shulker, a happy ghast.</summary>
    bool CanBeCollidedWith { get; }

    /// <summary><c>EntitySelector.ENTITY_NOT_BEING_RIDDEN</c>: alive, carrying nobody and riding nothing.</summary>
    bool NotBeingRidden { get; }
}

/// <summary>A player as the spawner measures distance to it.</summary>
public readonly record struct SpawnPlayer(Vec3<double> Position, bool Spectator, bool Creative);

/// <summary>One structure start reaching a chunk, as <c>getMobsAt</c> tests a position against it.</summary>
/// <param name="Box">The start's box, which a structure that adjusts terrain has already grown.</param>
public sealed record SpawnStructureStart(Identifier Structure, BoundingBox Box, IReadOnlyList<BoundingBox> Pieces);

/// <summary>
/// What vanilla's natural spawner reads off a <c>ServerLevel</c> beyond what chunk generation reads:
/// the level random, both light layers and the sky darkening, the difficulty and weather, the players,
/// the world spawn, which chunks may hold entities, the entities themselves, and the structures.
/// </summary>
public interface INaturalSpawnLevel : ISpawnLevel {
    /// <summary><c>Level.random</c>, which every draw of the spawner and of the spawn rules takes.</summary>
    RandomSource Random { get; }

    /// <summary>The world seed, which decides slime chunks.</summary>
    long Seed { get; }

    int SkyDarken { get; }

    int GetBrightness(LightLayer layer, int x, int y, int z);

    Difficulty Difficulty { get; }

    bool IsThundering { get; }

    /// <summary>The dimension type's <c>monster_spawn_block_light_limit</c>.</summary>
    int MonsterSpawnBlockLightLimit { get; }

    /// <summary>The dimension type's <c>monster_spawn_light_level</c>.</summary>
    IIntProvider MonsterSpawnLightLevel { get; }

    /// <summary><c>DimensionType.MOON_BRIGHTNESS_PER_PHASE</c> of the <c>moon_phase</c> attribute at the position.</summary>
    float MoonBrightness(int x, int y, int z);

    /// <summary><c>ServerLevel.getCurrentDifficultyAt</c>.</summary>
    DifficultyInstance CurrentDifficultyAt(int x, int y, int z);

    /// <summary>The <c>minecraft:gameplay/surface_slime_spawn_chance</c> attribute at a position, moon included.</summary>
    float SurfaceSlimeSpawnChance(int x, int y, int z);

    IReadOnlyList<SpawnPlayer> Players { get; }

    /// <summary>The world spawn, when it is in this dimension.</summary>
    Vec3<int>? RespawnPosition { get; }

    /// <summary><c>ServerLevel.canSpawnEntitiesInChunk</c>: the chunk is loaded and its entities tick.</summary>
    bool CanSpawnEntitiesInChunk(int chunkX, int chunkZ);

    /// <summary>Every entity whose box overlaps <paramref name="box"/>, touching not counting.</summary>
    IEnumerable<ISpawnEntity> EntitiesIn(Box box);

    /// <summary>
    /// The starts of the structures with spawn overrides that reach the chunk holding the column: those
    /// whose box intersects it, which is what a chunk's structure references are.
    /// </summary>
    IReadOnlyList<SpawnStructureStart> StructureStartsAt(int x, int z);

    /// <summary>Whether a biome is in a biome tag.</summary>
    bool BiomeIn(Identifier tag, Identifier biome);

    /// <summary>
    /// <c>SpecialDates.isHalloween</c>, from October 20th to November 3rd, which vanilla reads off the
    /// clock: a zombie or skeleton may then wear a pumpkin.
    /// </summary>
    bool IsHalloween { get; }

    /// <summary><c>EntityGetter.getNearestPlayer</c>, never a spectator and optionally never a creative player.</summary>
    SpawnPlayer? NearestPlayer(double x, double y, double z, double range, bool excludeCreative = false) {
        double best = -1.0;
        SpawnPlayer? result = null;
        foreach (SpawnPlayer player in Players) {
            if (player.Spectator || excludeCreative && player.Creative) {
                continue;
            }

            double dx = player.Position.X - x, dy = player.Position.Y - y, dz = player.Position.Z - z;
            double dist = dx * dx + dy * dy + dz * dz;
            if ((range < 0.0 || dist < range * range) && (best == -1.0 || dist < best)) {
                best = dist;
                result = player;
            }
        }

        return result;
    }
}
