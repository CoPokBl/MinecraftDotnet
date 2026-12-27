using ManagedServer.Interaction.Rules;
using ManagedServer.Loot;
using ManagedServer.Terrain.Data;
using Minecraft.Data.Generated;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Picking sweet berries off a bush and glow berries off cave vines with an empty click. The two
/// <c>harvest/</c> loot tables are read from <paramref name="pack"/> when the feature is registered.
/// </summary>
public class BerryPickingFeature(IDatapackSource pack) : ScopedFeature {
    public override void Register() {
        AddInteractionRule(new SweetBerryBushInteractionRule(
            DatapackLootTables.Load(pack, "minecraft:harvest/sweet_berry_bush")));

        Minecraft.Data.Loot.LootTable? caveVine = DatapackLootTables.Load(pack, "minecraft:harvest/cave_vine");
        AddInteractionRule(new CaveVinesInteractionRule(BlockClass.CaveVinesBlock, caveVine));
        AddInteractionRule(new CaveVinesInteractionRule(BlockClass.CaveVinesPlantBlock, caveVine));
    }
}
