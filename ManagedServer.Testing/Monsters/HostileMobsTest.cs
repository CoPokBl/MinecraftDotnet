using ManagedServer.Ai.Goals.Monsters;
using ManagedServer.Ai.Vanilla;
using ManagedServer.Damage;
using ManagedServer.Entities.Persistence;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Monsters;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Connections;
using Minecraft.Packets;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using NBT.Tags;
using Attribute = Minecraft.Data.Generated.Attribute;
using Scene = ManagedServer.Testing.Monsters.HostileConformanceTest.Scene;

namespace ManagedServer.Testing.Monsters;

/// <summary>
/// The hostile mob classes and the features around them, against vanilla's numbers where the
/// conformance fixture does not reach: the wiring, the state, the persistence and each feature's rule.
/// </summary>
[TestFixture]
public class HostileMobsTest {
    private sealed class SilentConnection : PlayerConnection {
        protected override void SendPacketInternal(MinecraftPacket packet) { }
        public override void InitialiseEncryption() { }
        public override Task HandlePackets() => Task.CompletedTask;
        public override void Disconnect() { }
    }

    private static void Tick(ManagedMinecraftServer server, int count = 1) {
        for (int i = 0; i < count; i++) {
            typeof(ManagedMinecraftServer).GetProperty(nameof(ManagedMinecraftServer.CurrentTick))!
                .SetValue(server, server.CurrentTick + 1);
            server.Events.CallEvent(new ServerTickEvent {
                Delta = TimeSpan.Zero, TargetDelta = TimeSpan.FromMilliseconds(50), Server = server
            });
        }
    }

    private static T Spawn<T>(World world, T entity, double x, double y, double z) where T : Entity {
        entity.Position = new Vec3<double>(x, y, z);
        entity.SetWorld(world);
        return entity;
    }

    [TestCase("minecraft:spider", typeof(Spider))]
    [TestCase("minecraft:cave_spider", typeof(CaveSpider))]
    [TestCase("minecraft:enderman", typeof(Enderman))]
    [TestCase("minecraft:slime", typeof(Slime))]
    [TestCase("minecraft:magma_cube", typeof(MagmaCube))]
    [TestCase("minecraft:silverfish", typeof(Silverfish))]
    [TestCase("minecraft:endermite", typeof(Endermite))]
    public void TestEachTypeIsBuiltAsItsClassWithGoals(string id, Type expected) {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        LivingEntity entity = Mobs.Create(scene.Server.Registry.EntityTypes[Identifier.Parse(id)])!;
        Assert.That(entity, Is.TypeOf(expected));

        Mob mob = (Mob)entity;
        mob.SetWorld(scene.World);
        Assert.That(MobAiRegistry.Vanilla.Apply(mob), Is.True);
        Assert.That(mob.Goals.IsEmpty, Is.False);
        Assert.That(mob.TargetGoals.IsEmpty, Is.False);
    }

    [Test]
    public void TestEveryTagTheMonstersReadExists() {
        Minecraft.Registry.MinecraftRegistry registry = Minecraft.Data.Generated.VanillaRegistry.Data;
        Assert.Multiple(() => {
            Assert.That(registry.Blocks.Tags.Contains(MonsterTags.Climbable));
            Assert.That(registry.Blocks.Tags.Contains(MonsterTags.CanGlideThrough));
            Assert.That(registry.Blocks.Tags.Contains(MonsterTags.EndermanHoldable));
            Assert.That(registry.Blocks.Tags.Contains(MonsterTags.EndermanDoesNotTeleportTo));
            Assert.That(registry.Blocks.Tags.Contains(MonsterTags.EntitiesCanTeleportTo));
            Assert.That(registry.Items.Tags.Contains(MonsterTags.GazeDisguiseEquipment));
            Assert.That(registry.EntityTypes.Tags.Contains(MonsterTags.IgnoresPoisonAndRegen));
            Assert.That(registry.EntityTypes.Tags.Contains(MonsterTags.ImmuneToInfested));
            Assert.That(registry.EntityTypes.Tags.Contains(MonsterTags.ImmuneToOozing));
            Assert.That(registry.DamageTypes.Tags.Contains(MonsterTags.IsProjectile));
            Assert.That(registry.DamageTypes.Tags.Contains(MonsterTags.AlwaysTriggersSilverfish));
            Assert.That(registry.Enchantments.Tags.Contains(MonsterTags.PreventsInfestedSpawns));
        });
    }

