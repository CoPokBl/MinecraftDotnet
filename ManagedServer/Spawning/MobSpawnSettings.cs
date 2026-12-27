using System.Text.Json;
using ManagedServer.Terrain.Features.Values;
using Minecraft.Data.Entities;
using Minecraft.Registry;
using Minecraft.Schemas;

namespace ManagedServer.Spawning;

/// <summary>Vanilla's <c>MobCategory</c>, under the names a biome's spawner table uses.</summary>
public enum MobCategory {
    Monster,
    Creature,
    Ambient,
    Axolotls,
    UndergroundWaterCreature,
    WaterCreature,
    WaterAmbient,
    Misc
}

/// <summary><c>MobSpawnSettings.SpawnerData</c>: a type and how many of it a group holds.</summary>
public sealed record SpawnerData(IEntityType Type, IIntProvider Count);

/// <summary>
/// <c>MobSpawnSettings.MobSpawnCost</c>: the charge a mob of the type carries in the spawn potential,
/// and how much potential a new one may meet.
/// </summary>
public sealed record MobSpawnCost(double EnergyBudget, double Charge);

/// <summary>
/// <c>MobSpawnSettings</c>: what a biome spawns, per category. The value of the
/// <c>minecraft:gameplay/natural_mob_spawns</c> environment attribute.
/// </summary>
public sealed class MobSpawnSettings {
    public static readonly MobSpawnSettings Empty = new(new Dictionary<MobCategory, WeightedList<SpawnerData>>());

    private static readonly WeightedList<SpawnerData> EmptyList = new([]);

    private readonly IReadOnlyDictionary<MobCategory, WeightedList<SpawnerData>> _byCategory;
    private readonly IReadOnlyDictionary<Identifier, MobSpawnCost> _costs;

    public MobSpawnSettings(IReadOnlyDictionary<MobCategory, WeightedList<SpawnerData>> byCategory,
        IReadOnlyDictionary<Identifier, MobSpawnCost>? costs = null) {
        _byCategory = byCategory;
        _costs = costs ?? new Dictionary<Identifier, MobSpawnCost>();
    }

    /// <summary><c>getMobSpawnCost</c>: null for a type that costs nothing.</summary>
    public MobSpawnCost? SpawnCost(IEntityType type) => _costs.GetValueOrDefault(type.Identifier);

    /// <summary>The categories this table names, which is what an overlay replaces.</summary>
    public IReadOnlyDictionary<MobCategory, WeightedList<SpawnerData>> ByCategory => _byCategory;

    /// <summary><c>getMobsToSpawn</c>.</summary>
    public WeightedList<SpawnerData> MobsToSpawn(MobCategory category) {
        return _byCategory.GetValueOrDefault(category, EmptyList);
    }

    /// <summary>
    /// <c>MobSpawnSettingsModifier.overlay</c>: every category the overlay names replaces the base's,
    /// and the rest are the base's; the costs of both, the overlay's winning.
    /// </summary>
    public MobSpawnSettings Overlay(MobSpawnSettings overlay) {
        Dictionary<MobCategory, WeightedList<SpawnerData>> merged = new(_byCategory);
        foreach ((MobCategory category, WeightedList<SpawnerData> list) in overlay._byCategory) {
            merged[category] = list;
        }

        Dictionary<Identifier, MobSpawnCost> costs = new(_costs);
        foreach ((Identifier type, MobSpawnCost cost) in overlay._costs) {
            costs[type] = cost;
        }

        return new MobSpawnSettings(merged, costs);
    }

    /// <summary>The attribute's value as written: <c>spawns_by_category</c> and <c>spawn_costs</c>.</summary>
    /// <remarks>
    /// An entity type this registry does not know is refused rather than skipped, since a weight
    /// silently missing from a list moves every draw against it.
    /// <p/>
    /// <c>SpawnerData</c>'s constructor turns a <c>misc</c> category type into a pig, and that is not
    /// done here: the build has no table of entity categories, and no vanilla biome names one.
    /// </remarks>
    public static MobSpawnSettings Parse(JsonElement element, MinecraftRegistry registry) {
        Dictionary<Identifier, MobSpawnCost> costs = [];
        if (element.TryGetProperty("spawn_costs", out JsonElement written)) {
            foreach (JsonProperty cost in written.EnumerateObject()) {
                costs[Identifier.Parse(cost.Name)] = new MobSpawnCost(cost.Value.GetProperty("energy_budget").GetDouble(),
                    cost.Value.GetProperty("charge").GetDouble());
            }
        }

        return new MobSpawnSettings(element.TryGetProperty("spawns_by_category", out JsonElement categories)
            ? ParseSpawns(categories, registry)
            : [], costs);
    }

    /// <summary>A <c>spawns_by_category</c> object.</summary>
    public static Dictionary<MobCategory, WeightedList<SpawnerData>> ParseSpawns(JsonElement categories, MinecraftRegistry registry) {
        Dictionary<MobCategory, WeightedList<SpawnerData>> byCategory = [];

        foreach (JsonProperty category in categories.EnumerateObject()) {
            byCategory[ParseCategory(category.Name)] = ParseList(category.Value, registry);
        }

        return byCategory;
    }

    /// <summary>One category's list of spawner entries.</summary>
    public static WeightedList<SpawnerData> ParseList(JsonElement list, MinecraftRegistry registry) {
        List<(SpawnerData, int)> entries = [];
        foreach (JsonElement entry in list.EnumerateArray()) {
            Identifier typeId = Identifier.Parse(entry.GetProperty("type").GetString()!);
            if (!registry.EntityTypes.Contains(typeId)) {
                throw new FormatException($"A spawner names the entity type {typeId}, which this registry does not have.");
            }

            entries.Add((new SpawnerData(registry.EntityTypes[typeId], ValueParser.ParseInt(entry.GetProperty("count"))),
                entry.GetProperty("weight").GetInt32()));
        }

        return new WeightedList<SpawnerData>(entries);
    }

    public static MobCategory ParseCategory(string name) => name switch {
        "monster" => MobCategory.Monster,
        "creature" => MobCategory.Creature,
        "ambient" => MobCategory.Ambient,
        "axolotls" => MobCategory.Axolotls,
        "underground_water_creature" => MobCategory.UndergroundWaterCreature,
        "water_creature" => MobCategory.WaterCreature,
        "water_ambient" => MobCategory.WaterAmbient,
        "misc" => MobCategory.Misc,
        _ => throw new FormatException($"There is no mob category named \"{name}\".")
    };
}
