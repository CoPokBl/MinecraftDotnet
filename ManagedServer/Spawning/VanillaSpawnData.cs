using System.Runtime.CompilerServices;
using System.Text.Json;
using ManagedServer.Terrain.Data;
using ManagedServer.Terrain.Features.Values;
using Minecraft.Data.EnvironmentAttributes;
using Minecraft.Data.Generated;
using Minecraft.Registry;
using Minecraft.Registry.Tags;
using Minecraft.Schemas;
using NBT;

namespace ManagedServer.Spawning;

/// <summary>
/// What the spawner reads out of a datapack: each biome's <c>natural_mob_spawns</c> and
/// <c>creature_world_gen_spawn_probability</c>, and the variant registries whose spawn conditions
/// <c>finalizeSpawn</c> picks from.
/// </summary>
/// <remarks>
/// Loaded from the consumer's pack at runtime, as the rest of worldgen is. Cached per pack and registry,
/// and immutable once built, so one instance serves every world.
/// <p/>
/// A biome's two attributes are evaluated the way <c>EnvironmentAttributeSystem</c> layers them over a
/// <c>WorldGenRegion</c>: the attribute's default, then the dimension type's entry, then the biome's.
/// </remarks>
public sealed class VanillaSpawnData {
    private static readonly ConditionalWeakTable<MinecraftRegistry, ConditionalWeakTable<IDatapackSource, VanillaSpawnData>> Cache = new();

    private const string NaturalMobSpawns = "minecraft:gameplay/natural_mob_spawns";
    private const string CreatureProbability = "minecraft:gameplay/creature_world_gen_spawn_probability";

    private readonly MinecraftRegistry _registry;
    private readonly Dictionary<Identifier, JsonDocument> _biomes = [];
    private readonly Dictionary<Identifier, JsonDocument> _dimensionTypes = [];
    private readonly Dictionary<(Identifier Dimension, Identifier Biome), BiomeSpawns> _spawns = [];
    private readonly Lock _lock = new();

    /// <summary>The variant registries, by registry path, each in the order vanilla registers it.</summary>
    private readonly Dictionary<string, IReadOnlyList<SpawnVariant>> _variants = [];

    /// <summary>The sound variant registries, by registry path, in registration order.</summary>
    private readonly Dictionary<string, IReadOnlyList<Identifier>> _soundVariants = [];

    private readonly Dictionary<Identifier, Dictionary<MobCategory, StructureSpawnOverride>> _structureOverrides = [];
    private readonly HashSet<Identifier> _structures = [];
    private readonly Dictionary<Identifier, EnchantmentProvider> _enchantmentProviders = [];
    private readonly Dictionary<Identifier, string[]> _structureTags = [];

    private VanillaSpawnData(MinecraftRegistry registry, IDatapackSource source) {
        _registry = registry;
        Read(source, "worldgen/biome", _biomes);
        Read(source, "dimension_type", _dimensionTypes);

        foreach (DatapackEntry entry in source.Entries("worldgen/structure")) {
            using Stream stream = source.Open(entry.Path);
            using JsonDocument document = JsonDocument.Parse(stream);
            _structures.Add(entry.Id);
            if (document.RootElement.TryGetProperty("spawn_overrides", out JsonElement overrides)) {
                Dictionary<MobCategory, StructureSpawnOverride> byCategory = [];
                foreach (JsonProperty category in overrides.EnumerateObject()) {
                    byCategory[MobSpawnSettings.ParseCategory(category.Name)] = new StructureSpawnOverride(
                        category.Value.GetProperty("bounding_box").GetString() == "piece",
                        MobSpawnSettings.ParseList(category.Value.GetProperty("spawns"), registry));
                }

                _structureOverrides[entry.Id] = byCategory;
            }
        }

        foreach (DatapackEntry entry in source.Entries("tags/worldgen/structure")) {
            using Stream stream = source.Open(entry.Path);
            using JsonDocument document = JsonDocument.Parse(stream);
            _structureTags[entry.Id] = document.RootElement.GetProperty("values").EnumerateArray()
                .Select(v => v.ValueKind == JsonValueKind.String ? v.GetString()! : v.GetProperty("id").GetString()!).ToArray();
        }

        foreach (DatapackEntry entry in source.Entries("enchantment_provider")) {
            using Stream stream = source.Open(entry.Path);
            using JsonDocument document = JsonDocument.Parse(stream);
            _enchantmentProviders[entry.Id] = EnchantmentProvider.Parse(document.RootElement);
        }

        FortressEnemies = new WeightedList<SpawnerData>([
            (new SpawnerData(EntityType.Blaze, new IntProviders.Uniform(2, 3)), 10),
            (new SpawnerData(EntityType.ZombifiedPiglin, new IntProviders.Constant(4)), 5),
            (new SpawnerData(EntityType.WitherSkeleton, new IntProviders.Constant(5)), 8),
            (new SpawnerData(EntityType.Skeleton, new IntProviders.Constant(5)), 2),
            (new SpawnerData(EntityType.MagmaCube, new IntProviders.Constant(4)), 3)
        ]);

        foreach (string path in VariantRegistries) {
            _variants[path] = InRegistrationOrder(source, path)
                .Select(entry => ParseVariant(entry.Id, source, entry.Path)).ToArray();
        }

        foreach (string path in SoundVariantRegistries) {
            _soundVariants[path] = InRegistrationOrder(source, path).Select(entry => entry.Id).ToArray();
        }
    }

