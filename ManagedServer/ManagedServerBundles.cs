using ManagedServer.Features;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Bundles;
using ManagedServer.Features.Impl;
using ManagedServer.Features.Passive;
using ManagedServer.Entities.Types;
using ManagedServer.Portals;
using ManagedServer.Terrain;
using ManagedServer.Terrain.Data;
using ManagedServer.Ticking;
using ManagedServer.Ticking.Rules;
using ManagedServer.Worlds;
using Minecraft.Data.GameTests;
using Minecraft.Schemas.Vec;
using BlockBreakingFeature = ManagedServer.Features.Basic.BlockBreakingFeature;

namespace ManagedServer;

public partial class ManagedMinecraftServer {
    // Has to be a computed property so that each call to BasicsBundle returns a new instance.
    // having the same feature instance in multiple servers can cause issues.
    public static FeatureBundle BasicsBundle => new(
        new ArmSwingFeature(),
        new PongFeature(),
        new BasicChatFeature(),
        new BlockPlacingFeature(),
        new PlayerCrouchFeature(),
        new PlayerSprintFeature(),
        new BlockBreakingFeature(),
        new InventoryClickFeature(),
        new DropItemsEventFeature(),
        new ConsumablesFeature(),
        new LoginProcedureFeature(),
        new SimpleTabListFeature(),
        new PlayerSkinLayersFeature(),
        new UseItemEventFeature(),
        new RightClickToEquipArmourFeature(),
        new CommandsFeature(),
        new InventoryClosingFeature(),
        new DialogFeature(),
        new AttributeModifiersFeature(true),
        new PlayerSwapItemFeature(),
        new DeathFeature(),
        new RespawnFeature(),
        new EffectsFeature()
    );

    /// <summary>
    /// Vanilla's block behaviour: what state a block goes down in and how it reacts to its
    /// neighbours. Stairs face away from you, slabs double, doors get a top half, fences connect,
    /// a ladder lets go of a wall that goes.
    /// <p/>
    /// Not part of <see cref="BasicsBundle"/>, on the same reasoning as <see cref="MobsBundle"/>:
    /// <see cref="BlockPlacingFeature"/> gives a player the ability to place a block, and what state
    /// it lands in is a separate choice. Without this every block places its default state, which is
    /// what vanilla does for a block whose class overrides nothing.
    /// <p/>
    /// For a subset, register <c>VanillaPlacementRulesFeature</c> directly with
    /// <c>VanillaPlacementRules.Only</c> or <c>Except</c> instead of taking this bundle.
    /// </summary>
    public static FeatureBundle BlockRulesBundle => new(
        new VanillaPlacementRulesFeature()
    );

    /// <summary>
    /// Vanilla's behaviour when a block is right clicked: doors, trapdoors and fence gates open,
    /// levers flip, buttons press, a lit candle goes out.
    /// <p/>
    /// Not part of <see cref="BasicsBundle"/>, on the same reasoning as <see cref="BlockRulesBundle"/>:
    /// the click sequence itself is core and always runs, and what each block does about being
    /// clicked is a separate choice. Without this every block is inert when clicked and the click
    /// falls through to the held item, which is what vanilla does for a block whose class overrides
    /// neither hook.
    /// <p/>
    /// For a subset, register <c>VanillaBlockInteractionsFeature</c> directly with
    /// <c>VanillaBlockInteractions.Only</c> or <c>Except</c> instead of taking this bundle.
    /// </summary>
    public static FeatureBundle BlockInteractionsBundle => new(
        new VanillaBlockInteractionsFeature()
    );

    /// <summary>
    /// Flowing water and lava, buckets that place and pick it up, and what standing in it does to an
    /// entity. Not part of <see cref="BasicsBundle"/>: a map full of water only starts moving once
    /// something simulates it, so which servers want that is theirs to say.
    /// </summary>
    public static FeatureBundle LiquidsBundle => new(
        new LiquidsFeature(),
        new BucketsFeature(),
        new LavaDamageFeature(),
        new WaterExtinguishesFireFeature()
    );

    /// <summary>
    /// Mobs that decide things for themselves. Not part of <see cref="BasicsBundle"/>: it changes what
    /// every mob in every world does, and it brings <see cref="PhysicsFeature"/> with it because a mob
    /// whose movement is never simulated cannot act on anything it decides.
    /// <p/>
    /// A game that wants the AI engine but its own behaviour registers <see cref="PhysicsFeature"/>
    /// alone and fills in each mob's goals itself; the engine is core and needs no feature.
    /// </summary>
    public static FeatureBundle MobsBundle => new(
        new PhysicsFeature(),
        new VanillaMobAiFeature()
    );

