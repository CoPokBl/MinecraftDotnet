using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace ManagedServer.Spawning;

/// <summary>What <c>MobCategory</c> holds for each category: its cap, and how far its mobs despawn.</summary>
public static class MobCategories {
    /// <summary><c>getMaxInstancesPerChunk</c>, the cap per 289 chunks and per player. Misc has none.</summary>
    public static int Max(this MobCategory category) => category switch {
        MobCategory.Monster => 70,
        MobCategory.Creature => 10,
        MobCategory.Ambient => 15,
        MobCategory.Axolotls => 5,
        MobCategory.UndergroundWaterCreature => 5,
        MobCategory.WaterCreature => 5,
        MobCategory.WaterAmbient => 20,
        _ => -1
    };

    /// <summary><c>isFriendly</c>: spawned even when the level does not spawn enemies.</summary>
    public static bool IsFriendly(this MobCategory category) => category != MobCategory.Monster;

    /// <summary><c>isPersistent</c>: spawned only on the tick every 400 that spawns persistent categories.</summary>
    public static bool IsPersistent(this MobCategory category) => category is MobCategory.Creature or MobCategory.Misc;

    /// <summary><c>getDespawnDistance</c>: past this a mob that may despawn is removed at once.</summary>
    public static int DespawnDistance(this MobCategory category) => category == MobCategory.WaterAmbient ? 64 : 128;

    /// <summary><c>getNoDespawnDistance</c>: inside this a mob never despawns, and its idle time is reset.</summary>
    public static int NoDespawnDistance(this MobCategory category) => 32;

    /// <summary>
    /// <c>NaturalSpawner.SPAWNING_CATEGORIES</c>: every category but misc, in declaration order, which is
    /// the order a chunk is spawned in.
    /// </summary>
    public static readonly MobCategory[] Spawning = [
        MobCategory.Monster, MobCategory.Creature, MobCategory.Ambient, MobCategory.Axolotls,
        MobCategory.UndergroundWaterCreature, MobCategory.WaterCreature, MobCategory.WaterAmbient
    ];
}

/// <summary>
/// The spawning facts <c>EntityType.Builder</c> records per type: its category, whether it may exist on
/// peaceful, whether it is kept when spawned beyond its category's despawn distance, whether it can be
/// summoned, and how much bigger the box it is spawned against is than the type itself.
/// </summary>
/// <remarks>
/// A type not listed is misc, allowed on peaceful, summonable and at scale one. A builder starts
/// <c>canSpawnFarFromPlayer</c> true for the creature and misc categories, so only the monsters that
/// set it are named for it. <c>Conformance/naturalspawning.sh</c> writes every type's facts out of the
/// jar and <c>NaturalSpawningConformanceTest</c> holds this table to them.
/// </remarks>
public static class SpawnFacts {
    private sealed record Facts(MobCategory Category, bool NotInPeaceful = false, bool FarFromPlayer = false, float SpawnScale = 1.0f);

    private static readonly Dictionary<Identifier, Facts> Table = Build();