    /// <summary>The registries a creature's <c>finalizeSpawn</c> selects a variant from.</summary>
    public static readonly string[] VariantRegistries = [
        "cow_variant", "pig_variant", "chicken_variant", "wolf_variant", "frog_variant", "cat_variant", "zombie_nautilus_variant"
    ];

    /// <summary>The registries a creature's <c>finalizeSpawn</c> picks a sound variant from.</summary>
    public static readonly string[] SoundVariantRegistries = [
        "cow_sound_variant", "pig_sound_variant", "chicken_sound_variant", "wolf_sound_variant", "cat_sound_variant"
    ];

    public static VanillaSpawnData Load(IDatapackSource source, MinecraftRegistry? registry = null) {
        MinecraftRegistry actual = registry ?? VanillaRegistry.Data;
        ConditionalWeakTable<IDatapackSource, VanillaSpawnData> perSource = Cache.GetOrCreateValue(actual);
        lock (perSource) {
            if (!perSource.TryGetValue(source, out VanillaSpawnData? data)) {
                data = new VanillaSpawnData(actual, source);
                perSource.Add(source, data);
            }

            return data;
        }
    }

    public MinecraftRegistry Registry => _registry;

    /// <summary>
    /// <c>NetherFortressStructure.FORTRESS_ENEMIES</c>, which is code rather than the fortress's
    /// override and is what a monster on nether bricks inside a fortress's box draws from.
    /// </summary>
    public WeightedList<SpawnerData> FortressEnemies { get; }

    /// <summary>A structure's <c>spawn_overrides</c> entry for a category, or null where it names none.</summary>
    public StructureSpawnOverride? SpawnOverride(Identifier structure, MobCategory category) {
        return _structureOverrides.TryGetValue(structure, out Dictionary<MobCategory, StructureSpawnOverride>? byCategory)
            ? byCategory.GetValueOrDefault(category)
            : null;
    }

    /// <summary>The structures with any spawn override, the only ones <c>getMobsAt</c> can be changed by.</summary>
    public IReadOnlyCollection<Identifier> StructuresWithOverrides => _structureOverrides.Keys;

    /// <summary>A structure tag's members from the pack, nested tags expanded. Empty for one it lacks.</summary>
    public HashSet<Identifier> StructureTag(Identifier tag) {
        HashSet<Identifier> members = [];
        Expand(tag, members, []);
        return members;
    }

    private void Expand(Identifier tag, HashSet<Identifier> into, HashSet<Identifier> seen) {
        if (!seen.Add(tag) || !_structureTags.TryGetValue(tag, out string[]? values)) {
            return;
        }

        foreach (string value in values) {
            if (value.StartsWith('#')) {
                Expand(Identifier.Parse(value[1..]), into, seen);
            } else {
                into.Add(Identifier.Parse(value));
            }
        }
    }

    /// <summary>Whether the pack registers a structure by this id.</summary>
    public bool HasStructure(Identifier structure) => _structures.Contains(structure);

