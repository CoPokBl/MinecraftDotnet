using ManagedServer.Features;
using ManagedServer.Features.Bundles;
using ManagedServer.Features.Impl;
using ManagedServer.Features.Monsters;
using Minecraft.Data.GameTests;

namespace ManagedServer;

public partial class ManagedMinecraftServer {
    /// <summary>
    /// What the spiders, the enderman, the cube mobs, the silverfish and the endermite do beyond their
    /// goals: poison, teleporting, water hurting an enderman, forgetting a dead player, splitting, contact
    /// damage, an endermite's lifespan and a silverfish out of a broken infested block. Each is its own
    /// feature, so a game that wants slimes that do not split takes this <c>Without</c> that one.
    /// <p/>
    /// Their goals are in <see cref="MobsBundle"/>'s AI table. Register this after it: the tick rules
    /// here come after the physics step, where vanilla has them. With <paramref name="blockLoot"/> a dead
    /// enderman also drops the block it carried.
    /// </summary>
    public static FeatureBundle HostileMobsBundle(Difficulty difficulty = Difficulty.Normal,
        IBlockLootSource? blockLoot = null) => new([
        ..blockLoot != null ? [new EndermanCarriedBlockDropFeature(blockLoot)] : Array.Empty<ScopedFeature>(),
        new CaveSpiderPoisonFeature(difficulty),
        new EndermanTeleportFeature(),
        new WaterSensitivityFeature(),
        new NeutralMobForgivenessFeature(),
        new SlimeSplitFeature(),
        new CubeMobContactDamageFeature(),
        new EndermiteLifetimeFeature(),
        new InfestedBlockFeature()
    ]);
}
