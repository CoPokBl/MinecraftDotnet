using System.Reflection;
using ManagedServer.Entities.Types;
using ManagedServer.Features.Basic;
using ManagedServer.Ticking;
using ManagedServer.Ticking.Rules;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Lighting;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Ticking;

/// <summary>
/// The tick machinery itself: what a world schedules and runs, in what order, and that none of it does
/// anything until a rule is registered.
/// </summary>
[TestFixture]
public class BlockTickingTest {
    private static readonly Vec3<int> Origin = GrowthScene.Origin;

    [Test]
    public void ABareServerSchedulesAndRunsNothing() {
        ManagedMinecraftServer server = ManagedMinecraftServer.New();
        server.FeatureHandler.AddFeature(new VanillaPlacementRulesFeature());
        World world = server.CreateWorld(new VoidProvider(), "minecraft:overworld");
        world.LoadChunk(new Vec2<int>(0, 0)).Wait(TimeSpan.FromSeconds(30));

        world.SetBlock(Origin, Block.Farmland);
        world.SetBlock(Origin.Above(), Block.Stone);

        Assert.That(world.BlockTicks.Scheduled.Count, Is.Zero);
        Assert.That(world.GetBlock(Origin).Identifier, Is.EqualTo(Block.Farmland.Identifier));
    }

    [Test]
    public void FarmlandUnderASolidBlockTurnsToDirtOnTheNextTick() {
        GrowthScene scene = new();
        scene.AddPlayer();
        World world = scene.World;
        scene.Put(Origin, Block.Farmland);

        world.SetBlock(Origin.Above(), Block.Stone);
        Assert.That(world.BlockTicks.Scheduled.Count, Is.EqualTo(1));
        Assert.That(world.GetBlock(Origin).Identifier, Is.EqualTo(Block.Farmland.Identifier),
            "the shape update only schedules the tick");

        scene.Tick();
        Assert.That(world.GetBlock(Origin).Identifier, Is.EqualTo(Block.Dirt.Identifier));
        Assert.That(world.BlockTicks.Scheduled.Count, Is.Zero);
    }

    [Test]
    public void ACactusLosingItsSandBreaksATickLater() {
        GrowthScene scene = new();
        scene.AddPlayer();
        World world = scene.World;
        scene.Put(Origin.Below(), Block.Sand);
        scene.Put(Origin, Block.Cactus);

        world.SetBlock(Origin.Below(), Block.Air);
        Assert.That(world.GetBlock(Origin).Identifier, Is.EqualTo(Block.Cactus.Identifier));

        scene.Tick();
        Assert.That(world.GetBlock(Origin).Air, Is.True);
    }

    [Test]
    public void TicksRunByPriorityAndThenInTheOrderTheyWereScheduled() {
        BlockTicks ticks = new();
        Identifier a = "minecraft:a";
        ticks.Schedule(new Vec3<int>(0, 0, 0), a, 0, 1, TickPriority.Normal);
        ticks.Schedule(new Vec3<int>(40, 0, 0), a, 0, 1, TickPriority.High);
        ticks.Schedule(new Vec3<int>(1, 0, 0), a, 0, 1, TickPriority.Normal);
        ticks.Schedule(new Vec3<int>(80, 0, 0), a, 0, 2, TickPriority.ExtremelyHigh);
        ticks.Schedule(new Vec3<int>(41, 0, 0), a, 0, 1, TickPriority.Low);

        List<int> ran = [];
        ticks.Tick(1, 100, _ => true, (pos, _) => ran.Add(pos.X));
        Assert.That(ran, Is.EqualTo(new[] { 40, 0, 1, 41 }));

        ran.Clear();
        ticks.Tick(2, 100, _ => true, (pos, _) => ran.Add(pos.X));
        Assert.That(ran, Is.EqualTo(new[] { 80 }));
    }

    [Test]
    public void TheSameBlockAtTheSamePlaceIsScheduledOnceAndKeepsItsDelay() {
        BlockTicks ticks = new();
        ticks.Schedule(Origin, "minecraft:a", 0, 5, TickPriority.Normal);
        ticks.Schedule(Origin, "minecraft:a", 0, 1, TickPriority.Normal);
        ticks.Schedule(Origin, "minecraft:b", 0, 1, TickPriority.Normal);
        Assert.That(ticks.Count, Is.EqualTo(2));

        List<string> ran = [];
        ticks.Tick(1, 100, _ => true, (_, type) => ran.Add(type.ToString()));
        Assert.That(ran, Is.EqualTo(new[] { "minecraft:b" }));
        Assert.That(ticks.HasScheduledTick(Origin, "minecraft:a"), Is.True);
    }

    [Test]
    public void ATickInAChunkThatIsNotTickingWaits() {
        BlockTicks ticks = new();
        ticks.Schedule(Origin, "minecraft:a", 0, 1, TickPriority.Normal);

        int ran = 0;
        ticks.Tick(1, 100, _ => false, (_, _) => ran++);
        ticks.Tick(5, 100, _ => false, (_, _) => ran++);
        Assert.That(ran, Is.Zero);

        ticks.Tick(6, 100, _ => true, (_, _) => ran++);
        Assert.That(ran, Is.EqualTo(1));
    }

    [Test]
    public void NoPlayerNearbyMeansNothingTicks() {
        GrowthScene scene = new();
        scene.World.BlockTicks.RandomTickSpeed = 4096;
        scene.Put(Origin.Below(), Block.Farmland);
        scene.Put(Origin, Block.Wheat);

        for (int i = 0; i < 20; i++) {
            scene.Tick();
        }

        Assert.That(((IAged)scene.World.GetBlock(Origin)).Age, Is.Zero);
    }

