using System.Reflection;
using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Entities.Persistence;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Explosions;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Impl;
using ManagedServer.Interaction;
using ManagedServer.Loot;
using ManagedServer.Testing.Interaction;
using ManagedServer.Testing.Terrain;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using NBT.Tags;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Testing.Explosions;

/// <summary>
/// The explosion end to end on our side: what reaches blocks, drops and entities, what lights TNT and a
/// creeper, and what the game rules switch off. The arithmetic is <see cref="ExplosionConformanceTest"/>'s.
/// </summary>
[TestFixture]
public class ExplosionTest {
    private static readonly MethodInfo TntTick = typeof(PrimedTnt).GetMethod("Tick", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static PrimedTnt[] Primed(InteractionScene scene) => scene.World.Entities.GetEntities().OfType<PrimedTnt>().ToArray();

    private static ItemEntity[] Items(InteractionScene scene) => scene.World.Entities.GetEntities().OfType<ItemEntity>().ToArray();

    private static Vec3<double> CenterOf(Vec3<int> pos) => new(pos.X + 0.5, pos.Y, pos.Z + 0.5);

    private static int CountAir(InteractionScene scene, int radius) {
        int air = 0;
        for (int x = -radius; x <= radius; x++) {
            for (int z = -radius; z <= radius; z++) {
                if (scene.World.GetBlock(new Vec3<int>(x, scene.FloorY, z)).Air) {
                    air++;
                }
            }
        }

        return air;
    }

    [Test]
    public void TestFlintAndSteelOnTntPrimesIt() {
        InteractionScene scene = new(new BlockBreakingFeature(), new TntFeature());
        scene.Set(scene.Above, Block.Tnt);
        scene.HoldMainHand(new ItemStack(Item.FlintAndSteel));

        scene.RightClick(scene.Above);

        Assert.That(scene.BlockAt(scene.Above).Air, Is.True);
        PrimedTnt tnt = Primed(scene).Single();
        Assert.That(tnt.Fuse, Is.EqualTo(PrimedTnt.DefaultFuseTime));
        Assert.That(tnt.Position.X, Is.EqualTo(0.5));
        Assert.That(tnt.Position.Z, Is.EqualTo(0.5));
        Assert.That(tnt.Owner, Is.SameAs(scene.Player));
        Assert.That(scene.Player.HeldItem.GetDamageValue(), Is.EqualTo(1));
    }

    [Test]
    public void TestAFireChargeIsUsedUpLightingTnt() {
        InteractionScene scene = new(new BlockBreakingFeature(), new TntFeature());
        scene.Set(scene.Above, Block.Tnt);
        scene.HoldMainHand(new ItemStack(Item.FireCharge, 3));

        scene.RightClick(scene.Above);

        Assert.That(Primed(scene), Has.Length.EqualTo(1));
        Assert.That(scene.Player.HeldItem.Count, Is.EqualTo(2));
    }

    [Test]
    public void TestTntCannotBeLitWithTheRuleOff() {
        InteractionScene scene = new(new BlockBreakingFeature(), new TntFeature());
        scene.Server.GameRules.TntExplodes = false;
        scene.Set(scene.Above, Block.Tnt);
        scene.HoldMainHand(new ItemStack(Item.FlintAndSteel));

        scene.RightClick(scene.Above);

        Assert.That(scene.BlockAt(scene.Above), Is.EqualTo(Block.Tnt));
        Assert.That(Primed(scene), Is.Empty);
        Assert.That(scene.Player.HeldItem.GetDamageValue(), Is.EqualTo(0));
    }

    [Test]
    public void TestWithoutTheFeatureTntIsJustABlock() {
        InteractionScene scene = new();
        scene.Set(scene.Above, Block.Tnt);
        scene.HoldMainHand(new ItemStack(Item.FlintAndSteel));

        scene.RightClick(scene.Above);

        Assert.That(scene.BlockAt(scene.Above), Is.EqualTo(Block.Tnt));
        Assert.That(Primed(scene), Is.Empty);
    }

    [Test]
    public void TestPrimedTntExplodesWhenItsFuseRunsOut() {
        InteractionScene scene = new();
        PrimedTnt tnt = new(scene.World, CenterOf(scene.Above), null);
        scene.World.Spawn(tnt);

        for (int i = 0; i < PrimedTnt.DefaultFuseTime - 1; i++) {
            TntTick.Invoke(tnt, null);
        }

        Assert.That(tnt.World, Is.Not.Null);
        Assert.That(scene.BlockAt(scene.Floor), Is.EqualTo(Block.Stone));

        TntTick.Invoke(tnt, null);

        Assert.That(tnt.World, Is.Null);
        Assert.That(scene.BlockAt(scene.Floor).Air, Is.True, "No crater.");
        Assert.That(scene.Player.Health, Is.LessThan(20f));

        ClientBoundExplosionPacket packet = scene.Sent.OfType<ClientBoundExplosionPacket>().Single();
        Assert.That(packet.PlayerKnockback, Is.Not.Null);
        Assert.That(packet.PlayerKnockback!.Value.Z, Is.GreaterThan(0.0), "The player stands south of the blast.");
        Assert.That(packet.Radius, Is.EqualTo(PrimedTnt.DefaultExplosionPower));
        Assert.That(packet.ExplosionParticle, Is.EqualTo(Particle.ExplosionEmitter));
    }

    [Test]
    public void TestAPrimedTntDoesNothingWithTheRuleOff() {
        InteractionScene scene = new();
        scene.Server.GameRules.TntExplodes = false;
        PrimedTnt tnt = new(scene.World, CenterOf(scene.Above), null) { Fuse = 1 };
        scene.World.Spawn(tnt);

        TntTick.Invoke(tnt, null);

        Assert.That(tnt.World, Is.Null);
        Assert.That(scene.BlockAt(scene.Floor), Is.EqualTo(Block.Stone));
        Assert.That(scene.Sent.OfType<ClientBoundExplosionPacket>(), Is.Empty);
    }

    [Test]
    public void TestABareServerExplosionDropsNothing() {
        InteractionScene scene = new();
        scene.World.Explode(null, CenterOf(scene.Above), 4.0f, ExplosionInteraction.Tnt);

        Assert.That(CountAir(scene, 6), Is.GreaterThan(0));
        Assert.That(Items(scene), Is.Empty);
    }

    /// <summary>A five block cube of dirt on the floor, and a count of every block an explosion takes.</summary>
    private static Dictionary<Minecraft.Schemas.Identifier, int> DirtCube(InteractionScene scene) {
        for (int x = -2; x <= 2; x++) {
            for (int y = 1; y <= 5; y++) {
                for (int z = -2; z <= 2; z++) {
                    scene.Set(new Vec3<int>(x, scene.FloorY + y, z), Block.Dirt);
                }
            }
        }

        Dictionary<Minecraft.Schemas.Identifier, int> destroyed = [];
        scene.World.Events.AddListener<WorldChangeEvent>(e => {
            if (!e.OldState.Air && e.NewState.Air) {
                destroyed[e.OldState.Identifier] = destroyed.GetValueOrDefault(e.OldState.Identifier) + 1;
            }
        });
        return destroyed;
    }

    private static int Dropped(InteractionScene scene, Minecraft.Data.Items.IItem item) {
        return Items(scene).Where(e => e.Item!.Type.Identifier == item.Identifier).Sum(e => e.Item!.Count);
    }

    [Test]
    public void TestTntDropsEveryBlockMergedIntoStacksOfSixteen() {
        InteractionScene scene = new(new BlockBreakingFeature(), new BlockDropsFeature(DatapackBlockLoot.Load(VanillaPack.Source)));
        Dictionary<Minecraft.Schemas.Identifier, int> destroyed = DirtCube(scene);

        scene.World.Explode(null, new Vec3<double>(0.5, scene.FloorY + 3, 0.5), 4.0f, ExplosionInteraction.Tnt);

        int dirt = destroyed.GetValueOrDefault(Block.Dirt.Identifier);
        Assert.That(dirt, Is.GreaterThan(32));
        Assert.That(Dropped(scene, Item.Dirt), Is.EqualTo(dirt), "tnt_explosion_drop_decay is off by default.");
        Assert.That(Dropped(scene, Item.Cobblestone), Is.EqualTo(destroyed.GetValueOrDefault(Block.Stone.Identifier)));
        Assert.That(Items(scene).Max(item => item.Item!.Count), Is.EqualTo(16));
    }

    [Test]
    public void TestAMobExplosionDecaysItsDrops() {
        InteractionScene scene = new(new BlockBreakingFeature(), new BlockDropsFeature(DatapackBlockLoot.Load(VanillaPack.Source)));
        Dictionary<Minecraft.Schemas.Identifier, int> destroyed = DirtCube(scene);

        scene.World.Explode(null, new Vec3<double>(0.5, scene.FloorY + 3, 0.5), 6.0f, ExplosionInteraction.Mob);

        int dirt = destroyed.GetValueOrDefault(Block.Dirt.Identifier);
        Assert.That(dirt, Is.EqualTo(125));
        Assert.That(Dropped(scene, Item.Dirt), Is.InRange(5, 45), "A radius six explosion keeps one block in six.");
    }

    [Test]
    public void TestMobGriefingOffKeepsBlocksAndItems() {
        InteractionScene scene = new();
        scene.Server.GameRules.MobGriefing = false;
        Mob creeper = new(EntityType.Creeper) { Position = new Vec3<double>(10.5, scene.FloorY + 1, 10.5) };
        creeper.SetWorld(scene.World);
        ItemEntity item = scene.World.DropItem(new Vec3<double>(1.5, scene.FloorY + 1, 0.5), new ItemStack(Item.Stick));

        scene.World.Explode(creeper, CenterOf(scene.Above), 3.0f, ExplosionInteraction.Mob);

        Assert.That(CountAir(scene, 6), Is.Zero);
        Assert.That(item.World, Is.Not.Null);
    }

    [Test]
    public void TestAnItemNextToAnExplosionIsDestroyed() {
        InteractionScene scene = new();
        ItemEntity item = scene.World.DropItem(new Vec3<double>(1.5, scene.FloorY + 1, 0.5), new ItemStack(Item.Stick));

        scene.World.Explode(null, CenterOf(scene.Above), 4.0f, ExplosionInteraction.Tnt);

        Assert.That(item.World, Is.Null);
    }

    [Test]
    public void TestANetherStarSurvivesAnExplosion() {
        InteractionScene scene = new();
        ItemEntity item = scene.World.DropItem(new Vec3<double>(1.5, scene.FloorY + 1, 0.5), new ItemStack(Item.NetherStar));

        scene.World.Explode(null, CenterOf(scene.Above), 4.0f, ExplosionInteraction.Tnt);

        Assert.That(item.World, Is.Not.Null);
        Assert.That(item.Health, Is.EqualTo(5));
    }

    [Test]
    public void TestExplosionKnockbackResistanceTakesItsShareOfThePush() {
        InteractionScene scene = new();
        LivingEntity plain = new(EntityType.Zombie) { Position = new Vec3<double>(2.5, scene.FloorY + 1, 0.5) };
        LivingEntity resisting = new(EntityType.Zombie) { Position = new Vec3<double>(2.5, scene.FloorY + 1, 0.5) };
        resisting.SetAttributeBaseValue(Attribute.ExplosionKnockbackResistance, 0.75);
        plain.SetWorld(scene.World);
        resisting.SetWorld(scene.World);

        scene.World.Explode(null, CenterOf(scene.Above), 4.0f, ExplosionInteraction.None);

        Assert.That(plain.Velocity.X, Is.GreaterThan(0.0));
        Assert.That(resisting.Velocity.X, Is.EqualTo(plain.Velocity.X * 0.25).Within(1e-12));
    }

    [Test]
    public void TestAnExplosionLightsTntOnAShortFuseAndTntDropsNothing() {
        InteractionScene scene = new(new BlockBreakingFeature(), new TntFeature(), new BlockDropsFeature(DatapackBlockLoot.Load(VanillaPack.Source)));
        Vec3<int> tntPos = new(2, scene.FloorY + 1, 0);
        scene.Set(tntPos, Block.Tnt);

        scene.World.Explode(scene.Player, CenterOf(scene.Above), 4.0f, ExplosionInteraction.Tnt);

        PrimedTnt chained = Primed(scene).Single();
        Assert.That(chained.Fuse, Is.InRange(10, 29));
        Assert.That(chained.Owner, Is.SameAs(scene.Player));
        Assert.That(Items(scene).Any(item => item.Item!.Type.Identifier == Item.Tnt.Identifier), Is.False);
    }

    [Test]
    public void TestAnExplosionCreditedToAnEntityDealsPlayerExplosion() {
        InteractionScene scene = new();
        LivingEntity victim = new(EntityType.Zombie) { Position = new Vec3<double>(1.5, scene.FloorY + 1, 0.5) };
        victim.SetWorld(scene.World);
        PrimedTnt tnt = new() { Owner = scene.Player, Position = CenterOf(scene.Above) };
        tnt.SetWorld(scene.World);
        ManagedServer.Damage.DamageSource? seen = null;
        scene.World.Events.AddListener<EntityDamageEvent>(e => {
            if (e.LivingEntity == victim) {
                seen = e.Source;
            }
        });

        scene.World.Explode(tnt, tnt.Position, 4.0f, ExplosionInteraction.Tnt);

        Assert.That(seen!.Type, Is.EqualTo(DamageType.PlayerExplosion));
        Assert.That(seen.Attacker, Is.SameAs(scene.Player));
        Assert.That(seen.Direct, Is.SameAs(tnt));
    }

    private static Creeper SpawnCreeper(InteractionScene scene, double x = 0.5, double z = 0.5) {
        Creeper creeper = (Creeper)Mobs.Create(EntityType.Creeper)!;
        creeper.Position = new Vec3<double>(x, scene.FloorY + 1, z);
        creeper.Health = 20f;
        creeper.SetWorld(scene.World);
        return creeper;
    }

    [Test]
    public void TestAnIgnitedCreeperExplodesOnTheThirtiethTick() {
        InteractionScene scene = new();
        Creeper creeper = SpawnCreeper(scene);
        creeper.Ignite();

        for (int i = 0; i < Creeper.DefaultMaxSwell - 1; i++) {
            creeper.PreLivingTick(scene.World);
        }

        Assert.That(creeper.World, Is.Not.Null);
        Assert.That(creeper.Swell, Is.EqualTo(29));
        Assert.That(creeper.SwellDir, Is.EqualTo(1));

        creeper.PreLivingTick(scene.World);

        Assert.That(creeper.World, Is.Null);
        Assert.That(CountAir(scene, 5), Is.GreaterThan(0));
        Assert.That(scene.Sent.OfType<ClientBoundExplosionPacket>().Single().Radius, Is.EqualTo(3.0f));
    }

    [Test]
    public void TestAPoweredCreeperHasTwiceTheRadius() {
        InteractionScene scene = new();
        Creeper creeper = SpawnCreeper(scene);
        creeper.Powered = true;
        creeper.Ignite();

        for (int i = 0; i < Creeper.DefaultMaxSwell; i++) {
            creeper.PreLivingTick(scene.World);
        }

        Assert.That(scene.Sent.OfType<ClientBoundExplosionPacket>().Single().Radius, Is.EqualTo(6.0f));
    }

    [Test]
    public void TestASwellSettlesBackAndAFallAddsToIt() {
        InteractionScene scene = new();
        Creeper creeper = SpawnCreeper(scene);
        creeper.SwellDir = 1;
        for (int i = 0; i < 10; i++) {
            creeper.PreLivingTick(scene.World);
        }

        creeper.SwellDir = -1;
        for (int i = 0; i < 4; i++) {
            creeper.PreLivingTick(scene.World);
        }

        Assert.That(creeper.Swell, Is.EqualTo(6));

        // causeFallDamage adds one and a half per block fallen, short of five from the end.
        scene.World.Events.CallEvent(new EntityLandEvent {
            Entity = creeper, FallDistance = 40.0, LandedOn = scene.Floor, World = scene.World
        });
        Assert.That(creeper.Swell, Is.EqualTo(Creeper.DefaultMaxSwell - 5));
    }

    [Test]
    public void TestTheSwellGoalStartsWithinThreeBlocksAndHoldsWithinSeven() {
        InteractionScene scene = new();
        Creeper creeper = SpawnCreeper(scene);
        SwellGoal goal = new(creeper);
        LivingEntity target = new(EntityType.Villager) { Position = new Vec3<double>(0.5, scene.FloorY + 1, 3.6) };
        target.SetWorld(scene.World);
        creeper.Target = target;

        Assert.That(goal.CanUse(), Is.False, "3.1 blocks away.");

        target.Position = new Vec3<double>(0.5, scene.FloorY + 1, 3.4);
        Assert.That(goal.CanUse(), Is.True);
        goal.Start();
        goal.Tick();
        Assert.That(creeper.SwellDir, Is.EqualTo(1));

        target.Position = new Vec3<double>(0.5, scene.FloorY + 1, 7.6);
        goal.Tick();
        Assert.That(creeper.SwellDir, Is.EqualTo(-1));
    }

    [Test]
    public void TestFlintAndSteelIgnitesACreeper() {
        InteractionScene scene = new(new CreeperIgnitionFeature());
        Creeper creeper = SpawnCreeper(scene, 0.5, 3.5);
        scene.HoldMainHand(new ItemStack(Item.FlintAndSteel));

        PlayerEntityInteractEvent e = new() {
            Target = creeper, Player = scene.Player, World = scene.World, TargetLocation = creeper.Position,
            UsedHand = Hand.MainHand, SneakPressed = false
        };
        scene.World.Events.CallEvent(e);

        Assert.That(e.Result, Is.EqualTo(InteractionResult.Success));
        Assert.That(creeper.Ignited, Is.True);
        Assert.That(scene.Player.HeldItem.GetDamageValue(), Is.EqualTo(1));
    }

    [Test]
    public void TestCreeperAndTntStateSurviveASave() {
        InteractionScene scene = new();
        EntitySerialiser serialiser = new(scene.Server.Registry);
        Creeper creeper = SpawnCreeper(scene);
        creeper.Powered = true;
        creeper.MaxSwell = 45;
        creeper.ExplosionRadius = 5;
        creeper.Ignite();

        CompoundTag saved = serialiser.Save(creeper, scene.World)!;
        Assert.That(saved["Fuse"], Is.EqualTo(new ShortTag(45)));
        Creeper loaded = (Creeper)serialiser.Load(saved, scene.World)!;
        Assert.That((loaded.Powered, loaded.MaxSwell, loaded.ExplosionRadius, loaded.Ignited), Is.EqualTo((true, 45, 5, true)));

        PrimedTnt tnt = new(scene.World, CenterOf(scene.Above), scene.Player) { Fuse = 17, ExplosionPower = 7.5f };
        tnt.SetWorld(scene.World);
        CompoundTag savedTnt = serialiser.Save(tnt, scene.World)!;
        PrimedTnt loadedTnt = (PrimedTnt)serialiser.Load(savedTnt, scene.World)!;
        Assert.That((loadedTnt.Fuse, loadedTnt.ExplosionPower, loadedTnt.BlockState), Is.EqualTo((17, 7.5f, Block.Tnt)));
        Assert.That(loadedTnt.Owner, Is.SameAs(scene.Player));
    }

    [Test]
    public void TestACreeperWalksUpToAPlayerSwellsAndExplodes() {
        InteractionScene scene = new(new PhysicsFeature(), new VanillaMobAiFeature());
        Creeper creeper = SpawnCreeper(scene, 0.5, -6.5);
        int swelling = -1;

        for (int tick = 1; tick <= 400 && creeper.World != null; tick++) {
            typeof(ManagedMinecraftServer).GetProperty(nameof(ManagedMinecraftServer.CurrentTick))!
                .SetValue(scene.Server, scene.Server.CurrentTick + 1);
            scene.Server.Events.CallEvent(new ServerTickEvent {
                Delta = TimeSpan.FromMilliseconds(50), TargetDelta = TimeSpan.FromMilliseconds(50), Server = scene.Server
            });
            if (swelling < 0 && creeper.SwellDir > 0) {
                swelling = tick;
            }
        }

        Assert.That(swelling, Is.GreaterThan(0), $"Never swelled; ended at {creeper.Position}, target {creeper.Target}.");
        Assert.That(creeper.World, Is.Null, "Never exploded.");
        Assert.That(scene.Player.Health, Is.LessThan(20f));
    }

    [Test]
    public void TestAHitEndCrystalExplodesAndOneCaughtInAnExplosionDoesNotExplodeAgain() {
        InteractionScene scene = new(new EndCrystalFeature());
        EndCrystal hit = new() { Position = new Vec3<double>(0.5, scene.FloorY + 1, 0.5) };
        EndCrystal caught = new() { Position = new Vec3<double>(3.5, scene.FloorY + 1, 0.5) };
        hit.SetWorld(scene.World);
        caught.SetWorld(scene.World);

        scene.World.Events.CallEvent(new PlayerAttackEntityEvent { Target = hit, Player = scene.Player, World = scene.World });

        Assert.That(hit.World, Is.Null);
        Assert.That(caught.World, Is.Null);
        ClientBoundExplosionPacket packet = scene.Sent.OfType<ClientBoundExplosionPacket>().Single();
        Assert.That(packet.Radius, Is.EqualTo(EndCrystal.ExplosionPower));
        Assert.That(scene.BlockAt(scene.Floor).Air, Is.True, "block_explosion_drop_decay or not, a crystal breaks blocks.");
    }
}
