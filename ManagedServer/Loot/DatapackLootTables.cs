using System.Text.Json;
using ManagedServer.Terrain.Data;
using Minecraft.Data.Loot;
using Minecraft.Schemas;

namespace ManagedServer.Loot;

/// <summary>
/// One loot table by id from a datapack, for the tables outside <c>blocks/</c> that a block interaction
/// rolls: picking sweet berries, tilling rooted dirt. <see cref="DatapackBlockLoot"/> reads the block
/// tables in bulk; these are asked for one at a time by whatever needs them.
/// </summary>
public static class DatapackLootTables {
    /// <summary>The table, or null when the pack has none by that id.</summary>
    public static LootTable? Load(IDatapackSource source, Identifier id) {
        int slash = id.Key.LastIndexOf('/');
        string folder = slash < 0 ? "loot_table" : "loot_table/" + id.Key[..slash];
        Identifier name = new(id.Namespace, slash < 0 ? id.Key : id.Key[(slash + 1)..]);

        foreach (DatapackEntry entry in source.Entries(folder)) {
            if (entry.Id != name) {
                continue;
            }

            using Stream stream = source.Open(entry.Path);
            using JsonDocument document = JsonDocument.Parse(stream);
            return LootTableParser.Parse(document.RootElement, id.ToString(), LootReferences.Load(source));
        }

        return null;
    }
}