    [Test]
    public void RandomTicksGrowAWheatFieldAndLeaveTheGrownWheatAlone() {
        GrowthScene scene = new();
        scene.AddPlayer();
        World world = scene.World;
        world.BlockTicks.RandomTickSpeed = 4096;

        for (int x = 0; x < 4; x++) {
            scene.Put(Origin.Offset(x, -1, 0), ((IMoist)Block.Farmland).WithMoisture(7));
            scene.Put(Origin.Offset(x, 0, 0), Block.Wheat);
        }

        scene.Put(Origin.Offset(0, -1, 2), Block.Water);

        for (int i = 0; i < 400 && Enumerable.Range(0, 4).Any(x => ((IAged)world.GetBlock(Origin.Offset(x, 0, 0))).Age < 7); i++) {
            scene.Tick();
        }

        Assert.That(Enumerable.Range(0, 4).Select(x => ((IAged)world.GetBlock(Origin.Offset(x, 0, 0))).Age),
            Is.All.EqualTo(7));
        Assert.That(Block.Wheat.WithAge(7).RandomlyTicking, Is.False, "a grown crop is never handed a random tick");
    }

    [Test]
    public void RandomTicksStopWhenTheRulesAreUnregistered() {
        GrowthScene scene = new();
        scene.AddPlayer();
        World world = scene.World;
        world.BlockTicks.RandomTickSpeed = 4096;
        scene.Put(Origin.Below(), Block.Farmland);
        scene.Put(Origin, Block.Wheat);

        scene.Server.FeatureHandler.Feature<VanillaBlockTicksFeature>().Unregister();

        Assert.That(scene.Server.BlockTickRules.IsEmpty, Is.True);
        for (int i = 0; i < 50; i++) {
            scene.Tick();
        }

        Assert.That(((IAged)world.GetBlock(Origin)).Age, Is.Zero);
    }

    [Test]
    public void ACropInTheDarkUnderARoofDoesNotGrow() {
        // The real light engine: a void world is all sky, and the roof makes a dark room under it.
        GrowthScene scene = new(lighting: new CalculatedLightingProvider());
        World world = scene.World;
        for (int x = -2; x <= 2; x++) {
            for (int z = -2; z <= 2; z++) {
                for (int y = -1; y <= 2; y++) {
                    bool wall = Math.Abs(x) == 2 || Math.Abs(z) == 2 || y == -1 || y == 2;
                    if (wall) {
                        scene.Put(Origin.Offset(x, y, z), Block.Stone);
                    }
                }
            }
        }

        scene.Put(Origin.Below(), ((IMoist)Block.Farmland).WithMoisture(7));
        scene.Put(Origin, Block.Wheat);
        Assert.That(world.GetRawBrightness(Origin, 0), Is.LessThan(9));
        Assert.That(world.GetRawBrightness(Origin.Offset(0, 4, 0), 0), Is.EqualTo(15));

        IBlockTickRule rule = scene.TickRule(Block.Wheat)!;
        world.Random = new LegacyRandomSource(1);
        for (int i = 0; i < 500; i++) {
            rule.RandomTick(world.GetBlock(Origin), world, Origin, world.Random);
        }

        Assert.That(((IAged)world.GetBlock(Origin)).Age, Is.Zero);

        // A torch inside lights it past nine.
        scene.Put(Origin.Offset(1, 0, 1), Block.Torch);
        Assert.That(world.GetRawBrightness(Origin, 0), Is.GreaterThanOrEqualTo(9));
        for (int i = 0; i < 500; i++) {
            rule.RandomTick(world.GetBlock(Origin), world, Origin, world.Random);
        }

        Assert.That(((IAged)world.GetBlock(Origin)).Age, Is.GreaterThan(0));
    }

    [Test]
    public void TheSkyDarkensAtNightFromTheOverworldTimeline() {
        GrowthScene scene = new();
        World world = scene.World;

        world.Time = 6000;
        scene.Tick();
        Assert.That(world.SkyDarken, Is.Zero, "noon");

        world.Time = 18000;
        scene.Tick();
        Assert.That(world.SkyDarken, Is.EqualTo(11), "midnight");
    }

    /// <summary>
    /// The trap <c>RuleDispatchTest</c> pins for the placement rules: a subclass's method that is not an
    /// <c>override</c> is one the interface never calls.
    /// </summary>
    [Test]
    public void NoTickOrBonemealRuleDeclaresAHookThatWillNeverBeCalled() {
        GrowthFeatures features = new(new EmptyDatapack());
        List<string> dead = [];
        Check(VanillaBlockTicks.All(features), typeof(IBlockTickRule), dead);
        Check(VanillaBonemealRules.All(features), typeof(IBonemealableRule), dead);
        Assert.That(dead, Is.Empty, string.Join(Environment.NewLine, dead));
    }

    private static void Check<T>(IEnumerable<T> rules, Type contract, List<string> dead) where T : notnull {
        foreach (T rule in rules) {
            Type type = rule.GetType();
            InterfaceMapping map = type.GetInterfaceMap(contract);
            for (int i = 0; i < map.InterfaceMethods.Length; i++) {
                string hook = map.InterfaceMethods[i].Name;
                MethodInfo dispatched = map.TargetMethods[i];
                for (Type? walk = type; walk is not null && walk != dispatched.DeclaringType; walk = walk.BaseType) {
                    if (walk.GetMethod(hook, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly) is not null) {
                        dead.Add($"{type.Name}.{hook} is declared in {walk.Name} and never dispatched to");
                    }
                }
            }
        }
    }
}
