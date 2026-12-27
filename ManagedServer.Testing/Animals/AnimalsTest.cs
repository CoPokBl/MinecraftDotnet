using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Impl;
using ManagedServer.Fluids;
using ManagedServer.Loot;
using ManagedServer.Testing.Interaction;
using ManagedServer.Testing.Terrain;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ServerBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Animals;

/// <summary>
/// The animal features end to end on a stone floor: a player clicks, a mob dies, time passes, and what
/// is in the world afterwards is checked. The loot tables themselves are pinned against vanilla by
/// <see cref="EntityLootConformanceTest"/>; this is the wiring around them.
/// </summary>
[TestFixture]
public class AnimalsTest {
    private InteractionScene _scene = null!;

    private static DatapackEntityLoot Loot => DatapackEntityLoot.Load(VanillaPack.Source, Minecraft.Data.Generated.VanillaRegistry.Data);

    private void Scene(params ScopedFeature[] features) {
        _scene = new InteractionScene(features);
        _scene.World.Random = new LegacyRandomSource(1234);
    }

    [TearDown]
    public void TearDown() {
        _scene?.Server.Stop();
    }

    private void AdvanceTicks(int count) {
        for (int i = 0; i < count; i++) {
            typeof(ManagedMinecraftServer)
                .GetProperty(nameof(ManagedMinecraftServer.CurrentTick))!
                .SetValue(_scene.Server, _scene.Server.CurrentTick + 1);

            _scene.Server.Events.CallEvent(new ServerTickEvent {
                Delta = TimeSpan.FromMilliseconds(50),
                TargetDelta = TimeSpan.FromMilliseconds(50),
                Server = _scene.Server
            });
        }
    }

    private T Spawn<T>(T animal, double x = 0.5, double z = 0.5) where T : AgeableMob {
        animal.Position = new Vec3<double>(x, _scene.FloorY + 1, z);
        animal.OnGround = true;
        animal.SetWorld(_scene.World);
        return animal;
    }

    private void Interact(Entity target, Hand hand = Hand.MainHand) {
        _scene.Player.HandlePacket(ServerBoundInteractPacket.Interact(target.NetId, hand, false));
    }

    private ItemStack Held => _scene.Player.GetItemInHand(Hand.MainHand);

    private string[] Dropped() {
        return _scene.World.Entities.GetEntities().OfType<ItemEntity>()
            .Select(item => $"{item.Item!.Type.Identifier}*{item.Item.Count}")
            .Order()
            .ToArray();
    }

    private int Experience() {
        return _scene.World.Entities.GetEntities()
            .Where(entity => entity.Type.Identifier == EntityType.ExperienceOrb.Identifier)
            .Sum(orb => ((ExperienceOrbMeta)orb.Meta).Experience ?? 0);
    }

    // ------------------------------------------------------------------ feeding

    [Test]
    public void TestFeedingAnAdultPutsItInLoveAndTakesOneItem() {
        Scene(new AnimalBreedingFeature());
        Cow cow = Spawn(new Cow());
        _scene.HoldMainHand(new ItemStack(Item.Wheat, 3));

        Interact(cow);

        Assert.That(cow.InLove, Is.EqualTo(Animal.InLoveTicks));
        Assert.That(cow.LoveCause, Is.SameAs(_scene.Player));
        Assert.That(Held.Count, Is.EqualTo(2));
    }

    /// <summary>An animal already in love is not food's business, so the wheat stays in the hand.</summary>
    [Test]
    public void TestAnAnimalInLoveDoesNotEatAgain() {
        Scene(new AnimalBreedingFeature());
        Cow cow = Spawn(new Cow());
        _scene.HoldMainHand(new ItemStack(Item.Wheat, 3));

        Interact(cow);
        Interact(cow);

        Assert.That(Held.Count, Is.EqualTo(2));
    }

