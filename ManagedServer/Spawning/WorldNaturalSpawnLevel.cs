using System.Collections.Concurrent;
using ManagedServer.Entities.Types;
using ManagedServer.Terrain;
using ManagedServer.Terrain.Features.Values;
using ManagedServer.Terrain.Structures;
using ManagedServer.Worlds;
using Minecraft.Data.EnvironmentAttributes;
using Minecraft.Data.Entities;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Data.Timelines;
using Minecraft.Physics;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;
using EnvironmentAttribute = Minecraft.Data.Generated.EnvironmentAttribute;
using GameMode = Minecraft.Schemas.GameMode;

namespace ManagedServer.Spawning;

/// <summary>A live <see cref="World"/> as the natural spawner reads it.</summary>
/// <remarks>
/// <b>Divergences, each because the framework does not keep the thing vanilla reads.</b> There is no
/// weather, so it never thunders. A chunk's inhabited time is counted here, from when this level was
/// built, and is not saved with the chunk. Game time and the overworld clock are both the world's
/// <see cref="World.Time"/>, the one clock a world keeps.
/// <p/>
/// The moon phase and the surface slime chance are the dimension's timelines, evaluated as
/// <c>EnvironmentAttributeSystem</c> layers them; no vanilla biome sets either, so the biome layer is
/// left out.
/// </remarks>
public sealed class WorldNaturalSpawnLevel : INaturalSpawnLevel, IClockSource, IEnvironmentBiomeSource {
    private readonly World _world;
    private readonly WorldSpawnLevel _blocks;
    private readonly VanillaSpawnData _data;
    private readonly StructureSystem? _structures;
    private readonly long _seed;
    private readonly Dictionary<Vec2<int>, long> _inhabited;
    private readonly ConcurrentDictionary<Vec2<int>, IReadOnlyList<SpawnStructureStart>> _startsByChunk;
    private readonly Dictionary<Structure, Identifier> _structureIds = new(ReferenceEqualityComparer.Instance);
    private EnvironmentAttributeSystem? _attributes;

    /// <param name="inhabited">Each chunk's inhabited time, which the caller keeps across ticks.</param>
    /// <param name="startsByChunk">The structure starts per chunk, which the caller keeps across ticks.</param>
    public WorldNaturalSpawnLevel(World world, VanillaTerrainGenerator generator, VanillaSpawnData data,
        Dictionary<Vec2<int>, long> inhabited, ConcurrentDictionary<Vec2<int>, IReadOnlyList<SpawnStructureStart>> startsByChunk) {
        _world = world;
        _blocks = new WorldSpawnLevel(world, generator.BiomeZoom) { SeaLevel = generator.SeaLevel };
        _data = data;
        _structures = generator.StructurePass;
        _seed = generator.Seed;
        _inhabited = inhabited;
        _startsByChunk = startsByChunk;
        if (_structures is not null) {
            foreach ((Identifier id, Structure structure) in _structures.Data.Structures) {
                _structureIds[structure] = id;
            }
        }

        (MonsterSpawnLightLevel, MonsterSpawnBlockLightLimit) = data.MonsterSpawnLight(world.DimensionId);
        Players = world.Players.Snapshot
            .Select(p => new SpawnPlayer(p.Position, p.GameMode == GameMode.Spectator, p.GameMode == GameMode.Creative))
            .ToArray();
    }

    public MinecraftRegistry Registry => _blocks.Registry;
    public Identifier DimensionType => _blocks.DimensionType;
    public int MinY => _blocks.MinY;
    public int Height => _blocks.Height;
    public int SeaLevel => _blocks.SeaLevel;
    public bool HasCeiling => _blocks.HasCeiling;
    public float AmbientLight => _blocks.AmbientLight;

    public uint GetState(int x, int y, int z) => _blocks.GetState(x, y, z);

    /// <summary>
    /// <see cref="WorldSpawnLevel.GetHeight"/>, except that <c>WORLD_SURFACE</c>, which the spawner asks
    /// for every attempt, skips the sections that hold only air.
    /// </summary>
    public int GetHeight(HeightmapType type, int x, int z) {
        if (type != HeightmapType.WorldSurface) {
            return _blocks.GetHeight(type, x, z);
        }

        ChunkData? chunk = _world.Chunks.TryGet(new Vec2<int>(x >> 4, z >> 4));
        if (chunk == null) {
            return MinY;
        }

        for (int section = chunk.Sections.Length - 1; section >= 0; section--) {
            ChunkSection data = chunk.Sections[section];
            if (data.UniformState is { } uniform && Registry.Blocks.GetByStateId(uniform).Air) {
                continue;
            }

            for (int localY = 15; localY >= 0; localY--) {
                if (!Registry.Blocks.GetByStateId(data.GetBlock(x & 15, localY, z & 15)).Air) {
                    return MinY + section * 16 + localY + 1;
                }
            }
        }

        return MinY;
    }

