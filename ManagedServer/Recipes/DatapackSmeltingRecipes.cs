using System.Text.Json;
using ManagedServer.Features.Impl;
using ManagedServer.Terrain.Data;
using Minecraft.Data.Components.Codecs;
using Minecraft.Data.Recipes;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace ManagedServer.Recipes;

/// <summary>
/// The <c>minecraft:smelting</c> recipes a <see cref="IDatapackSource"/> carries, for the one thing that
/// asks a furnace question without a furnace: <c>furnace_smelt</c> in a loot table.
/// </summary>
/// <remarks>
/// <c>RecipeManager.getRecipeFor</c> takes the first match in id order, path before namespace, so the
/// recipes are kept in <see cref="ICraftingRecipeSource.Order"/>. A recipe whose result cannot be built
/// is left out rather than failing the load, as <see cref="DatapackCraftingRecipes"/> declines one.
/// </remarks>
public sealed class DatapackSmeltingRecipes {
    private static readonly Dictionary<(IDatapackSource, MinecraftRegistry), DatapackSmeltingRecipes> Cache = new();
    private static readonly Lock CacheLock = new();

    private readonly (Identifier Id, Ingredient Input, ItemStack Result)[] _recipes;

    private DatapackSmeltingRecipes(IDatapackSource source, MinecraftRegistry registry) {
        List<(Identifier, Ingredient, ItemStack)> recipes = [];

        foreach (DatapackEntry entry in source.Entries("recipe")) {
            using Stream stream = source.Open(entry.Path);
            using JsonDocument document = JsonDocument.Parse(stream);
            JsonElement root = document.RootElement;

            if (!root.TryGetProperty("type", out JsonElement type) || type.GetString() != "minecraft:smelting") {
                continue;
            }

            try {
                recipes.Add((entry.Id, RecipeParser.ParseIngredient(root.GetProperty("ingredient"), entry.Id, registry),
                    RecipeParser.Result(root, entry.Id, registry)));
            }
            catch (UnportedComponentException) {
            }
        }

        recipes.Sort((left, right) => ICraftingRecipeSource.Order(left.Item1, right.Item1));
        _recipes = recipes.ToArray();
    }

    public static DatapackSmeltingRecipes Load(IDatapackSource source, MinecraftRegistry registry) {
        lock (CacheLock) {
            if (Cache.TryGetValue((source, registry), out DatapackSmeltingRecipes? existing)) {
                return existing;
            }

            DatapackSmeltingRecipes loaded = new(source, registry);
            Cache[(source, registry)] = loaded;
            return loaded;
        }
    }

    public int Count => _recipes.Length;

    /// <summary>What the first recipe accepting one of <paramref name="input"/> makes, or null.</summary>
    public ItemStack? Smelt(ItemStack input) {
        foreach ((Identifier _, Ingredient ingredient, ItemStack result) in _recipes) {
            if (ingredient.Test(input)) {
                return result;
            }
        }

        return null;
    }
}