    [Test]
    public void TestTheWrongFoodDoesNothing() {
        Scene(new AnimalBreedingFeature());
        Pig pig = Spawn(new Pig());
        _scene.HoldMainHand(new ItemStack(Item.Wheat, 3));

        Interact(pig);

        Assert.That(pig.InLove, Is.Zero);
        Assert.That(Held.Count, Is.EqualTo(3));
    }

    /// <summary>
    /// A baby fed grows a tenth of what is left: 24000 ticks is 1200 seconds, a tenth of that is 120,
    /// which is 2400 ticks, and the same amount is banked as forced age.
    /// </summary>
    [Test]
    public void TestFeedingABabyGrowsItATenth() {
        Scene(new AnimalBreedingFeature());
        Sheep lamb = Spawn(new Sheep { IsBaby = true });
        _scene.HoldMainHand(new ItemStack(Item.Wheat, 3));

        Interact(lamb);

        Assert.That(lamb.Age, Is.EqualTo(AgeableMob.BabyStartAge + 2400));
        Assert.That(lamb.ForcedAge, Is.EqualTo(2400));
        Assert.That(lamb.ForcedAgeTimer, Is.EqualTo(40));
        Assert.That(lamb.InLove, Is.Zero);
    }

    [Test]
    public void TestAnAdultOnCooldownCannotBeFed() {
        Scene(new AnimalBreedingFeature());
        Chicken chicken = Spawn(new Chicken { Age = AgeableMob.ParentAgeAfterBreeding });
        _scene.HoldMainHand(new ItemStack(Item.WheatSeeds, 3));

        Interact(chicken);

        Assert.That(chicken.InLove, Is.Zero);
        Assert.That(Held.Count, Is.EqualTo(3));
    }

    [Test]
    public void TestLoveCountsDownAndAHitEndsIt() {
        Scene(new AnimalBreedingFeature());
        Cow cow = Spawn(new Cow());
        cow.SetInLove(null);

        AdvanceTicks(10);
        Assert.That(cow.InLove, Is.EqualTo(Animal.InLoveTicks - 10));

        cow.Damage(1.0f);
        Assert.That(cow.InLove, Is.Zero);
    }

    // ------------------------------------------------------------------ breeding and growing

    [Test]
    public void TestTwoAnimalsInLoveMakeABaby() {
        Scene(new PhysicsFeature(), new VanillaMobAiFeature(), new AnimalBreedingFeature(), new MobAgeingFeature());
        Cow first = Spawn(new Cow(), 0.5, 0.5);
        Cow second = Spawn(new Cow(), 2.5, 0.5);
        first.SetInLove(null);
        second.SetInLove(null);

        AdvanceTicks(200);

        Cow[] babies = _scene.World.Entities.GetEntities().OfType<Cow>().Where(cow => cow.IsBaby).ToArray();
        Assert.That(babies, Has.Length.EqualTo(1));
        Assert.That(first.IsInLove || second.IsInLove, Is.False);
        Assert.That(first.Age, Is.GreaterThan(0).And.LessThanOrEqualTo(AgeableMob.ParentAgeAfterBreeding));
        Assert.That(second.Age, Is.EqualTo(first.Age));
        Assert.That(Experience(), Is.InRange(1, 7));
        Assert.That(((AgeableMobMeta)babies[0].Meta).Baby, Is.True);
    }

    [Test]
    public void TestABabyGrowsUpAndItsBoxWithIt() {
        Scene(new MobAgeingFeature());
        Cow calf = Spawn(new Cow { Age = -3 });
        Assert.That(calf.BbWidth, Is.EqualTo((float)EntityType.Cow.Width * 0.5f));

        AdvanceTicks(3);

        Assert.That(calf.IsBaby, Is.False);
        Assert.That(((AgeableMobMeta)calf.Meta).Baby, Is.False);
        Assert.That(calf.BoundingBox.Size.X, Is.EqualTo((double)(float)EntityType.Cow.Width));
    }