    /// <summary>The host table is hand written, so every block whose class is <c>InfestedBlock</c> must be in it.</summary>
    [Test]
    public void TestEveryInfestedBlockHasItsHost() {
        string[] infested = Minecraft.Data.Generated.VanillaRegistry.Data.Blocks.All
            .Select(block => block.Identifier)
            .Where(id => BlockClasses.Is(id, BlockClass.InfestedBlock))
            .Select(id => id.ToString()).Order().ToArray();

        Assert.That(InfestedBlocks.Infested.Select(id => id.ToString()).Order(), Is.EqualTo(infested));
        Assert.That(InfestedBlocks.InfestedStateByHost(Block.Deepslate.WithState(Block.Deepslate.ToStateNbt())),
            Is.EqualTo(Block.InfestedDeepslate));
    }

    [Test]
    public void TestSpiderShrugsOffPoisonButNotSpeed() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        Spider spider = Spawn(scene.World, new Spider(), 0.5, 0, 0.5);
        Assert.That(spider.Effects.Add(PotionEffectType.Poison, 0, 100), Is.False);
        spider.SpawnEffect = PotionEffectType.Speed;
        Assert.That(spider.Effects.Get(PotionEffectType.Speed)?.Duration, Is.EqualTo(ManagedServer.Entities.EntityEffects.InfiniteDuration));
        Assert.That(Spider.RandomSpawnEffect(new LegacyRandomSource(1)), Is.Not.Null);
    }

    [TestCase(Difficulty.Easy, null)]
    [TestCase(Difficulty.Normal, 140)]
    [TestCase(Difficulty.Hard, 300)]
    public void TestCaveSpiderPoisonsByDifficulty(Difficulty difficulty, int? duration) {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        scene.Server.AddFeature(new CaveSpiderPoisonFeature(difficulty));
        CaveSpider spider = Spawn(scene.World, new CaveSpider(), 0.5, 0, 0.5);
        // Not a zombie: the undead ignore poison, which is canBeAffected's own rule.
        Mob victim = Spawn(scene.World, new Cow(), 1.0, 0, 0.5);

        Assert.That(spider.DoHurtTarget(scene.World, victim), Is.True);
        Assert.That(victim.Effects.Get(PotionEffectType.Poison)?.Duration, Is.EqualTo(duration));
    }

    [Test]
    public void TestEndermanTargetOpensItsMouthAndHurries() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        Enderman enderman = Spawn(scene.World, new Enderman(), 0.5, 0, 0.5);
        Mob victim = Spawn(scene.World, new Mob(EntityType.Zombie), 3.0, 0, 0.5);
        double walking = enderman.GetAttributeValue(Attribute.MovementSpeed);

        enderman.Target = victim;
        Assert.That(enderman.Creepy, Is.True);
        Assert.That(enderman.GetAttributeValue(Attribute.MovementSpeed), Is.EqualTo(walking + 0.15f));

        enderman.StaredAt = true;
        enderman.Target = null;
        Assert.That(enderman.Creepy, Is.False);
        Assert.That(enderman.StaredAt, Is.False);
        Assert.That(enderman.GetAttributeValue(Attribute.MovementSpeed), Is.EqualTo(walking));
    }

    [Test]
    public void TestAPumpkinHidesTheStare() {
        using Scene scene = new(HostileConformanceTest.WallScene());
        Enderman enderman = Spawn(scene.World, new Enderman(), 0.5, 0, 6.5);
        Player player = new(scene.Server, new SilentConnection(), "starer") {
            Position = new Vec3<double>(0.5, 0, 0.5),
            Yaw = Angle.Zero,
            HeadYaw = Angle.Zero,
            Pitch = Angle.FromDegrees(-8.3f)
        };
        player.SetWorld(scene.World);

        Assert.That(enderman.IsBeingStaredBy(player), Is.True);
        player.SetEquipmentItem(EquipmentSlot.Helmet, new ItemStack(Item.CarvedPumpkin));
        Assert.That(enderman.IsBeingStaredBy(player), Is.False);
    }

    /// <summary>A stare from inside four blocks provokes it and then drives it off.</summary>
    [Test]
    public void TestAStareProvokesAndTheNearStarerIsTeleportedFrom() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        scene.Server.AddFeature(new PhysicsFeature());
        Enderman enderman = Spawn(scene.World, new Enderman { Random = new LegacyRandomSource(2) }, 0.5, 0, 3.5);
        MobAiRegistry.Vanilla.Apply(enderman);
        Player player = new(scene.Server, new SilentConnection(), "starer") {
            Position = new Vec3<double>(0.5, 0, 0.5),
            OnGround = true
        };
        player.SetWorld(scene.World);

        Vec3<double> start = enderman.Position;
        bool provoked = false;
        for (int i = 0; i < 200 && enderman.Position == start; i++) {
            double dz = enderman.Position.Z - player.Position.Z, dx = enderman.Position.X - player.Position.X;
            double dy = MobGeometry.EyeY(enderman) - MobGeometry.EyeY(player);
            player.Yaw = Angle.FromDegrees(Math.Atan2(-dx, dz) * 180.0 / Math.PI);
            player.HeadYaw = player.Yaw;
            player.Pitch = Angle.FromDegrees(-Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz)) * 180.0 / Math.PI);
            Tick(scene.Server);
            provoked |= enderman.StaredAt && enderman.Target == player;
        }

        Assert.That(provoked, Is.True);
        Assert.That(enderman.Position, Is.Not.EqualTo(start));
    }

    [Test]
    public void TestAProjectileIsDodgedAndAFallIsLeftBehind() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        scene.Server.AddFeature(new EndermanTeleportFeature());
        Enderman enderman = Spawn(scene.World, new Enderman(), 0.5, 0, 0.5);
        enderman.Random = new LegacyRandomSource(3);

        Assert.That(enderman.Damage(new DamageSource(DamageType.Arrow), 4.0f), Is.False);
        Assert.That(enderman.Health, Is.EqualTo(40.0f));
        Assert.That(enderman.Position, Is.Not.EqualTo(new Vec3<double>(0.5, 0, 0.5)));

        Assert.That(enderman.Damage(new DamageSource(DamageType.Cactus), 1.0f), Is.True);
        Assert.That(enderman.Health, Is.EqualTo(39.0f));

        // One try nine times in ten, and a random target below the floor finds nothing to land on.
        int moved = 0;
        for (int seed = 1; seed <= 20; seed++) {
            Enderman pricked = Spawn(scene.World, new Enderman(), 0.5, 0, 0.5);
            pricked.Random = new LegacyRandomSource(seed);
            pricked.Damage(new DamageSource(DamageType.Cactus), 1.0f);
            moved += pricked.Position != new Vec3<double>(0.5, 0, 0.5) ? 1 : 0;
            pricked.Despawn();
        }

        Assert.That(moved, Is.InRange(4, 18));
    }

    [Test]
    public void TestWithoutTheFeatureAProjectileHurts() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        Enderman enderman = Spawn(scene.World, new Enderman(), 0.5, 0, 0.5);
        Assert.That(enderman.Damage(new DamageSource(DamageType.Arrow), 4.0f), Is.True);
        Assert.That(enderman.Health, Is.EqualTo(36.0f));
    }

    [Test]
    public void TestWaterHurtsAnEnderman() {
        Dictionary<Vec3<int>, uint> blocks = HostileConformanceTest.FloorScene();
        blocks[new Vec3<int>(0, 0, 0)] = Block.Water.StateId;
        using Scene scene = new(blocks);
        scene.Server.AddFeature(new WaterSensitivityFeature());
        Enderman enderman = Spawn(scene.World, new Enderman(), 0.5, 0, 0.5);
        Mob zombie = Spawn(scene.World, new Mob(EntityType.Zombie), 0.5, 0, 0.5);

        Tick(scene.Server);
        Assert.That(enderman.Health, Is.EqualTo(39.0f));
        Assert.That(zombie.Health, Is.EqualTo(20.0f));
    }

    [Test]
    public void TestSlimeSizeDecidesEverything() {
        Slime slime = new();
        slime.SetSize(4, true);
        Assert.Multiple(() => {
            Assert.That(slime.Size, Is.EqualTo(4));
            Assert.That(slime.BbWidth, Is.EqualTo(0.52f * 4));
            Assert.That(slime.Health, Is.EqualTo(16.0f));
            Assert.That(slime.GetAttributeValue(Attribute.MovementSpeed), Is.EqualTo((double)(0.2f + 0.1f * 4)));
            Assert.That(slime.AttackDamage, Is.EqualTo(4.0f));
            Assert.That(slime.BaseExperienceReward(), Is.EqualTo(4));
            Assert.That(slime.CanDealDamage, Is.True);
        });

        MagmaCube magma = new();
        magma.SetSize(1, true);
        Assert.Multiple(() => {
            Assert.That(magma.AttackDamage, Is.EqualTo(3.0f));
            Assert.That(magma.GetAttributeValue(Attribute.Armor), Is.EqualTo(3.0));
            Assert.That(magma.CanDealDamage, Is.True, "a magma cube hurts at size one, a slime does not");
            Assert.That(magma.LightLevelDependentMagicValue, Is.EqualTo(1.0f));
        });

        slime.SetSize(500, false);
        Assert.That(slime.Size, Is.EqualTo(AbstractCubeMob.MaxSize));
    }

    [Test]
    public void TestADeadSlimeSplitsWhenItIsRemoved() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        scene.Server.AddFeature(new PhysicsFeature());
        scene.Server.AddFeature(new DeathFeature());
        scene.Server.AddFeature(new SlimeSplitFeature());
        Slime slime = new();
        slime.SetSize(4, true);
        Spawn(scene.World, slime, 0.5, 0, 0.5);

        slime.Health = 0.0f;
        Tick(scene.Server, 5);
        Assert.That(scene.World.Entities.GetEntities().OfType<Slime>().Count(), Is.EqualTo(1), "the corpse is still there");

        Tick(scene.Server, 25);
        Slime[] children = scene.World.Entities.GetEntities().OfType<Slime>().ToArray();
        Assert.That(children, Has.Length.InRange(2, 4));
        Assert.That(children.All(child => child.Size == 2 && child.Health == 4.0f && !ReferenceEquals(child, slime)));
    }

    [Test]
    public void TestASlimeTouchingAPlayerHurtsThem() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        scene.Server.AddFeature(new CubeMobContactDamageFeature());
        Slime slime = new();
        slime.SetSize(2, true);
        Spawn(scene.World, slime, 1.2, 0, 0.5);
        Player player = new(scene.Server, new SilentConnection(), "touched") { Position = new Vec3<double>(0.5, 0, 0.5) };
        player.SetWorld(scene.World);

        Tick(scene.Server);
        Assert.That(player.Health, Is.EqualTo(18.0f));

        slime.SetSize(1, true);
        Tick(scene.Server, 20);
        Assert.That(player.Health, Is.EqualTo(18.0f), "a size one slime is harmless");
    }

    /// <summary>Grass comes back as grass: the table is rolled with silk touch.</summary>
    [Test]
    public void TestADeadEndermanDropsWhatItCarried() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        scene.Server.AddFeature(new DeathFeature());
        scene.Server.AddFeature(new EndermanCarriedBlockDropFeature(ManagedServer.Loot.DatapackBlockLoot.Load(Terrain.VanillaPack.Source)));
        Enderman enderman = Spawn(scene.World, new Enderman { CarriedBlock = Block.GrassBlock }, 0.5, 0, 0.5);

        enderman.Health = 0.0f;
        Tick(scene.Server, 3);
        ItemEntity[] items = scene.World.Entities.GetEntities().OfType<ItemEntity>().ToArray();
        Assert.That(items.Select(item => item.Item?.Type.Identifier.ToString()), Is.EqualTo(new[] { "minecraft:grass_block" }));
    }

    [Test]
    public void TestMonstersRoundTripTheirOwnState() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        EntitySerialiser serialiser = new(scene.Server.Registry);

        Slime slime = new();
        slime.SetSize(3, true);
        slime.Health = 5.0f;
        slime.WasOnGround = true;
        Slime slimeBack = (Slime)serialiser.Load(serialiser.Save(slime, scene.World)!, scene.World)!;
        Assert.That((slimeBack.Size, slimeBack.Health, slimeBack.WasOnGround, slimeBack.BbWidth), Is.EqualTo((3, 5.0f, true, 0.52f * 3)));

        Enderman enderman = new() { CarriedBlock = Block.Melon, PersistentAngerEndTime = 77 };
        enderman.PersistentAngerTarget = new EntityReference(Guid.NewGuid());
        CompoundTag saved = serialiser.Save(enderman, scene.World)!;
        Enderman endermanBack = (Enderman)serialiser.Load(saved, scene.World)!;
        Assert.That(endermanBack.CarriedBlock, Is.EqualTo(Block.Melon));
        Assert.That(endermanBack.PersistentAngerEndTime, Is.EqualTo(77L));
        Assert.That(endermanBack.PersistentAngerTarget!.Uuid, Is.EqualTo(enderman.PersistentAngerTarget.Uuid));

        Endermite endermite = new() { Life = 2000, PersistenceRequired = true };
        Endermite endermiteBack = (Endermite)serialiser.Load(serialiser.Save(endermite, scene.World)!, scene.World)!;
        Assert.That((endermiteBack.Life, endermiteBack.PersistenceRequired), Is.EqualTo((2000, true)));
    }

    [Test]
    public void TestAnEndermiteAgesOut() {
        using Scene scene = new(HostileConformanceTest.FloorScene());
        scene.Server.AddFeature(new EndermiteLifetimeFeature());
        Endermite endermite = Spawn(scene.World, new Endermite { Life = Endermite.MaxLife - 2 }, 0.5, 0, 0.5);
        Endermite kept = Spawn(scene.World, new Endermite { Life = Endermite.MaxLife - 2, PersistenceRequired = true }, 2.5, 0, 0.5);

        Tick(scene.Server);
        Assert.That(endermite.World, Is.Not.Null);
        Tick(scene.Server);
        Assert.That(endermite.World, Is.Null);
        Assert.That(kept.World, Is.Not.Null);
    }

    [Test]
    public void TestABrokenInfestedBlockLetsASilverfishOut() {
        Dictionary<Vec3<int>, uint> blocks = HostileConformanceTest.FloorScene();
        blocks[new Vec3<int>(0, 0, 0)] = Block.InfestedStone.StateId;
        blocks[new Vec3<int>(2, 0, 0)] = Block.InfestedStone.StateId;
        using Scene scene = new(blocks);
        scene.Server.AddFeature(new BlockBreakingFeature());
        scene.Server.AddFeature(new InfestedBlockFeature());

        scene.World.DestroyBlock(new Vec3<int>(0, 0, 0), true);
        scene.World.DestroyBlock(new Vec3<int>(2, 0, 0), false);
        Tick(scene.Server);

        Silverfish[] silverfish = scene.World.Entities.GetEntities().OfType<Silverfish>().ToArray();
        Assert.That(silverfish, Has.Length.EqualTo(1), "only the break that drops resources spawns");
        Assert.That(silverfish[0].Position, Is.EqualTo(new Vec3<double>(0.5, 0, 0.5)));
    }

    [Test]
    public void TestASilverfishMergesIntoStone() {
        Dictionary<Vec3<int>, uint> blocks = HostileConformanceTest.FloorScene();
        blocks[new Vec3<int>(1, 0, 0)] = Block.Cobblestone.StateId;
        using Scene scene = new(blocks);
        Silverfish silverfish = Spawn(scene.World, new Silverfish(), 0.5, 0, 0.5);
        SilverfishMergeWithStoneGoal goal = new(silverfish);

        typeof(SilverfishMergeWithStoneGoal).GetField("_doMerge", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(goal, true);
        typeof(SilverfishMergeWithStoneGoal).GetField("_selectedDirection", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(goal, BlockFace.PosX);
        goal.Start();

        Assert.That(scene.World.GetBlockOr(new Vec3<int>(1, 0, 0), Block.Air), Is.EqualTo(Block.InfestedCobblestone));
        Assert.That(silverfish.World, Is.Null);
    }

    [Test]
    public void TestAHurtSilverfishWakesItsFriends() {
        // A dirt floor: on stone the silverfish can hide in the floor before it is ever hurt.
        Dictionary<Vec3<int>, uint> blocks = HostileConformanceTest.FloorScene()
            .ToDictionary(entry => entry.Key, _ => Block.Dirt.StateId);
        for (int x = -3; x <= 3; x++) {
            blocks[new Vec3<int>(x, 0, 3)] = Block.InfestedStoneBricks.StateId;
        }

        using Scene scene = new(blocks);
        scene.Server.AddFeature(new PhysicsFeature());
        scene.Server.AddFeature(new BlockBreakingFeature());
        scene.Server.AddFeature(new InfestedBlockFeature());
        Silverfish silverfish = Spawn(scene.World, new Silverfish { Random = new LegacyRandomSource(5) }, 0.5, 0, 0.5);
        MobAiRegistry.Vanilla.Apply(silverfish);

        Mob attacker = Spawn(scene.World, new Mob(EntityType.Zombie), 2.5, 0, 0.5);
        silverfish.Damage(new DamageSource(DamageType.MobAttack) { Attacker = attacker, Direct = attacker }, 1.0f);
        Tick(scene.Server, 30);

        int remaining = Enumerable.Range(-3, 7).Count(x =>
            scene.World.GetBlockOr(new Vec3<int>(x, 0, 3), Block.Air).Identifier == Block.InfestedStoneBricks.Identifier);
        Assert.That(remaining, Is.LessThan(7));
        Assert.That(scene.World.Entities.GetEntities().OfType<Silverfish>().Count(), Is.EqualTo(1 + 7 - remaining));
    }
}
