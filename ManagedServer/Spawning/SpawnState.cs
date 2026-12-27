using Minecraft.Data.Entities;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Spawning;

/// <summary>
/// <c>NaturalSpawner.SpawnState</c>: the mob counts per category for one tick, the per player counts
/// <see cref="LocalMobCapCalculator"/> keeps, and the spawn potential.
/// </summary>
public sealed class SpawnState {
    private readonly int _spawnableChunkCount;
    private readonly int[] _counts = new int[Enum.GetValues<MobCategory>().Length];
    private readonly PotentialCalculator _potential;
    private readonly LocalMobCapCalculator _localCaps;
    private readonly Func<IEntityType, Vec3<int>, MobSpawnCost?> _costAt;

    private Vec3<int>? _lastCheckedPos;
    private IEntityType? _lastCheckedType;
    private double _lastCharge;

    private SpawnState(int spawnableChunkCount, PotentialCalculator potential, LocalMobCapCalculator localCaps,
        Func<IEntityType, Vec3<int>, MobSpawnCost?> costAt) {
        _spawnableChunkCount = spawnableChunkCount;
        _potential = potential;
        _localCaps = localCaps;
        _costAt = costAt;
    }

    /// <summary>One entity as <c>createState</c> counts it.</summary>
    /// <param name="IsMob">Whether it is a <c>Mob</c>, which is all that counts towards a player's local cap.</param>
    /// <param name="Persistent"><c>isPersistenceRequired() || requiresCustomPersistence()</c>, which keeps a mob out of every count.</param>
    /// <param name="Loaded">Whether its chunk is a loaded full chunk, which <c>getFullChunk</c> answers.</param>
    public readonly record struct Counted(IEntityType Type, Vec3<int> BlockPosition, bool IsMob, bool Persistent, bool Loaded);

    /// <summary>
    /// <c>createState</c>: every entity that is not a persistent mob, not misc and in a loaded chunk
    /// adds its spawn cost's charge at its position, counts towards its category and, if it is a mob,
    /// towards the local cap of each player near its chunk.
    /// </summary>
    /// <param name="costAt">The <c>natural_mob_spawns</c> cost for a type at a position.</param>
    public static SpawnState Create(int spawnableChunkCount, IEnumerable<Counted> entities, LocalMobCapCalculator localCaps,
        Func<IEntityType, Vec3<int>, MobSpawnCost?> costAt) {

        PotentialCalculator potential = new();
        SpawnState state = new(spawnableChunkCount, potential, localCaps, costAt);
        foreach (Counted entity in entities) {
            if (entity.IsMob && entity.Persistent) {
                continue;
            }

            MobCategory category = entity.Type.Category();
            if (category == MobCategory.Misc || !entity.Loaded) {
                continue;
            }

            if (costAt(entity.Type, entity.BlockPosition) is { } cost) {
                potential.AddCharge(entity.BlockPosition, cost.Charge);
            }

            if (entity.IsMob) {
                localCaps.AddMob(entity.BlockPosition.X >> 4, entity.BlockPosition.Z >> 4, category);
            }

            state._counts[(int)category]++;
        }

        return state;
    }

    public int SpawnableChunkCount => _spawnableChunkCount;

    /// <summary>How many mobs of a category this tick has counted, the spawns so far included.</summary>
    public int Count(MobCategory category) => _counts[(int)category];

    /// <summary><c>canSpawnForCategoryGlobal</c>: under the category's cap scaled by the spawnable chunks over 289.</summary>
    public bool CanSpawnForCategoryGlobal(MobCategory category) {
        int maxMobCount = category.Max() * _spawnableChunkCount / NaturalSpawner.MagicNumber;
        return _counts[(int)category] < maxMobCount;
    }

    /// <summary><c>canSpawnForCategoryLocal</c>.</summary>
    public bool CanSpawnForCategoryLocal(MobCategory category, int chunkX, int chunkZ) {
        return _localCaps.CanSpawn(category, chunkX, chunkZ);
    }

    /// <summary>
    /// <c>SpawnState.canSpawn</c>: a type with a spawn cost here may spawn only while the potential the
    /// existing charges put on the position, times its own charge, stays within its energy budget.
    /// </summary>
    public bool CanSpawn(IEntityType type, Vec3<int> pos) {
        _lastCheckedPos = pos;
        _lastCheckedType = type;
        if (_costAt(type, pos) is not { } cost) {
            _lastCharge = 0.0;
            return true;
        }

        double charge = cost.Charge;
        _lastCharge = charge;
        double energyChange = _potential.GetPotentialEnergyChange(pos, charge);
        return energyChange <= cost.EnergyBudget;
    }

