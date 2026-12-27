using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Impl;
using ManagedServer.Interaction;
using ManagedServer.Loot;
using ManagedServer.Testing.Terrain;
using ManagedServer.Ticking;
using ManagedServer.Ticking.Rules;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Ticking;

/// <summary>
/// The features a farm is made of, end to end through a real world: a hoe, bone meal, a sapling becoming
/// a tree, berries, trampling and leaf decay. The arithmetic of each growth rule is
/// <see cref="GrowthConformanceTest"/>'s; this is that the pieces are connected.
/// </summary>
[TestFixture]
public class FarmingFeaturesTest {
    private static readonly Vec3<int> Origin = GrowthScene.Origin;

    private static (GrowthScene Scene, Player Player) Farm(params Features.ScopedFeature[] features) {
        GrowthScene scene = new(VanillaPack.Source);
        foreach (Features.ScopedFeature feature in features) {
            scene.Server.FeatureHandler.AddFeature(feature);
        }

        return (scene, scene.AddPlayer());
    }

    private static InteractionResult Click(GrowthScene scene, Player player, ItemStack item, Vec3<int> pos, BlockFace face) {
        player.SetItemInHand(Hand.MainHand, item);
        BlockHit hit = new(pos, face, new Vec3<double>(pos.X + 0.5, pos.Y + 1.0, pos.Z + 0.5), false);
        return BlockInteraction.UseItemOn(player, scene.World, item, Hand.MainHand, hit);
    }

    [Test]
    public void AHoeTillsDirtIntoFarmlandFromAboveOnly() {
        (GrowthScene scene, Player player) = Farm(new BlockTransformFeature(VanillaPack.Source));
        scene.Put(Origin, Block.GrassBlock);
        scene.Put(Origin.Offset(1, 0, 0), Block.CoarseDirt);
        scene.Put(Origin.Offset(2, 0, 0), Block.Dirt);
        scene.Put(Origin.Offset(2, 1, 0), Block.Stone);

        Assert.That(Click(scene, player, new ItemStack(Item.IronHoe), Origin, BlockFace.NegY).ConsumesAction, Is.False);
        Assert.That(scene.World.GetBlock(Origin).Identifier, Is.EqualTo(Block.GrassBlock.Identifier));

        Assert.That(Click(scene, player, new ItemStack(Item.IronHoe), Origin, BlockFace.PosY).ConsumesAction, Is.True);
        Assert.That(scene.World.GetBlock(Origin), Is.EqualTo(Block.Farmland));

        Click(scene, player, new ItemStack(Item.IronHoe), Origin.Offset(1, 0, 0), BlockFace.PosY);
        Assert.That(scene.World.GetBlock(Origin.Offset(1, 0, 0)).Identifier, Is.EqualTo(Block.Dirt.Identifier));

        Assert.That(Click(scene, player, new ItemStack(Item.IronHoe), Origin.Offset(2, 0, 0), BlockFace.PosY).ConsumesAction,
            Is.False, "something on top stops it");
        Assert.That(player.HeldItem.Type.Identifier, Is.EqualTo(Item.IronHoe.Identifier), "a tool is not used up");
    }

    [Test]
    public void TillingRootedDirtDropsItsRootsFromTheClickedFace() {
        (GrowthScene scene, Player player) = Farm(new BlockTransformFeature(VanillaPack.Source));
        scene.Put(Origin, Block.RootedDirt);

        Click(scene, player, new ItemStack(Item.WoodenHoe), Origin, BlockFace.PosX);

        Assert.That(scene.World.GetBlock(Origin).Identifier, Is.EqualTo(Block.Dirt.Identifier));
        ItemEntity roots = scene.World.Entities.GetEntities().OfType<ItemEntity>().Single();
        Assert.That(roots.Item!.Type.Identifier, Is.EqualTo(Item.HangingRoots.Identifier));
        Assert.That(roots.Position.X, Is.GreaterThan(Origin.X + 1.0), "out of the east face");
    }

    [Test]
    public void BoneMealGrowsWheatAndIsUsedUp() {
        (GrowthScene scene, Player player) = Farm(new BoneMealFeature());
        scene.Put(Origin.Below(), Block.Farmland);
        scene.Put(Origin, Block.Wheat);

        InteractionResult result = Click(scene, player, new ItemStack(Item.BoneMeal, 3), Origin, BlockFace.PosY);

        Assert.That(result.ConsumesAction, Is.True);
        Assert.That(((IAged)scene.World.GetBlock(Origin)).Age, Is.InRange(2, 5));
        Assert.That(player.HeldItem.Count, Is.EqualTo(2));
    }