    private static Dictionary<Identifier, Facts> Build() {
        Dictionary<Identifier, Facts> table = [];

        foreach (IEntityType type in new IEntityType[] {
                     EntityType.Allay, EntityType.Armadillo, EntityType.Bee, EntityType.Camel, EntityType.Cat,
                     EntityType.Chicken, EntityType.Cow, EntityType.Donkey, EntityType.Fox, EntityType.Frog,
                     EntityType.HappyGhast, EntityType.Goat, EntityType.Horse, EntityType.Llama, EntityType.Mooshroom,
                     EntityType.Mule, EntityType.Ocelot, EntityType.Panda, EntityType.Parrot, EntityType.Pig,
                     EntityType.PolarBear, EntityType.Rabbit, EntityType.Sheep, EntityType.SkeletonHorse,
                     EntityType.Sniffer, EntityType.Strider, EntityType.Tadpole, EntityType.TraderLlama,
                     EntityType.Turtle, EntityType.WanderingTrader, EntityType.Wolf
                 }) {
            table[type.Identifier] = new Facts(MobCategory.Creature, FarFromPlayer: true);
        }

        foreach (IEntityType type in new IEntityType[] {
                     EntityType.Blaze, EntityType.Bogged, EntityType.Breeze, EntityType.CaveSpider, EntityType.Creaking,
                     EntityType.Creeper, EntityType.Drowned, EntityType.ElderGuardian, EntityType.Enderman,
                     EntityType.Endermite, EntityType.Evoker, EntityType.Ghast, EntityType.Giant, EntityType.Guardian,
                     EntityType.Hoglin, EntityType.Husk, EntityType.Illusioner, EntityType.Parched, EntityType.Phantom,
                     EntityType.PiglinBrute, EntityType.Ravager, EntityType.Silverfish, EntityType.Skeleton,
                     EntityType.Spider, EntityType.Stray, EntityType.Vex, EntityType.Vindicator, EntityType.Warden,
                     EntityType.Witch, EntityType.Wither, EntityType.WitherSkeleton, EntityType.Zoglin, EntityType.Zombie,
                     EntityType.ZombieVillager, EntityType.ZombifiedPiglin
                 }) {
            table[type.Identifier] = new Facts(MobCategory.Monster, NotInPeaceful: true);
        }

        foreach (IEntityType type in new IEntityType[] {
                     EntityType.CamelHusk, EntityType.EnderDragon, EntityType.Piglin, EntityType.ZombieHorse,
                     EntityType.ZombieNautilus
                 }) {
            table[type.Identifier] = new Facts(MobCategory.Monster);
        }

        table[EntityType.MagmaCube.Identifier] = new Facts(MobCategory.Monster, NotInPeaceful: true, SpawnScale: 4.0f);
        table[EntityType.Slime.Identifier] = new Facts(MobCategory.Monster, NotInPeaceful: true, SpawnScale: 4.0f);
        table[EntityType.SulfurCube.Identifier] = new Facts(MobCategory.Monster, SpawnScale: 2.0f);
        table[EntityType.Pillager.Identifier] = new Facts(MobCategory.Monster, NotInPeaceful: true, FarFromPlayer: true);
        table[EntityType.Shulker.Identifier] = new Facts(MobCategory.Monster, FarFromPlayer: true);

        table[EntityType.Axolotl.Identifier] = new Facts(MobCategory.Axolotls);
        table[EntityType.Bat.Identifier] = new Facts(MobCategory.Ambient);
        table[EntityType.GlowSquid.Identifier] = new Facts(MobCategory.UndergroundWaterCreature);
        foreach (IEntityType type in new IEntityType[] { EntityType.Dolphin, EntityType.Nautilus, EntityType.Squid }) {
            table[type.Identifier] = new Facts(MobCategory.WaterCreature);
        }

        foreach (IEntityType type in new IEntityType[] { EntityType.Cod, EntityType.Pufferfish, EntityType.Salmon, EntityType.TropicalFish }) {
            table[type.Identifier] = new Facts(MobCategory.WaterAmbient);
        }

        return table;
    }

    private static readonly Facts Misc = new(MobCategory.Misc, FarFromPlayer: true);

    private static Facts Of(IEntityType type) => Table.GetValueOrDefault(type.Identifier, Misc);

    /// <summary><c>EntityType.getCategory</c>.</summary>
    public static MobCategory Category(this IEntityType type) => Of(type).Category;

    /// <summary><c>EntityType.isAllowedInPeaceful</c>, which is also <c>Mob.shouldDespawnInPeaceful</c>'s negation.</summary>
    public static bool IsAllowedInPeaceful(this IEntityType type) => !Of(type).NotInPeaceful;

    /// <summary><c>EntityType.canSpawnFarFromPlayer</c>.</summary>
    public static bool CanSpawnFarFromPlayer(this IEntityType type) => Of(type).FarFromPlayer;

    /// <summary><c>EntityType.canSummon</c>: false only for a player and a fishing bobber.</summary>
    public static bool CanSummon(this IEntityType type) {
        return type.Identifier != EntityType.Player.Identifier && type.Identifier != EntityType.FishingBobber.Identifier;
    }

    /// <summary><c>EntityType.spawnDimensionsScale</c>.</summary>
    public static float SpawnDimensionsScale(this IEntityType type) => Of(type).SpawnScale;
}