    [Test]
    public void TestWithoutTheFeatureABabyStaysABaby() {
        Scene();
        Cow calf = Spawn(new Cow { Age = -3 });

        AdvanceTicks(10);

        Assert.That(calf.Age, Is.EqualTo(-3));
    }

    // ------------------------------------------------------------------ death

    private void Kill(LivingEntity victim, Entity? attacker) {
        DamageSource source = attacker switch {
            Player player => new DamageSource(DamageType.PlayerAttack) { Attacker = player, Direct = player },
            null => new DamageSource(DamageType.Generic),
            _ => new DamageSource(DamageType.MobAttack) { Attacker = attacker, Direct = attacker }
        };

        victim.Damage(source, 1000.0f);
        AdvanceTicks(3);
    }

    private ScopedFeature[] DeathFeatures => [new DeathFeature(), new MobLootFeature(Loot), new MobExperienceFeature()];

    [Test]
    public void TestACowKilledByAPlayerDropsBeefAndExperience() {
        Scene(DeathFeatures);
        Cow cow = Spawn(new Cow());

        Kill(cow, _scene.Player);

        string[] drops = Dropped();
        Assert.That(drops.Any(drop => drop.StartsWith("minecraft:beef*")), Is.True, string.Join(", ", drops));
        Assert.That(drops.All(drop => drop.StartsWith("minecraft:beef*") || drop.StartsWith("minecraft:leather*")),
            Is.True, string.Join(", ", drops));
        Assert.That(Experience(), Is.InRange(1, 3));
    }

    [Test]
    public void TestAKillNobodyWasCreditedWithDropsLootButNoExperience() {
        Scene(DeathFeatures);
        Pig pig = Spawn(new Pig());

        Kill(pig, null);

        Assert.That(Dropped().Any(drop => drop.StartsWith("minecraft:porkchop*")), Is.True);
        Assert.That(Experience(), Is.Zero);
    }

    [Test]
    public void TestABurningAnimalDropsCookedMeat() {
        Scene(DeathFeatures);
        Chicken chicken = Spawn(new Chicken());
        EntityFluids.IgniteForTicks(chicken, 100);

        Kill(chicken, _scene.Player);

        Assert.That(Dropped().Any(drop => drop.StartsWith("minecraft:cooked_chicken*")), Is.True,
            string.Join(", ", Dropped()));
    }

    [Test]
    public void TestABabyDropsNothing() {
        Scene(DeathFeatures);
        Cow calf = Spawn(new Cow { IsBaby = true });

        Kill(calf, _scene.Player);

        Assert.That(Dropped(), Is.Empty);
        Assert.That(Experience(), Is.Zero);
    }

    [Test]
    public void TestASheepDropsItsOwnWoolAndAShornOneNone() {
        Scene(DeathFeatures);
        Sheep red = Spawn(new Sheep { Color = DyeColor.Red });
        Sheep bare = Spawn(new Sheep { Color = DyeColor.Blue, Sheared = true }, 4.5);

        Kill(red, _scene.Player);
        Kill(bare, _scene.Player);

        string[] drops = Dropped();
        Assert.That(drops, Does.Contain("minecraft:red_wool*1"));
        Assert.That(drops.Any(drop => drop.Contains("blue_wool")), Is.False);
    }

    /// <summary>A cancelled death is not a death: nothing drops, the same as the block drops.</summary>
    [Test]
    public void TestACancelledDeathDropsNothing() {
        Scene(DeathFeatures);
        _scene.Server.Events.AddListener<EntityDeathEvent>(e => e.Cancelled = true);
        Cow cow = Spawn(new Cow());

        Kill(cow, _scene.Player);

        Assert.That(Dropped(), Is.Empty);
        Assert.That(Experience(), Is.Zero);
    }

    // ------------------------------------------------------------------ cows, sheep and chickens