    [Test]
    public void BoneMealOnGrownWheatDoesNothingAndKeepsTheItem() {
        (GrowthScene scene, Player player) = Farm(new BoneMealFeature());
        scene.Put(Origin.Below(), Block.Farmland);
        scene.Put(Origin, Block.Wheat.WithAge(7));

        InteractionResult result = Click(scene, player, new ItemStack(Item.BoneMeal, 3), Origin, BlockFace.PosY);

        Assert.That(result.ConsumesAction, Is.False);
        Assert.That(player.HeldItem.Count, Is.EqualTo(3));
    }

    [Test]
    public void BoneMealOnGrassScattersGrassAndFlowers() {
        (GrowthScene scene, Player player) = Farm(new BoneMealFeature());
        for (int x = -4; x <= 4; x++) {
            for (int z = -4; z <= 4; z++) {
                scene.Put(Origin.Offset(x, 0, z), Block.GrassBlock);
            }
        }

        scene.World.Random = new LegacyRandomSource(42);
        Click(scene, player, new ItemStack(Item.BoneMeal), Origin, BlockFace.PosY);

        int plants = 0;
        for (int x = -4; x <= 4; x++) {
            for (int z = -4; z <= 4; z++) {
                if (!scene.World.GetBlock(Origin.Offset(x, 1, z)).Air) {
                    plants++;
                }
            }
        }

        Assert.That(plants, Is.GreaterThan(10));
    }

    [Test]
    public void ASaplingGrowsIntoATree() {
        (GrowthScene scene, Player _) = Farm();
        for (int x = -3; x <= 3; x++) {
            for (int z = -3; z <= 3; z++) {
                scene.Put(Origin.Offset(x, -1, z), Block.GrassBlock);
            }
        }

        scene.Put(Origin, Block.OakSapling);
        SaplingTickRule rule = (SaplingTickRule)scene.TickRule(Block.OakSapling)!;
        scene.World.Random = new LegacyRandomSource(7);

        rule.AdvanceTree(scene.World, Origin, scene.World.GetBlock(Origin), scene.World.Random);
        Assert.That(((IStaged)scene.World.GetBlock(Origin)).Stage, Is.EqualTo(1));

        rule.AdvanceTree(scene.World, Origin, scene.World.GetBlock(Origin), scene.World.Random);
        Assert.That(scene.World.GetBlock(Origin).Identifier, Is.EqualTo(Block.OakLog.Identifier));
        int leaves = 0;
        for (int x = -3; x <= 3; x++) {
            for (int z = -3; z <= 3; z++) {
                for (int y = 1; y <= 8; y++) {
                    if (scene.World.GetBlock(Origin.Offset(x, y, z)).Identifier == Block.OakLeaves.Identifier) {
                        leaves++;
                    }
                }
            }
        }

        Assert.That(leaves, Is.GreaterThan(20));
    }

    [Test]
    public void FourDarkOakSaplingsGrowOneTreeAndOneAloneDoesNot() {
        (GrowthScene scene, Player _) = Farm();
        for (int x = -4; x <= 4; x++) {
            for (int z = -4; z <= 4; z++) {
                scene.Put(Origin.Offset(x, -1, z), Block.GrassBlock);
            }
        }

        scene.Put(Origin, Block.DarkOakSapling.WithStage(1));
        SaplingTickRule rule = (SaplingTickRule)scene.TickRule(Block.DarkOakSapling)!;
        rule.AdvanceTree(scene.World, Origin, scene.World.GetBlock(Origin), new LegacyRandomSource(3));
        Assert.That(scene.World.GetBlock(Origin).Identifier, Is.EqualTo(Block.DarkOakSapling.Identifier));

        scene.Put(Origin.Offset(1, 0, 0), Block.DarkOakSapling);
        scene.Put(Origin.Offset(0, 0, 1), Block.DarkOakSapling);
        scene.Put(Origin.Offset(1, 0, 1), Block.DarkOakSapling);
        rule.AdvanceTree(scene.World, Origin, scene.World.GetBlock(Origin), new LegacyRandomSource(3));

        int logs = 0;
        for (int x = 0; x <= 1; x++) {
            for (int z = 0; z <= 1; z++) {
                if (scene.World.GetBlock(Origin.Offset(x, 0, z)).Identifier == Block.DarkOakLog.Identifier) {
                    logs++;
                }
            }
        }

        Assert.That(logs, Is.EqualTo(4), "a two by two trunk where the saplings were");
    }

