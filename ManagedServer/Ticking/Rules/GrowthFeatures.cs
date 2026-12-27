using System.Text.Json;
using ManagedServer.Terrain.Data;
using ManagedServer.Terrain.Features;
using Minecraft.Registry;
using Minecraft.Schemas;

namespace ManagedServer.Ticking.Rules;

/// <summary>
/// The worldgen features a growing block places, read off the datapack a server is given: the trees a
/// sapling grows into, the huge mushrooms, and the grass and flowers bone meal scatters. They are
/// content, so nothing here ships them.
/// </summary>
/// <remarks>
/// Resolved against the registry of the world asking, and through <see cref="VanillaFeatureData"/>'s
/// cache, so a server whose terrain generator already read the same pack does not read it twice.
/// </remarks>
public sealed class GrowthFeatures(IDatapackSource pack) {
    private static readonly Identifier BoneMealTag = "minecraft:can_spawn_from_bone_meal";

    private readonly Lock _lock = new();
    private IReadOnlySet<Identifier>? _boneMealTag;
    private readonly Dictionary<Identifier, IReadOnlyList<ConfiguredFeature>> _boneMeal = [];

    public IDatapackSource Pack => pack;

    private VanillaFeatureData Data(MinecraftRegistry registry) => VanillaFeatureData.Load(pack, registry);

    /// <summary>A configured feature, or null when the pack has none by that name or its type is not transcribed.</summary>
    public ConfiguredFeature? Configured(MinecraftRegistry registry, Identifier id) {
        try {
            return Data(registry).Feature(id);
        } catch (InvalidOperationException) {
            return null;
        }
    }

    /// <summary>A placed feature, or null as for <see cref="Configured"/>.</summary>
    public PlacedFeature? Placed(MinecraftRegistry registry, Identifier id) {
        try {
            return Data(registry).Placed(id);
        } catch (InvalidOperationException) {
            return null;
        }
    }

    /// <summary><c>BiomeGenerationSettings.getBoneMealFeatures</c> for a biome.</summary>
    public IReadOnlyList<ConfiguredFeature> BoneMealFeatures(MinecraftRegistry registry, Identifier biome) {
        lock (_lock) {
            if (_boneMeal.TryGetValue(biome, out IReadOnlyList<ConfiguredFeature>? known)) {
                return known;
            }

            _boneMealTag ??= ReadFeatureTag(BoneMealTag);
            IReadOnlyList<ConfiguredFeature> features = Data(registry).BoneMealFeatures(biome, _boneMealTag);
            _boneMeal[biome] = features;
            return features;
        }
    }

    /// <summary>A <c>worldgen/feature</c> tag, with any tag it names flattened into it.</summary>
    private IReadOnlySet<Identifier> ReadFeatureTag(Identifier tag) {
        Dictionary<Identifier, string> files = pack.Entries("tags/worldgen/feature")
            .ToDictionary(entry => entry.Id, entry => entry.Path);
        HashSet<Identifier> values = [];
        HashSet<Identifier> seen = [];
        Collect(tag);
        return values;

        void Collect(Identifier name) {
            if (!seen.Add(name) || !files.TryGetValue(name, out string? path)) {
                return;
            }

            using Stream stream = pack.Open(path);
            using JsonDocument document = JsonDocument.Parse(stream);
            foreach (JsonElement value in document.RootElement.GetProperty("values").EnumerateArray()) {
                string entry = value.ValueKind == JsonValueKind.Object
                    ? value.GetProperty("id").GetString()!
                    : value.GetString()!;
                if (entry.StartsWith('#')) {
                    Collect(Identifier.Parse(entry[1..]));
                } else {
                    values.Add(Identifier.Parse(entry));
                }
            }
        }
    }
}