    [Test]
    public void TestMilkingACowFillsABucket() {
        Scene(new CowMilkingFeature());
        Cow cow = Spawn(new Cow());
        _scene.HoldMainHand(new ItemStack(Item.Bucket));

        Interact(cow);

        Assert.That(Held.Type.Identifier, Is.EqualTo(Item.MilkBucket.Identifier));
    }

    [Test]
    public void TestACalfCannotBeMilked() {
        Scene(new CowMilkingFeature());
        Cow calf = Spawn(new Cow { IsBaby = true });
        _scene.HoldMainHand(new ItemStack(Item.Bucket));

        Interact(calf);

        Assert.That(Held.Type.Identifier, Is.EqualTo(Item.Bucket.Identifier));
    }

    [Test]
    public void TestShearingDropsWoolOfTheSheepsColourOnce() {
        Scene(new SheepShearingFeature(Loot));
        Sheep sheep = Spawn(new Sheep { Color = DyeColor.Lime });
        _scene.HoldMainHand(new ItemStack(Item.Shears));

        Interact(sheep);
        int first = Dropped().Length;
        Interact(sheep);

        Assert.That(sheep.Sheared, Is.True);
        Assert.That(first, Is.InRange(1, 3));
        Assert.That(Dropped(), Has.Length.EqualTo(first));
        Assert.That(Dropped(), Is.All.EqualTo("minecraft:lime_wool*1"));
    }

    [Test]
    public void TestEatingRegrowsWoolAndHurriesALamb() {
        Sheep sheep = new() { Sheared = true };
        sheep.Ate();
        Assert.That(sheep.Sheared, Is.False);

        Sheep lamb = new() { IsBaby = true };
        lamb.Ate();
        Assert.That(lamb.Age, Is.EqualTo(AgeableMob.BabyStartAge + 60 * 20));
    }

    [Test]
    public void TestAChickenLaysItsVariantsEgg() {
        Scene(new ChickenEggFeature(Loot));
        Chicken chicken = Spawn(new Chicken { EggTime = 1 });

        AdvanceTicks(1);

        Assert.That(Dropped(), Is.EqualTo(new[] { "minecraft:egg*1" }));
        Assert.That(chicken.EggTime, Is.InRange(6000, 11999));
    }

    // ------------------------------------------------------------------ spawn eggs

    [Test]
    public void TestASpawnEggPutsItsMobOnTheClickedBlock() {
        Scene(new SpawnEggFeature());
        _scene.HoldMainHand(new ItemStack(Item.CowSpawnEgg, 2));

        _scene.RightClick(_scene.Floor);

        Cow cow = _scene.World.Entities.GetEntities().OfType<Cow>().Single();
        Assert.That(cow.Position, Is.EqualTo(new Vec3<double>(0.5, _scene.FloorY + 1, 0.5)));
        Assert.That(cow.IsBaby, Is.False);
        Assert.That(Held.Count, Is.EqualTo(1));
    }

    [Test]
    public void TestASpawnEggOnItsOwnKindMakesABaby() {
        Scene(new SpawnEggFeature());
        Sheep parent = Spawn(new Sheep());
        _scene.HoldMainHand(new ItemStack(Item.SheepSpawnEgg));

        Interact(parent);

        Assert.That(_scene.World.Entities.GetEntities().OfType<Sheep>().Count(sheep => sheep.IsBaby), Is.EqualTo(1));
        Assert.That(Held.IsAir(), Is.True);
    }

    [Test]
    public void TestASpawnEggOnAnotherKindDoesNothing() {
        Scene(new SpawnEggFeature());
        Spawn(new Pig());
        _scene.HoldMainHand(new ItemStack(Item.SheepSpawnEgg));

        Interact(_scene.World.Entities.GetEntities().OfType<Pig>().Single());

        Assert.That(_scene.World.Entities.GetEntities().OfType<Sheep>(), Is.Empty);
        Assert.That(Held.Count, Is.EqualTo(1));
    }
}
