using System.Text.Json;
using ManagedServer.Features.Impl;
using ManagedServer.Recipes;
using ManagedServer.Terrain.Data;
using Minecraft.Data.Entities;
using Minecraft.Data.Loot;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace ManagedServer.Loot;

/// <summary>
/// Every entity loot table a <see cref="IDatapackSource"/> carries, the shearing tables and the
/// <c>gameplay</c> gifts (a chicken's egg), read rather than generated for the reason
/// <see cref="DatapackBlockLoot"/> gives, with the same source's smelting recipes for
/// <c>furnace_smelt</c>.
/// </summary>
/// <remarks>
/// <b>A table this build cannot read is declined by name rather than failing the load</b>, which is the
/// one place this differs from the block tables. Entity tables reach for state of entities with no port
/// here (a raid captain), and refusing the vanilla pack over the pillager would cost every cow its
/// beef. A declined table drops nothing, never a guess, and <see cref="Declined"/> says which and why.
/// Inside a table the parser is as strict as ever.
/// <p/>
/// A type's table is <c>entities/</c> plus its id's path, which is how
/// <c>EntityType.Builder.build</c> names <c>getDefaultLootTable</c>; a type built with
/// <c>noLootTable</c> has no file under that name, so it reads as having no table either way.
/// </remarks>
public sealed class DatapackEntityLoot : IEntityLootSource {
    private static readonly Dictionary<(IDatapackSource, MinecraftRegistry), DatapackEntityLoot> Cache = new();
    private static readonly Lock CacheLock = new();

    private readonly Dictionary<Identifier, LootTable> _byId = [];
    private readonly Dictionary<Identifier, string> _declined = [];
    private readonly DatapackSmeltingRecipes _smelting;

    private DatapackEntityLoot(IDatapackSource source, MinecraftRegistry registry) {
        LootReferences references = LootReferences.Load(source);

        Read(source, references, registry, "entities", "minecraft:entity");
        Read(source, references, registry, "shearing", "minecraft:shearing");
        Read(source, references, registry, "gameplay", "minecraft:gift");

        if (_byId.Count == 0) {
            throw new InvalidOperationException(
                $"\"{source.Describe()}\" carries no entity loot tables: it has no "
                + "data/<namespace>/loot_table/entities.");
        }

        _smelting = DatapackSmeltingRecipes.Load(source, registry);
    }

    /// <summary>
    /// One folder of tables. <c>gameplay</c> mixes types (fishing, gifts, a sniffer's digging), so a
    /// table of another type than the one asked for is not this source's to read and is passed over.
    /// </summary>
    private void Read(IDatapackSource source, LootReferences references, MinecraftRegistry registry, string folder,
        string type) {

        foreach (DatapackEntry entry in source.Entries("loot_table/" + folder)) {
            using Stream stream = source.Open(entry.Path);
            using JsonDocument document = JsonDocument.Parse(stream);

            if (!document.RootElement.TryGetProperty("type", out JsonElement declared) || declared.GetString() != type) {
                continue;
            }

            Identifier id = new(entry.Id.Namespace, folder + "/" + entry.Id.Key);

            try {
                _byId[id] = LootTableParser.ParseEntity(document.RootElement, id.ToString(), references, registry, type);
            }
            catch (UnportedLootException e) {
                _declined[id] = e.Message;
            }
        }
    }

    /// <summary>The tables in a source, parsed once per registry and shared.</summary>
    public static DatapackEntityLoot Load(IDatapackSource source, MinecraftRegistry registry) {
        lock (CacheLock) {
            if (Cache.TryGetValue((source, registry), out DatapackEntityLoot? existing)) {
                return existing;
            }

            DatapackEntityLoot loaded = new(source, registry);
            Cache[(source, registry)] = loaded;
            return loaded;
        }
    }

    public IReadOnlyDictionary<Identifier, LootTable> ById => _byId;

    /// <summary>Every table this build could not read, with what stopped it.</summary>
    public IReadOnlyDictionary<Identifier, string> Declined => _declined;

    public static Identifier TableId(IEntityType type) {
        return new Identifier(type.Identifier.Namespace, "entities/" + type.Identifier.Key);
    }

    public LootTable? TableFor(IEntityType type) {
        return Table(TableId(type));
    }

    public LootTable? Table(Identifier id) {
        return _byId.GetValueOrDefault(id);
    }

    public ItemStack? Smelt(ItemStack stack) {
        return _smelting.Smelt(stack);
    }
}