    public int GetRawBrightness(int x, int y, int z) => _blocks.GetRawBrightness(x, y, z);

    public Identifier GetBiome(int x, int y, int z) => _blocks.GetBiome(x, y, z);

    public Identifier GetNoiseBiome(int quartX, int quartY, int quartZ) => _blocks.GetNoiseBiome(quartX, quartY, quartZ);

    public RandomSource Random => _world.Random;

    public long Seed => _seed;

    public int SkyDarken => _world.SkyDarken;

    public int GetBrightness(LightLayer layer, int x, int y, int z) => _world.GetBrightness(layer, new Vec3<int>(x, y, z));

    public Difficulty Difficulty { get; init; } = Difficulty.Normal;

    public bool IsThundering => false;

    public int MonsterSpawnBlockLightLimit { get; }

    public IIntProvider MonsterSpawnLightLevel { get; }

    public bool IsHalloween { get; init; }

    public IReadOnlyList<SpawnPlayer> Players { get; }

    public Vec3<int>? RespawnPosition { get; init; }

    /// <summary>How far from a player's chunk an entity ticks, the world's simulation distance.</summary>
    public int SimulationDistance { get; init; } = 10;

    public bool CanSpawnEntitiesInChunk(int chunkX, int chunkZ) {
        if (!_world.IsChunkLoaded(new Vec2<int>(chunkX, chunkZ))) {
            return false;
        }

        foreach (SpawnPlayer player in Players) {
            int playerX = (int)Math.Floor(player.Position.X) >> 4;
            int playerZ = (int)Math.Floor(player.Position.Z) >> 4;
            if (Math.Max(Math.Abs(playerX - chunkX), Math.Abs(playerZ - chunkZ)) <= SimulationDistance) {
                return true;
            }
        }

        return false;
    }

    public IEnumerable<ISpawnEntity> EntitiesIn(Box box) {
        foreach (Entity entity in _world.Entities.GetEntitiesInBox(box)) {
            if (entity is Player { GameMode: GameMode.Spectator }) {
                continue;
            }

            WorldSpawnEntity view = new(entity);
            if (view.BoundingBox.Intersects(box)) {
                yield return view;
            }
        }
    }

    /// <summary>
    /// The 289 chunks a start can reach this one from, the starts of the structures with overrides whose
    /// box intersects it, computed once per chunk.
    /// </summary>
    public IReadOnlyList<SpawnStructureStart> StructureStartsAt(int x, int z) {
        if (_structures is null || _data.StructuresWithOverrides.Count == 0) {
            return [];
        }

        Vec2<int> chunk = new(x >> 4, z >> 4);
        return _startsByChunk.GetOrAdd(chunk, ComputeStarts);
    }

    private IReadOnlyList<SpawnStructureStart> ComputeStarts(Vec2<int> chunk) {
        List<SpawnStructureStart> found = [];
        int minX = chunk.X << 4;
        int minZ = chunk.Y << 4;
        for (int sourceX = chunk.X - StructureSystem.Range; sourceX <= chunk.X + StructureSystem.Range; sourceX++) {
            for (int sourceZ = chunk.Y - StructureSystem.Range; sourceZ <= chunk.Y + StructureSystem.Range; sourceZ++) {
                foreach (StructureStart start in StartsAt(sourceX, sourceZ)) {
                    if (!_structureIds.TryGetValue(start.Structure, out Identifier id) || !_data.StructuresWithOverrides.Contains(id)) {
                        continue;
                    }

                    BoundingBox box = start.BoundingBox;
                    if (!box.Intersects(minX, minZ, minX + 15, minZ + 15)) {
                        continue;
                    }

                    found.Add(new SpawnStructureStart(id, Copy(box), start.Pieces.Select(piece => Copy(piece.BoundingBox)).ToArray()));
                }
            }
        }

        return found;
    }