    /// <summary>
    /// <c>SpawnState.afterSpawn</c>: the charge last tested is reused when the mob stands where and is
    /// what was tested, which it always does here, and looked up again otherwise.
    /// </summary>
    public void AfterSpawn(SpawnedMob mob) {
        IEntityType type = mob.Type;
        Vec3<int> pos = mob.BlockPosition;
        double charge;
        if (pos == _lastCheckedPos && ReferenceEquals(type, _lastCheckedType)) {
            charge = _lastCharge;
        } else {
            charge = _costAt(type, pos)?.Charge ?? 0.0;
        }

        _potential.AddCharge(pos, charge);
        MobCategory category = type.Category();
        _counts[(int)category]++;
        _localCaps.AddMob(pos.X >> 4, pos.Z >> 4, category);
    }
}

/// <summary>
/// <c>LocalMobCapCalculator</c>: each player's own count per category, over the mobs in chunks close
/// enough to them to spawn in. A chunk may spawn a category while any player near it is under the cap.
/// </summary>
public sealed class LocalMobCapCalculator(Func<int, int, IReadOnlyList<object>> playersNear) {
    private readonly Dictionary<(int, int), IReadOnlyList<object>> _playersNearChunk = [];
    private readonly Dictionary<object, int[]> _playerMobCounts = new(ReferenceEqualityComparer.Instance);

    private IReadOnlyList<object> PlayersNear(int chunkX, int chunkZ) {
        if (!_playersNearChunk.TryGetValue((chunkX, chunkZ), out IReadOnlyList<object>? players)) {
            players = playersNear(chunkX, chunkZ);
            _playersNearChunk[(chunkX, chunkZ)] = players;
        }

        return players;
    }

    public void AddMob(int chunkX, int chunkZ, MobCategory category) {
        foreach (object player in PlayersNear(chunkX, chunkZ)) {
            if (!_playerMobCounts.TryGetValue(player, out int[]? counts)) {
                counts = new int[Enum.GetValues<MobCategory>().Length];
                _playerMobCounts[player] = counts;
            }

            counts[(int)category]++;
        }
    }

    public bool CanSpawn(MobCategory category, int chunkX, int chunkZ) {
        foreach (object player in PlayersNear(chunkX, chunkZ)) {
            if (!_playerMobCounts.TryGetValue(player, out int[]? counts) || counts[(int)category] < category.Max()) {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// <c>ChunkMap.getPlayersCloseForSpawning</c>'s distance: the chunk's centre within 128 blocks of the
    /// player, horizontally, and never a spectator. Vanilla only asks within eight chunks of a player.
    /// </summary>
    public static bool PlayerCloseEnoughForSpawning(SpawnPlayer player, int chunkX, int chunkZ) {
        if (player.Spectator) {
            return false;
        }

        double dx = (chunkX << 4) + 8 - player.Position.X;
        double dz = (chunkZ << 4) + 8 - player.Position.Z;
        return dx * dx + dz * dz < 16384.0;
    }
}

/// <summary>
/// <c>PotentialCalculator</c>: point charges, and the change in potential energy a new charge would
/// meet. The sum runs over the charges in the order they were added, as vanilla's list does.
/// </summary>
public sealed class PotentialCalculator {
    private readonly List<(Vec3<int> Pos, double Charge)> _charges = [];

    public void AddCharge(Vec3<int> pos, double charge) {
        if (charge != 0.0) {
            _charges.Add((pos, charge));
        }
    }

    public double GetPotentialEnergyChange(Vec3<int> pos, double charge) {
        if (charge == 0.0) {
            return 0.0;
        }

        double potentialChange = 0.0;
        foreach ((Vec3<int> point, double pointCharge) in _charges) {
            double dx = point.X - pos.X, dy = point.Y - pos.Y, dz = point.Z - pos.Z;
            double distSqr = dx * dx + dy * dy + dz * dz;
            potentialChange += distSqr == 0.0 ? double.PositiveInfinity : pointCharge / Math.Sqrt(distSqr);
        }

        return potentialChange * charge;
    }
}
