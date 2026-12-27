using System.Collections.Concurrent;
using ManagedServer.Entities.Persistence;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Spawning;
using ManagedServer.Terrain;
using ManagedServer.Terrain.Structures;
using ManagedServer.Worlds;
using Minecraft.Data.GameTests;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;
using GameMode = Minecraft.Schemas.GameMode;

namespace ManagedServer.Features.Impl;

/// <summary>
/// The mobs a world is given as it runs, vanilla's <c>ServerChunkCache.tickChunks</c> driving
/// <see cref="NaturalSpawner"/>: each tick, every category under its caps in every chunk near a player,
/// in a shuffled order, with the creatures only every 400 ticks.
/// </summary>
/// <remarks>
/// World scoped, and handed the world's own <see cref="VanillaTerrainGenerator"/>, whose datapack holds
/// the biomes' and structures' spawn tables and whose seed decides slime chunks.
/// <p/>
/// A chunk counts towards the caps when it is within eight chunks of a player, square, whether it is
/// loaded or not, and spawns when it is loaded and its centre is within 128 blocks of a player who is
/// not a spectator. <see cref="SpawnEnemies"/> is vanilla's <c>spawnEnemies</c>, off on peaceful;
/// <see cref="SpawnMobs"/> is the <c>spawn_mobs</c> game rule.
/// <p/>
/// Vanilla collects the candidate chunks out of a <c>Long2ByteOpenHashMap</c> before shuffling them with
/// the level random; that map's order is not reproduced, and with a level random seeded from the clock
/// no order before the shuffle is observable.
/// </remarks>
public class NaturalSpawningFeature(VanillaTerrainGenerator generator, Difficulty difficulty = Difficulty.Normal,
    Func<Vec3<int>?>? worldSpawn = null, EntityFactory? factory = null) : ScopedFeature {

    public EntityFactory Factory { get; } = factory ?? EntityFactory.Default;

    public VanillaSpawnData Data => field ??= VanillaSpawnData.Load(generator.Datapack, generator.Registry);

    /// <summary>The world's difficulty, which decides the local difficulty and, on peaceful, no monsters.</summary>
    public Difficulty Difficulty { get; set; } = difficulty;

    /// <summary>Vanilla's <c>spawnEnemies</c>: the monster category is spawned. Off on peaceful.</summary>
    public bool SpawnEnemies => Difficulty != Difficulty.Peaceful;

    /// <summary>The <c>spawn_mobs</c> game rule.</summary>
    public bool SpawnMobs { get; set; } = true;

    /// <summary>
    /// Whether today counts as Halloween for the pumpkins a zombie or skeleton may wear, vanilla's
    /// <c>SpecialDates.isHalloween</c> over the local date.
    /// </summary>
    public Func<bool> IsHalloween { get; set; } = () => {
        DateTime now = DateTime.Now;
        return now.Month == 10 && now.Day >= 20 || now.Month == 11 && now.Day <= 3;
    };

    private readonly Dictionary<Vec2<int>, long> _inhabited = [];
    private readonly ConcurrentDictionary<Vec2<int>, IReadOnlyList<SpawnStructureStart>> _startsByChunk = new();

    /// <summary>The last tick's spawn state, vanilla's <c>getLastSpawnState</c>.</summary>
    public SpawnState? LastSpawnState { get; private set; }

    public override void Register() {
        World world = Scope as World ?? throw new InvalidOperationException(
            $"{nameof(NaturalSpawningFeature)} is world scoped: register it on a World, not on the server.");

        AddEventHandler<ServerTickEvent>(_ => Tick(world));

        AddEventHandler<EntitySaveEvent>(e => {
            if (e.Entity.HasTag(NaturalSpawnApplier.FinalizedData)) {
                foreach ((string key, INbtTag value) in e.Entity.GetTag(NaturalSpawnApplier.FinalizedData).Children) {
                    e.Data.TryAdd(key, value);
                }
            }
        });

        AddEventHandler<EntityLoadEvent>(e => {
            if (e.Entity is Player || e.Entity.HasTag(NaturalSpawnApplier.FinalizedData)) {
                return;
            }

            List<(string, INbtTag)> kept = [];
            foreach (string key in NaturalSpawnApplier.FinalizedKeys) {
                if (e.Data[key] is { } value) {
                    kept.Add((key, value));
                }
            }

            if (kept.Count > 0) {
                e.Entity.SetTag(NaturalSpawnApplier.FinalizedData, new CompoundTag(kept.ToArray()));
            }
        });
    }

    /// <summary>One tick of <c>tickChunks</c>' spawning half.</summary>
    public void Tick(World world) {
        Player[] players = world.Players.Snapshot;
        if (players.Length == 0) {
            LastSpawnState = null;
            return;
        }

        WorldNaturalSpawnLevel level = NewLevel(world);
        HashSet<Vec2<int>> nearPlayers = ChunksNearPlayers(players);

        LocalMobCapCalculator localCaps = new((chunkX, chunkZ) => PlayersCloseForSpawning(players, nearPlayers, chunkX, chunkZ));
        SpawnState state = SpawnState.Create(nearPlayers.Count, Counted(world), localCaps,
            (type, pos) => Data.For(level.DimensionType, level.GetBiome(pos.X, pos.Y, pos.Z)).Spawns.SpawnCost(type));
        LastSpawnState = state;

        List<MobCategory> categories = SpawnMobs
            ? NaturalSpawner.FilteredSpawningCategories(state, SpawnEnemies, world.Time % 400L == 0L)
            : [];

        List<Vec2<int>> spawning = [];
        foreach (Vec2<int> chunk in nearPlayers) {
            if (world.IsChunkLoaded(chunk) && players.Any(p => p.GameMode != GameMode.Spectator
                    && LocalMobCapCalculator.PlayerCloseEnoughForSpawning(Spawner(p), chunk.X, chunk.Y))) {
                spawning.Add(chunk);
            }
        }

        StructurePiece.Shuffle(spawning, level.Random);

        NaturalSpawner.Context context = new(level, Data, () => LegacyRandomSource.Create());
        foreach (Vec2<int> chunk in spawning) {
            _inhabited[chunk] = _inhabited.GetValueOrDefault(chunk) + 1;
            if (categories.Count > 0 && level.CanSpawnEntitiesInChunk(chunk.X, chunk.Y)) {
                NaturalSpawner.SpawnForChunk(context, chunk.X, chunk.Y, state, categories,
                    mob => NaturalSpawnApplier.Spawn(world, mob, Factory));
            }
        }
    }

    /// <summary>The level the spawner reads this tick.</summary>
    public WorldNaturalSpawnLevel NewLevel(World world) {
        return new WorldNaturalSpawnLevel(world, generator, Data, _inhabited, _startsByChunk) {
            Difficulty = Difficulty,
            IsHalloween = IsHalloween(),
            RespawnPosition = worldSpawn?.Invoke(),
            SimulationDistance = world.BlockTicks.SimulationDistance,
            StructureStartSource = generator.HasStructures ? generator.StructureStartsAt : null
        };
    }

    private static SpawnPlayer Spawner(Player player) {
        return new SpawnPlayer(player.Position, player.GameMode == GameMode.Spectator, player.GameMode == GameMode.Creative);
    }

    /// <summary>
    /// <c>DistanceManager</c>'s natural spawn chunk counter: every chunk within eight of a player's,
    /// square. Its size is the spawnable chunk count the global caps scale by.
    /// </summary>
    private static HashSet<Vec2<int>> ChunksNearPlayers(Player[] players) {
        HashSet<Vec2<int>> chunks = [];
        foreach (Player player in players) {
            Vec2<int> centre = World.GetChunkPos(player.Position);
            for (int dx = -NaturalSpawner.SpawnDistanceChunk; dx <= NaturalSpawner.SpawnDistanceChunk; dx++) {
                for (int dz = -NaturalSpawner.SpawnDistanceChunk; dz <= NaturalSpawner.SpawnDistanceChunk; dz++) {
                    chunks.Add(new Vec2<int>(centre.X + dx, centre.Y + dz));
                }
            }
        }

        return chunks;
    }

    /// <summary>
    /// <c>ChunkMap.getPlayersCloseForSpawning</c>: nobody for a chunk more than eight from every player,
    /// otherwise each player not a spectator within 128 blocks of its centre.
    /// </summary>
    private static IReadOnlyList<object> PlayersCloseForSpawning(Player[] players, HashSet<Vec2<int>> nearPlayers, int chunkX, int chunkZ) {
        if (!nearPlayers.Contains(new Vec2<int>(chunkX, chunkZ))) {
            return [];
        }

        return players.Where(p => LocalMobCapCalculator.PlayerCloseEnoughForSpawning(Spawner(p), chunkX, chunkZ)).ToArray<object>();
    }

    private static IEnumerable<SpawnState.Counted> Counted(World world) {
        foreach (Entity entity in world.Entities.GetEntities()) {
            if (entity is Player) {
                continue;
            }

            Vec3<int> pos = new((int)Math.Floor(entity.Position.X), (int)Math.Floor(entity.Position.Y), (int)Math.Floor(entity.Position.Z));
            bool persistent = entity is Mob mob && (mob.PersistenceRequired || MobSpawnChecks.RequiresCustomPersistence(MobDespawnFeature.Subject(mob)));
            yield return new SpawnState.Counted(entity.Type, pos, entity is Mob, persistent,
                world.IsChunkLoaded(new Vec2<int>(pos.X >> 4, pos.Z >> 4)));
        }
    }
}