    /// <summary>
    /// Projectiles and what fires them: arrows, tridents and thrown items moving and hitting, stuck arrows
    /// picked up, a player's bow, and snowballs and eggs thrown. Each is its own feature, so a game that
    /// wants skeletons to shoot but players not to takes this <c>Without</c> <see cref="Features.Projectiles.BowFeature"/>.
    /// </summary>
    public static FeatureBundle ProjectilesBundle => new(
        new Features.Projectiles.ProjectilesFeature(),
        new Features.Projectiles.ArrowPickupFeature(),
        new Features.Projectiles.BowFeature(),
        new Features.Projectiles.ThrowablesFeature()
    );

    /// <summary>
    /// What the undead do beyond their goals: burning by day, a zombie drowning into a drowned and a husk
    /// into a zombie, a zombie villager's cure, reinforcements on hard, and a mob's equipment dropping on
    /// death. The goals themselves are <see cref="MobsBundle"/>'s; the world's difficulty is
    /// <see cref="World.Difficulty"/>.
    /// </summary>
    public static FeatureBundle UndeadBundle => new(
        new Features.Undead.SunBurnFeature(),
        new Features.Undead.ZombieConversionFeature(),
        new Features.Undead.ZombieVillagerCuringFeature(),
        new Features.Undead.ZombieReinforcementsFeature(),
        new Features.Undead.MobEquipmentDropsFeature()
    );

    /// <summary>
    /// Vanilla hunger: the food bar ticking down, regeneration from a full one and starvation from an
    /// empty one, eating, and every source of exhaustion. Not part of <see cref="BasicsBundle"/>, as a
    /// minigame rarely wants its players to starve. Each source is its own feature, so a game that wants
    /// hunger without, say, sprinting costing food takes this <c>Without</c> that one.
    /// </summary>
    public static FeatureBundle HungerBundle(Difficulty difficulty = Difficulty.Normal) => new(
        new HungerFeature(difficulty),
        new EatingFeature(),
        new MovementExhaustionFeature(),
        new JumpExhaustionFeature(),
        new MiningExhaustionFeature(),
        new AttackExhaustionFeature(),
        new DamageExhaustionFeature(),
        new HungerEffectFeature(),
        new SaturationEffectFeature()
    );

    /// <summary>
    /// Tools and weapons wearing out: mining a block wears the tool, landing a melee hit wears the
    /// weapon, and Mending spends absorbed experience on repairs. Not part of <see cref="BasicsBundle"/>,
    /// so a minigame's tools last unless it asks otherwise. Uses that wear their own item (a shield
    /// blocking, flint and steel lighting) do so in their own feature, and armour in
    /// <see cref="ArmourFeature.DamageArmour"/>, since each is a switch on a feature that already decides
    /// the use.
    /// </summary>
    public static FeatureBundle DurabilityBundle => new(
        new MiningDurabilityFeature(),
        new WeaponDurabilityFeature(),
        new MendingFeature()
    );

    /// <summary>
    /// Vanilla's portals between the three vanilla worlds: lighting a frame with flint and steel or a
    /// fire charge, nether portals between <paramref name="overworld"/> and <paramref name="nether"/>,
    /// eyes of ender in end portal frames, and end portals from either into <paramref name="end"/> and
    /// back out to the world spawn.
    /// <p/>
    /// A method rather than a property because it has to be told which worlds are which, which a
    /// property cannot be; it still builds fresh features on every call. Every feature in it can be
    /// registered on its own, and a server with other worlds builds its own links instead.
    /// </summary>
    public static FeatureBundle PortalsBundle(World overworld, World nether, World end, Func<WorldSpawn> worldSpawn,
        Func<Player, TeleportTransition>? playerRespawn = null) => new(
        new FlintAndSteelFeature(),
        new FireChargeFeature(),
        new NetherPortalFeature(new NetherPortalLink(overworld, nether)),
        new EnderEyeFeature(),
        new EndPortalFeature(end, [overworld, nether], worldSpawn, playerRespawn)
    );