    /// <summary>An <c>enchantment_provider</c> from the pack, or null for one it lacks.</summary>
    public EnchantmentProvider? GetEnchantmentProvider(Identifier id) => _enchantmentProviders.GetValueOrDefault(id);

    /// <summary>
    /// A dimension type's <c>monster_spawn_light_level</c> and <c>monster_spawn_block_light_limit</c>,
    /// zero and zero for one the pack lacks.
    /// </summary>
    public (IIntProvider LightLevel, int BlockLightLimit) MonsterSpawnLight(Identifier dimensionType) {
        if (!_dimensionTypes.TryGetValue(dimensionType, out JsonDocument? document)) {
            return (new IntProviders.Constant(0), 0);
        }

        JsonElement root = document.RootElement;
        IIntProvider level = root.TryGetProperty("monster_spawn_light_level", out JsonElement light)
            ? ValueParser.ParseInt(light)
            : new IntProviders.Constant(0);
        int limit = root.TryGetProperty("monster_spawn_block_light_limit", out JsonElement block) ? block.GetInt32() : 0;
        return (level, limit);
    }

    private static void Read(IDatapackSource source, string registryPath, Dictionary<Identifier, JsonDocument> into) {
        foreach (DatapackEntry entry in source.Entries(registryPath)) {
            using Stream stream = source.Open(entry.Path);
            into[entry.Id] = JsonDocument.Parse(stream);
        }
    }

    /// <summary>
    /// A datapack registry's elements in the order <c>RegistryDataLoader</c> registers them, which is the
    /// order <c>listMatchingResources</c> hands them over in: sorted by <c>Identifier.compareTo</c>, which
    /// compares the path before the namespace.
    /// </summary>
    /// <remarks>
    /// The order is load bearing. <c>Registry.getRandom</c> and <c>Util.getRandomSafe</c> index into it, so
    /// two orders draw the same number and pick different sound variants.
    /// </remarks>
    private static IEnumerable<DatapackEntry> InRegistrationOrder(IDatapackSource source, string registryPath) {
        return source.Entries(registryPath)
            .GroupBy(entry => entry.Id).Select(group => group.Last())
            .OrderBy(entry => entry.Id.Key, StringComparer.Ordinal)
            .ThenBy(entry => entry.Id.Namespace, StringComparer.Ordinal);
    }

    private SpawnVariant ParseVariant(Identifier id, IDatapackSource source, string path) {
        using Stream stream = source.Open(path);
        using JsonDocument document = JsonDocument.Parse(stream);

        List<SpawnVariant.Selector> selectors = [];
        if (document.RootElement.TryGetProperty("spawn_conditions", out JsonElement conditions)) {
            foreach (JsonElement selector in conditions.EnumerateArray()) {
                SpawnCondition? condition = selector.TryGetProperty("condition", out JsonElement written)
                    ? SpawnCondition.Parse(written)
                    : null;
                selectors.Add(new SpawnVariant.Selector(condition, selector.GetProperty("priority").GetInt32()));
            }
        }

        return new SpawnVariant(id, selectors);
    }

    /// <summary>A variant registry's elements, in registration order. Empty for one the pack lacks.</summary>
    public IReadOnlyList<SpawnVariant> Variants(string registryPath) {
        return _variants.GetValueOrDefault(registryPath, []);
    }

    /// <summary>A sound variant registry's elements, in registration order.</summary>
    public IReadOnlyList<Identifier> SoundVariants(string registryPath) {
        return _soundVariants.GetValueOrDefault(registryPath, []);
    }

