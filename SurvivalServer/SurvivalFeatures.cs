using ManagedServer;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Bundles;
using ManagedServer.Features.Impl;
using ManagedServer.Loot;
using ManagedServer.Recipes;

namespace SurvivalServer;

/// <summary>
/// Every server wide vanilla behaviour the framework has. The per world ones, fluid flow and saving,
/// are added in <see cref="Program"/> because their settings differ by dimension.
/// </summary>
/// <remarks>
/// A computed property for the same reason the framework's bundles are: a feature instance belongs to
/// one server.
/// </remarks>
public static class SurvivalFeatures {
    public static FeatureBundle Server(bool onlineMode, DatapackBlockLoot loot, DatapackCraftingRecipes recipes,
        DatapackEntityLoot entityLoot) {
        FeatureBundle basics = onlineMode
            ? ManagedMinecraftServer.BasicsWithMojangAuthBundle
            : ManagedMinecraftServer.BasicsBundle;

        return basics
            // Respawning where you died; WorldSpawnFeature brings players back to spawn instead.
            .Without<RespawnFeature>()
            .With(ManagedMinecraftServer.BlockRulesBundle)
            .With(ManagedMinecraftServer.BlockInteractionsBundle)
            .With(ManagedMinecraftServer.MobsBundle)
            .With(new FeatureBundle(
                // Fluids, without LiquidsFeature, whose lava speed is per dimension.
                new BucketsFeature(),
                new LavaDamageFeature(),
                new WaterExtinguishesFireFeature(),

                // Breaking a block and what comes out of it.
                new BlockDropsFeature(loot),
                new BlockExperienceFeature(),
                new ExperiencePickupFeature(),

                // Items on the floor.
                new DropItemsOnGroundFeature(),
                new ItemPickupFeature(),
                new ItemEntityFeature(),

                new CraftingFeature(recipes),

                // The damage pipeline's vanilla stages.
                new FallDamageFeature(),
                new ArmourFeature { DamageArmour = true },
                new ProtectionFeature(),
                new ResistanceFeature(),
                new FireResistanceFeature(),
                new ShieldFeature(),

                // Not vanilla melee: a flat amount per hit and a fixed knockback, with no attack
                // strength, weapon damage, crits or sweep. It is the only melee the framework has, and
                // one heart a hit is a bare hand's.
                new SimpleCombatFeature(damage: 1f),

                new ArmourSlotEnforcementFeature(),
                new ItemCooldownsFeature(),
                new TradingFeature()
            ))
            .With(ManagedMinecraftServer.PassiveMobsBundle(entityLoot))
            .With(ManagedMinecraftServer.AnimalsBundle(entityLoot, recipes))
            .With(ManagedMinecraftServer.ProjectilesBundle)
            .With(ManagedMinecraftServer.UndeadBundle);
    }
}