    private IReadOnlyList<StructureStart> StartsAt(int sourceX, int sourceZ) {
        return StructureStartSource?.Invoke(sourceX, sourceZ) ?? [];
    }

    /// <summary>The structure starts of one source chunk, which the terrain generator answers.</summary>
    public Func<int, int, IReadOnlyList<StructureStart>>? StructureStartSource { get; init; }

    private static BoundingBox Copy(BoundingBox box) => new(box.MinX, box.MinY, box.MinZ, box.MaxX, box.MaxY, box.MaxZ);

    public bool BiomeIn(Identifier tag, Identifier biome) => _data.BiomeIn(tag, biome);

    public DifficultyInstance CurrentDifficultyAt(int x, int y, int z) {
        Vec2<int> chunk = new(x >> 4, z >> 4);
        long localTime = 0L;
        float moonBrightness = 0.0f;
        if (_world.IsChunkLoaded(chunk)) {
            localTime = _inhabited.GetValueOrDefault(chunk);
            moonBrightness = MoonBrightness(x, y, z);
        }

        return new DifficultyInstance(Difficulty, _world.Time, localTime, moonBrightness);
    }

    public float MoonBrightness(int x, int y, int z) {
        return DifficultyInstance.MoonBrightnessPerPhase[(int)Attributes.GetDimensionValue(EnvironmentAttribute.VisualMoonPhase)];
    }

    public float SurfaceSlimeSpawnChance(int x, int y, int z) {
        return Attributes.GetDimensionValue(EnvironmentAttribute.GameplaySurfaceSlimeSpawnChance);
    }

    private EnvironmentAttributeSystem Attributes {
        get {
            if (_attributes is null) {
                MinecraftRegistry registry = _world.Server.Registry;
                IEnumerable<ITimeline> timelines = BakedTimeline.HolderSet(_world.Dimension.Timelines, registry, tag =>
                    registry.Timelines.Tags.Contains(tag)
                        ? registry.Timelines.Tags[tag].GetValueIds(registry)
                            .Where(id => registry.Timelines.Contains(id))
                            .Select(id => registry.Timelines[id])
                        : []);
                _attributes = EnvironmentAttributeSystem.CreateBuilder()
                    .AddDefaultLayers(_world.Dimension, registry, this, timelines, this, null)
                    .Build();
            }

            return _attributes;
        }
    }

    public long TotalTicks(Identifier clock) => _world.Time;

    public BakedAttributeMap NoiseBiomeAtQuart(int quartX, int quartY, int quartZ) => BakedAttributeMap.Empty;

    public BakedAttributeMap BiomeAt(int x, int y, int z) => BakedAttributeMap.Empty;
}

/// <summary>A framework entity as the spawner sees it.</summary>
public sealed class WorldSpawnEntity(Entity entity) : ISpawnEntity {
    public Entity Entity => entity;

    public IEntityType Type => entity.Type;

    public Box BoundingBox => new Box(entity.BoundingBox).Translate(entity.Position);

    /// <summary><c>Entity.blocksBuilding</c>: anything living, and the vehicles and blocks that stand in the way.</summary>
    public bool BlocksBuilding {
        get {
            if (entity is LivingEntity living) {
                return !living.IsDead;
            }

            Identifier id = entity.Type.Identifier;
            return EntityClasses.Is(id, EntityClass.AbstractBoat) || EntityClasses.Is(id, EntityClass.AbstractMinecart)
                   || EntityClasses.Is(id, EntityClass.PrimedTnt) || EntityClasses.Is(id, EntityClass.FallingBlockEntity)
                   || EntityClasses.Is(id, EntityClass.EndCrystal);
        }
    }

    /// <summary><c>Entity.canBeCollidedWith</c>: boats, minecarts, a shulker, a happy ghast.</summary>
    public bool CanBeCollidedWith {
        get {
            Identifier id = entity.Type.Identifier;
            return EntityClasses.Is(id, EntityClass.AbstractBoat) || EntityClasses.Is(id, EntityClass.AbstractMinecart)
                   || id == EntityType.Shulker.Identifier || id == EntityType.HappyGhast.Identifier;
        }
    }

    /// <summary>Nothing rides in the framework, so a chicken is free unless a jockey was put on it.</summary>
    public bool NotBeingRidden => entity is not LivingEntity { IsDead: true } && !entity.HasTag(NaturalSpawnApplier.Ridden);
}