    /// <summary>What a biome spawns in a dimension, with both layers applied.</summary>
    public BiomeSpawns For(Identifier dimensionType, Identifier biome) {
        lock (_lock) {
            if (_spawns.TryGetValue((dimensionType, biome), out BiomeSpawns? existing)) {
                return existing;
            }

            MobSpawnSettings spawns = MobSpawnSettings.Empty;
            float probability = EnvironmentAttribute.GameplayCreatureWorldGenSpawnProbability.DefaultValue;

            foreach (JsonDocument? layer in new[] {
                         _dimensionTypes.GetValueOrDefault(dimensionType), _biomes.GetValueOrDefault(biome)
                     }) {
                if (layer == null || !layer.RootElement.TryGetProperty("attributes", out JsonElement attributes)) {
                    continue;
                }

                if (attributes.TryGetProperty(NaturalMobSpawns, out JsonElement natural)) {
                    spawns = ApplySpawns(spawns, natural);
                }

                if (attributes.TryGetProperty(CreatureProbability, out JsonElement chance)) {
                    probability = ApplyProbability(probability, chance);
                }
            }

            BiomeSpawns built = new(spawns,
                EnvironmentAttribute.GameplayCreatureWorldGenSpawnProbability.Sanitize(probability));
            _spawns[(dimensionType, biome)] = built;
            return built;
        }
    }

    /// <summary>
    /// One layer's <c>natural_mob_spawns</c>. The attribute's modifier library is <c>override</c> and
    /// <c>overlay</c>, and an entry with no modifier is an override.
    /// </summary>
    private MobSpawnSettings ApplySpawns(MobSpawnSettings subject, JsonElement entry) {
        if (entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("modifier", out JsonElement modifier)) {
            MobSpawnSettings argument = MobSpawnSettings.Parse(entry.GetProperty("argument"), _registry);
            return modifier.GetString() switch {
                "override" => argument,
                "overlay" => subject.Overlay(argument),
                var other => throw new FormatException($"natural_mob_spawns has no modifier \"{other}\".")
            };
        }

        return MobSpawnSettings.Parse(entry, _registry);
    }

    /// <summary>
    /// One layer's <c>creature_world_gen_spawn_probability</c>, through the float modifiers the
    /// protocol layer already evaluates for every other float attribute.
    /// </summary>
    private float ApplyProbability(float subject, JsonElement entry) {
        INbtTag tag = INbtTag.FromJson(new CompoundTagJson(CreatureProbability, entry).Text);
        EnvironmentAttributeMap map = EnvironmentAttributeMap.FromNbt(tag, _registry);
        return BakedAttributeMap.Of(map, _registry)
            .ApplyModifier(EnvironmentAttribute.GameplayCreatureWorldGenSpawnProbability, subject);
    }

    /// <summary>A one entry attributes object, as text for the NBT library's JSON reader.</summary>
    private readonly record struct CompoundTagJson(string Key, JsonElement Value) {
        public string Text => $"{{{JsonSerializer.Serialize(Key)}:{Value.GetRawText()}}}";
    }

    /// <summary>Whether a biome is in a biome tag, resolved once per registry and tag.</summary>
    public bool BiomeIn(Identifier tag, Identifier biome) {
        return TagSets.Of(_registry, _registry.Biomes.Tags, tag).Contains(biome);
    }
}

/// <summary>
/// <c>StructureSpawnOverride</c>: what a structure spawns in one category instead of the biome's list,
/// and whether a position has to be inside one of its pieces or anywhere in its box.
/// </summary>
public sealed record StructureSpawnOverride(bool ByPiece, WeightedList<SpawnerData> Spawns);

/// <summary>A biome's creature table and how often a chunk rolls on it.</summary>
public sealed record BiomeSpawns(MobSpawnSettings Spawns, float CreatureProbability);

/// <summary>
/// One element of a variant registry as <c>PriorityProvider</c> sees it: its id and its selectors.
/// </summary>
public sealed record SpawnVariant(Identifier Id, IReadOnlyList<SpawnVariant.Selector> Selectors) {
    /// <param name="Condition">Null for a selector with no condition, which always matches.</param>
    public sealed record Selector(SpawnCondition? Condition, int Priority);
}

/// <summary>
/// A variant's <c>SpawnCondition</c>: <c>minecraft:biome</c>, <c>minecraft:structure</c> (a piece of one of
/// the structures at the position) and <c>minecraft:moon_brightness</c>. Any other type is kept as a
/// condition that never matches rather than refused.
/// </summary>
public abstract record SpawnCondition {
    public abstract bool Test(SpawnContext context);