    [Test]
    public void BoneMealGrowsAMushroomIntoAHugeOne() {
        (GrowthScene scene, Player _) = Farm();
        for (int x = -3; x <= 3; x++) {
            for (int z = -3; z <= 3; z++) {
                scene.Put(Origin.Offset(x, -1, z), Block.Mycelium);
            }
        }

        scene.Put(Origin, Block.RedMushroom);
        IBonemealableRule rule = scene.BonemealRule(Block.RedMushroom)!;
        Assert.That(rule.IsValidBonemealTarget(Block.RedMushroom, scene.World, Origin), Is.True);

        rule.PerformBonemeal(Block.RedMushroom, scene.World, Origin, new LegacyRandomSource(5));

        Assert.That(scene.World.GetBlock(Origin).Identifier, Is.EqualTo(Block.MushroomStem.Identifier));
        int caps = 0;
        for (int x = -3; x <= 3; x++) {
            for (int z = -3; z <= 3; z++) {
                for (int y = 1; y <= 13; y++) {
                    if (scene.World.GetBlock(Origin.Offset(x, y, z)).Identifier == Block.RedMushroomBlock.Identifier) {
                        caps++;
                    }
                }
            }
        }

        Assert.That(caps, Is.GreaterThan(10));
    }

    [Test]
    public void PickingARipeBushDropsBerriesAndTakesItBackToTheSecondStage() {
        (GrowthScene scene, Player player) = Farm(new VanillaBlockInteractionsFeature(), new BerryPickingFeature(VanillaPack.Source));
        scene.Put(Origin.Below(), Block.GrassBlock);
        scene.Put(Origin, Block.SweetBerryBush.WithAge(3));

        InteractionResult result = Click(scene, player, ItemStack.Air, Origin, BlockFace.PosY);

        Assert.That(result.ConsumesAction, Is.True);
        Assert.That(((IAged)scene.World.GetBlock(Origin)).Age, Is.EqualTo(1));
        int berries = scene.World.Entities.GetEntities().OfType<ItemEntity>()
            .Where(item => item.Item!.Type.Identifier == Item.SweetBerries.Identifier).Sum(item => item.Item!.Count);
        Assert.That(berries, Is.InRange(2, 3));
    }

    [Test]
    public void BoneMealOnAnUnripeBushGrowsItRatherThanPickingIt() {
        (GrowthScene scene, Player player) = Farm(new BerryPickingFeature(VanillaPack.Source), new BoneMealFeature());
        scene.Put(Origin.Below(), Block.GrassBlock);
        scene.Put(Origin, Block.SweetBerryBush.WithAge(2));

        Click(scene, player, new ItemStack(Item.BoneMeal), Origin, BlockFace.PosY);

        Assert.That(((IAged)scene.World.GetBlock(Origin)).Age, Is.EqualTo(3));
        Assert.That(scene.World.Entities.GetEntities().OfType<ItemEntity>(), Is.Empty);
    }

    [Test]
    public void LandingOnFarmlandFromAHeightTramplesIt() {
        (GrowthScene scene, Player player) = Farm(new FarmlandTrampleFeature());
        scene.Put(Origin, Block.Farmland);

        player.Events.CallEvent(new EntityLandEvent {
            Entity = player, World = scene.World, FallDistance = 0.4, LandedOn = Origin
        });
        Assert.That(scene.World.GetBlock(Origin).Identifier, Is.EqualTo(Block.Farmland.Identifier),
            "under half a block never tramples");

        player.Events.CallEvent(new EntityLandEvent {
            Entity = player, World = scene.World, FallDistance = 2.0, LandedOn = Origin
        });
        Assert.That(scene.World.GetBlock(Origin).Identifier, Is.EqualTo(Block.Dirt.Identifier));
    }

    [Test]
    public void DecayingLeavesAreBrokenThroughTheDropMachineryAndPersistentOnesStay() {
        (GrowthScene scene, Player _) = Farm(new BlockBreakingFeature(), new BlockDropsFeature(DatapackBlockLoot.Load(VanillaPack.Source)));
        scene.Put(Origin, Block.OakLeaves.WithDistance(7));
        scene.Put(Origin.Offset(2, 0, 0), ((IPersistent)Block.OakLeaves.WithDistance(7)).WithPersistent(true));

        List<WorldChangeEvent> changes = [];
        scene.World.Events.AddListener<WorldChangeEvent>(changes.Add);

        IBlockTickRule rule = scene.TickRule(Block.OakLeaves)!;
        rule.RandomTick(scene.World.GetBlock(Origin), scene.World, Origin, scene.World.Random);
        Assert.That(Block.OakLeaves.WithDistance(7) is IPersistent { Persistent: false });
        Assert.That(((IPersistent)Block.OakLeaves.WithDistance(7)).WithPersistent(true).RandomlyTicking, Is.False);

        Assert.That(scene.World.GetBlock(Origin).Air, Is.True);
        Assert.That(changes.Single().DropResources, Is.True);
    }