    /// <summary>
    /// Vanilla's farm animals and what a dead mob leaves: death loot and experience, feeding and
    /// breeding, babies growing up, milking, shearing and eggs, and spawn eggs. Register it after
    /// <see cref="MobsBundle"/>, whose physics the ticking features here follow, as vanilla runs them
    /// after <c>super.aiStep()</c>.
    /// <p/>
    /// A method because the tables come from a datapack the consumer supplies, and nothing here ships
    /// one. <paramref name="recipes"/> decides a lamb's colour from its parents' dyes; without it the
    /// lamb takes one parent's.
    /// </summary>
    public static FeatureBundle AnimalsBundle(IEntityLootSource loot, ICraftingRecipeSource? recipes = null) => new(
        new MobLootFeature(loot),
        new MobExperienceFeature(),
        new MobAgeingFeature(),
        new AnimalBreedingFeature(recipes),
        new CowMilkingFeature(),
        new SheepShearingFeature(loot),
        new ChickenEggFeature(loot),
        new SpawnEggFeature()
    );

    /// <summary>
    /// What the passive mobs beyond the farm animals do outside their AI: taming and ordering pets, a water
    /// creature drowning in air, a pufferfish puffing and stinging, a squid inking, and a mooshroom's stew and
    /// shearing. Register it before <see cref="AnimalsBundle"/>, so a pet's own use of an item comes ahead of
    /// feeding it into love. A method because the shearing loot comes from the consumer's datapack.
    /// </summary>
    public static FeatureBundle PassiveMobsBundle(IEntityLootSource loot) => new(
        new PetsFeature(),
        new MooshroomFeature(loot),
        new WaterCreatureAirFeature(),
        new PufferfishFeature(),
        new SquidInkFeature()
    );

    /// <summary>
    /// Growing food and wood: crops, stems, cane, cactus, berries, cocoa, nether wart, bamboo, kelp,
    /// mushrooms and saplings growing on block ticks, farmland wetting, drying and being trampled, leaves
    /// decaying and grass spreading, bone meal, picking berries, and tools transforming the block they are
    /// used on, which is how a hoe tills. Each is its own feature and each vanilla class its own rule.
    /// <p/>
    /// A method because the trees, huge mushrooms, flowers and harvest tables are content, read from
    /// <paramref name="pack"/>; it still builds fresh features on every call.
    /// </summary>
    public static FeatureBundle FarmingBundle(IDatapackSource pack) {
        GrowthFeatures features = new(pack);
        return new FeatureBundle(
            new VanillaBlockTicksFeature(VanillaBlockTicks.All(features)),
            new VanillaBonemealRulesFeature(VanillaBonemealRules.All(features)),
            new BoneMealFeature(),
            new BlockTransformFeature(pack),
            new FarmlandTrampleFeature(),
            new BerryPickingFeature(pack)
        );
    }

    /// <summary>
    /// What lights things that explode: TNT by flint and steel, fire charge, explosion and breaking an
    /// unstable one, a creeper by flint and steel or fire charge, and an end crystal by a hit. The explosion
    /// itself is core, and a creeper swells on its own goals from <see cref="MobsBundle"/>; what an exploded block drops comes
    /// from <c>BlockDropsFeature</c>.
    /// </summary>
    public static FeatureBundle ExplosivesBundle => new(
        new TntFeature(),
        new CreeperIgnitionFeature(),
        new EndCrystalFeature()
    );

    /// <summary>
    /// Vanilla's ongoing spawning and despawning for one world: hostile mobs in the dark, creatures every
    /// 400 ticks, ambient and water mobs, the caps per player, and far or idle mobs going away. Register
    /// it on the <see cref="World"/>, not the server: both features are world scoped.
    /// <p/>
    /// A method because the spawn tables come from <paramref name="generator"/>'s datapack. The world
    /// spawn, when this is its dimension, keeps spawns 24 blocks away from it.
    /// </summary>
    public static FeatureBundle NaturalSpawningBundle(VanillaTerrainGenerator generator, Difficulty difficulty,
        Func<Vec3<int>?>? worldSpawn = null) => new(
        new NaturalSpawningFeature(generator, difficulty, worldSpawn),
        new MobDespawnFeature(difficulty)
    );

    public static FeatureBundle BasicsWithMojangAuthBundle => BasicsBundle
            .Replace(new LoginProcedureFeature(true, true))
            .With(new MojangAuthenticationFeature());

    /// <summary>
    /// The basics bundle but with connection encryption disabled because
    /// velocity does not support it.
    /// </summary>
    public static FeatureBundle BasicsWithProxySupport => BasicsBundle
            .Replace(new LoginProcedureFeature(false));
    
    public static ManagedMinecraftServer New(params FeatureBundle[] bundle) {
        ManagedMinecraftServer server = new();
        server.AddFeatures(bundle);
        return server;
    }
}