    public static SpawnCondition Parse(JsonElement element) {
        string type = element.GetProperty("type").GetString()!;
        return Identifier.Parse(type).Key switch {
            "biome" => new BiomeCondition(BiomeSet.Parse(element.GetProperty("biomes"))),
            "structure" => new StructureCondition(BiomeSet.Parse(element.GetProperty("structures"))),
            "moon_brightness" => new MoonBrightnessCondition(Bound(element.GetProperty("range"), "min"), Bound(element.GetProperty("range"), "max")),
            _ => new UnsupportedCondition(type)
        };
    }

    /// <summary>One end of a <c>MinMaxBounds.Doubles</c>, which a bare number sets both ends of.</summary>
    private static double? Bound(JsonElement range, string end) {
        if (range.ValueKind == JsonValueKind.Number) {
            return range.GetDouble();
        }

        return range.TryGetProperty(end, out JsonElement value) ? value.GetDouble() : null;
    }

    /// <summary><c>BiomeCheck</c>: whether the biome at the spawn position is in the set.</summary>
    public sealed record BiomeCondition(BiomeSet Biomes) : SpawnCondition {
        public override bool Test(SpawnContext context) => Biomes.Contains(context.Data, context.Biome);
    }

    /// <summary><c>StructureCheck</c>: <c>getStructureWithPieceAt</c> for the set is valid.</summary>
    public sealed record StructureCondition(BiomeSet Structures) : SpawnCondition {
        public override bool Test(SpawnContext context) {
            IReadOnlySet<Identifier> ids = Structures.Tag is { } tag ? context.Data.StructureTag(tag) : Structures.Ids.ToHashSet();
            return context.InStructure?.Invoke(ids) ?? false;
        }
    }

    /// <summary><c>MoonBrightnessCheck</c>: the brightness of the moon phase at the position, within the range.</summary>
    public sealed record MoonBrightnessCondition(double? Min, double? Max) : SpawnCondition {
        public override bool Test(SpawnContext context) {
            float brightness = context.MoonBrightness;
            return (Min is not { } min || brightness >= min) && (Max is not { } max || brightness <= max);
        }
    }

    public sealed record UnsupportedCondition(string Type) : SpawnCondition {
        public override bool Test(SpawnContext context) => false;
    }
}

/// <summary>What a spawn condition is asked about, vanilla's <c>SpawnContext</c>.</summary>
public readonly record struct SpawnContext(VanillaSpawnData Data, Identifier Biome) {
    /// <summary>Whether a piece of one of the structures is at the position; null where nothing can tell.</summary>
    public Func<IReadOnlySet<Identifier>, bool>? InStructure { get; init; }

    /// <summary>The moon's brightness at the position, which is full where no timeline sets a phase.</summary>
    public float MoonBrightness { get; init; } = 1.0f;
}

/// <summary>A <c>HolderSet&lt;Biome&gt;</c> as written: a tag, one id, or a list of ids.</summary>
public sealed record BiomeSet(Identifier? Tag, IReadOnlyList<Identifier> Ids) {
    public bool Contains(VanillaSpawnData data, Identifier biome) {
        return Tag is { } tag ? data.BiomeIn(tag, biome) : Ids.Contains(biome);
    }

    public static BiomeSet Parse(JsonElement element) {
        if (element.ValueKind == JsonValueKind.String) {
            string value = element.GetString()!;
            return value.StartsWith('#')
                ? new BiomeSet(Identifier.Parse(value[1..]), [])
                : new BiomeSet(null, [Identifier.Parse(value)]);
        }

        return new BiomeSet(null, element.EnumerateArray().Select(e => Identifier.Parse(e.GetString()!)).ToArray());
    }
}

/// <summary>A registry tag flattened to a set, once per registry and tag.</summary>
public static class TagSets {
    private static readonly ConditionalWeakTable<RegistryTagContainer, Dictionary<Identifier, HashSet<Identifier>>> Cache = new();

    public static HashSet<Identifier> Of(MinecraftRegistry registry, RegistryTagContainer tags, Identifier tag) {
        Dictionary<Identifier, HashSet<Identifier>> perContainer = Cache.GetOrCreateValue(tags);
        lock (perContainer) {
            if (!perContainer.TryGetValue(tag, out HashSet<Identifier>? set)) {
                set = tags.Contains(tag) ? [..tags.Tags[tag].GetValueIds(registry)] : [];
                perContainer[tag] = set;
            }

            return set;
        }
    }
}