    [Test]
    public void ALeafCutOffFromItsLogCountsUpToSeven() {
        (GrowthScene scene, Player _) = Farm();
        // A cut-off leaf at seven decays on a random tick, so with them on the result is the world random's.
        scene.World.BlockTicks.RandomTickSpeed = 0;
        scene.Put(Origin, Block.OakLog);
        for (int y = 1; y <= 8; y++) {
            scene.Put(Origin.Above(y), Block.OakLeaves.WithDistance(Math.Min(y, 7)));
        }

        scene.Put(Origin.Above(8), Block.OakLeaves.WithDistance(7));
        scene.World.SetBlock(Origin, Block.Air);
        for (int i = 0; i < 12; i++) {
            scene.Tick();
        }

        for (int y = 1; y <= 8; y++) {
            Assert.That(((IDistanced)scene.World.GetBlock(Origin.Above(y))).Distance, Is.EqualTo(7), $"y {y}");
        }
    }

    [Test]
    public void GrassSpreadsOntoLitDirtAndDiesUnderStone() {
        GrowthScene scene = new();
        World world = scene.World;
        for (int x = -1; x <= 1; x++) {
            for (int z = -1; z <= 1; z++) {
                scene.Put(Origin.Offset(x, 0, z), Block.Dirt);
            }
        }

        scene.Put(Origin, Block.GrassBlock);
        IBlockTickRule rule = scene.TickRule(Block.GrassBlock)!;
        world.Random = new LegacyRandomSource(11);
        for (int i = 0; i < 200; i++) {
            rule.RandomTick(world.GetBlock(Origin), world, Origin, world.Random);
        }

        Assert.That(world.GetBlock(Origin.Offset(1, 0, 1)).Identifier, Is.EqualTo(Block.GrassBlock.Identifier));

        scene.Put(Origin.Above(), Block.Stone);
        rule.RandomTick(world.GetBlock(Origin), world, Origin, world.Random);
        Assert.That(world.GetBlock(Origin).Identifier, Is.EqualTo(Block.Dirt.Identifier));
    }
}

/// <summary>
/// The hand tables of constructor arguments the growth rules read, against the blocks they have to
/// cover. A block added to one of these classes upstream fails here rather than never growing.
/// </summary>
[TestFixture]
public class GrowthTableTest {
    private static readonly ManagedMinecraftServer Server = ManagedMinecraftServer.New();

    private static HashSet<Identifier> BlocksOf(params BlockClass[] classes) {
        return Server.Registry.Blocks.StatesByStateId.Values
            .Where(block => classes.Any(c => BlockClasses.Is(block.Identifier, c)))
            .Select(block => block.Identifier)
            .ToHashSet();
    }

    [Test]
    public void EverySaplingAndAzaleaHasATreeGrower() {
        Assert.That(TreeGrower.ByBlock.Keys, Is.EquivalentTo(BlocksOf(BlockClass.SaplingBlock, BlockClass.AzaleaBlock)));
    }

    [Test]
    public void EveryStemNamesItsFruit() {
        Assert.That(StemTickRule.Stems.Keys, Is.EquivalentTo(BlocksOf(BlockClass.StemBlock)));
        foreach (StemTickRule.Stem stem in StemTickRule.Stems.Values) {
            Assert.That(Server.Registry.Blocks.Contains(stem.Fruit) && Server.Registry.Blocks.Contains(stem.AttachedStem));
        }
    }

    [Test]
    public void EveryGrowingPlantTipHasItsGrowth() {
        Assert.That(GrowingPlantHeadTickRule.Heads.Keys, Is.EquivalentTo(BlocksOf(BlockClass.GrowingPlantHeadBlock)));
    }

    [Test]
    public void EveryMushroomNamesItsHugeFeature() {
        Assert.That(MushroomTickRule.HugeFeatures.Keys, Is.EquivalentTo(BlocksOf(BlockClass.MushroomBlock)));
    }

    [Test]
    public void EveryTreeAGrowerNamesIsInThePack() {
        GrowthFeatures features = new(VanillaPack.Source);
        List<string> missing = [];
        foreach (TreeGrower grower in TreeGrower.ByBlock.Values.Distinct()) {
            foreach ((Identifier id, int _) in grower.Trees.Concat(grower.MegaTrees).Concat(grower.FlowerTrees)) {
                if (features.Configured(Server.Registry, id) == null) {
                    missing.Add(id.ToString());
                }
            }
        }

        Assert.That(missing, Is.Empty);
    }
}
