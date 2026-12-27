using System.IO.Compression;
using System.Reflection;
using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Ai.Goals.Monsters;
using ManagedServer.Ai.Navigation;
using ManagedServer.Ai.Vanilla;
using ManagedServer.Entities.Types;
using ManagedServer.Features;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Monsters;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Physics;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Monsters;

/// <summary>
/// Replays <c>Conformance/hostiles.sh</c>, which drives the real vanilla mob classes over built scenes,
/// against the same scenes here. What each section covers is said on its test.
/// </summary>
[TestFixture]
public class HostileConformanceTest {
    private const string Fixture = "Monsters/vanilla-hostiles.txt.gz";

    private static readonly Lazy<Dictionary<string, List<string[]>>> Sections = new(() => {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        using FileStream file = File.OpenRead(path);
        using GZipStream unzipped = new(file, CompressionMode.Decompress);
        using StreamReader reader = new(unzipped);

        Dictionary<string, List<string[]>> sections = [];
        while (reader.ReadLine() is { } line) {
            string[] parts = line.Split(' ');
            if (!sections.TryGetValue(parts[0], out List<string[]>? list)) {
                sections[parts[0]] = list = [];
            }

            list.Add(parts);
        }

        return sections;
    });

    internal static List<string[]> Section(string name) => Sections.Value.GetValueOrDefault(name) ?? [];

    internal static double Bits(string hex) => BitConverter.Int64BitsToDouble(Convert.ToInt64(hex, 16));

    /// <summary>A world whose blocks are a map in game coordinates, everything else air.</summary>
    internal sealed class SceneProvider(Dictionary<Vec3<int>, uint> blocks) : PerBlockTerrainProvider {
        public override uint GetBlock(int x, int y, int z) {
            return blocks.TryGetValue(new Vec3<int>(x, y - 64, z), out uint state) ? state : Block.Air.StateId;
        }
    }

    internal sealed class Scene : IDisposable {
        public ManagedMinecraftServer Server { get; }
        public World World { get; }

        public Scene(Dictionary<Vec3<int>, uint> blocks, bool placementRules = false) {
            Server = new ManagedMinecraftServer();
            Server.LogAction = _ => { };
            if (placementRules) {
                Server.AddFeature(new VanillaPlacementRulesFeature());
            }

            World = Server.CreateWorld(new SceneProvider(blocks), "minecraft:overworld", new FullBrightLightingProvider());
            for (int x = -3; x <= 2; x++) {
                for (int z = -3; z <= 2; z++) {
                    World.LoadChunk(new Vec2<int>(x, z)).Wait();
                }
            }
        }

        public void Dispose() => Server.Stop();
    }

    /// <summary>The harness's <c>wallScene</c>: a floor at y -1 and a wall three high at x 3, z -2 to 2.</summary>
    internal static Dictionary<Vec3<int>, uint> WallScene() {
        Dictionary<Vec3<int>, uint> blocks = [];
        for (int x = -4; x <= 8; x++) {
            for (int z = -4; z <= 4; z++) {
                blocks[new Vec3<int>(x, -1, z)] = Block.Stone.StateId;
            }
        }

        for (int y = 0; y < 3; y++) {
            for (int z = -2; z <= 2; z++) {
                blocks[new Vec3<int>(3, y, z)] = Block.Stone.StateId;
            }
        }

        return blocks;
    }

    /// <summary>The harness's <c>prepare</c>: entity id one, a seeded random, facing a given way, on the ground.</summary>
    internal static T Prepare<T>(T mob, World world, double x, double y, double z, float yaw, long seed) where T : Mob {
        typeof(Entity).GetProperty(nameof(Entity.NetId))!.SetValue(mob, 1);
        mob.Random = new LegacyRandomSource(seed);
        mob.Position = new Vec3<double>(x, y, z);
        mob.LastTickPosition = mob.Position;
        mob.Yaw = Angle.FromDegrees(yaw);
        mob.HeadYaw = Angle.FromDegrees(yaw);
        mob.BodyYaw = Angle.FromDegrees(yaw);
        mob.OnGround = true;
        mob.SetWorld(world);
        return mob;
    }

    /// <summary>
    /// The synched data indices and serialisers the client decodes these fields with. A wrong index is
    /// a spider that never animates climbing, or a slime drawn the wrong size.
    /// </summary>
    [Test]
    public void TestSynchedDataIsWhereVanillaPutsIt() {
        Dictionary<string, (int Id, MetaFieldType Type)> ours = new() {
            ["Spider DATA_FLAGS_ID"] = Field(new SpiderMeta(1).CreateContainer(), 16),
            ["Enderman DATA_CARRY_STATE"] = Field(new EndermanMeta(Optional<Minecraft.Data.Blocks.IBlock>.Empty, true, true).CreateContainer(), 16),
            ["Enderman DATA_CREEPY"] = Field(new EndermanMeta(Optional<Minecraft.Data.Blocks.IBlock>.Empty, true, true).CreateContainer(), 17),
            ["Enderman DATA_STARED_AT"] = Field(new EndermanMeta(Optional<Minecraft.Data.Blocks.IBlock>.Empty, true, true).CreateContainer(), 18),
            ["AbstractCubeMob ID_SIZE"] = Field(new CubeMobMeta(2).CreateContainer(), 18)
        };

        List<string[]> meta = Section("META");
        Assert.That(meta, Has.Count.EqualTo(ours.Count));
        foreach (string[] line in meta) {
            (int id, MetaFieldType type) = ours[line[1] + " " + line[2]];
            Assert.That((id, (int)type), Is.EqualTo((int.Parse(line[3]), int.Parse(line[4]))), string.Join(' ', line));
        }
    }

    private static (int, MetaFieldType) Field(EntityMetaContainer container, int index) {
        return (index, container.Fields[index].Type);
    }

    /// <summary>
    /// A spider and a cave spider with no goals, the move control aimed past a wall, for sixty ticks from
    /// three starting z: square on, at a block edge and near the wall's end. Covers the climb (the flag
    /// from the horizontal collision, the 0.15 clamp, the 0.2 lift after the move and gravity on top of
    /// it), going over the top and the narrower cave spider's box. Not covered: ladders, a spider that
    /// is jumping, and the climb under a ceiling.
    /// </summary>
    [Test]
    public void TestSpiderClimbsAWallAsVanillaDoes() {
        List<string[]> lines = Section("CLIMB");
        Assert.That(lines, Has.Count.EqualTo(360));

        List<string> failures = [];
        foreach (IGrouping<string, string[]> run in lines.GroupBy(line => line[1])) {
            string[] name = run.Key.Split('_');
            bool cave = run.Key.StartsWith("cave_spider");
            double startZ = double.Parse(name[^1], System.Globalization.CultureInfo.InvariantCulture);

            using Scene scene = new(WallScene());
            Spider spider = Prepare(cave ? new CaveSpider() : new Spider(), scene.World, 0.5, 0.0, startZ, -90.0f, 1);

            foreach (string[] line in run) {
                spider.MoveControl.SetWantedPosition(6.5, 3.0, startZ, 1.0);
                spider.TickCount++;
                EntityPhysics.Tick(scene.World, spider);
                spider.Climbing = spider.HorizontalCollision;

                string ours = $"{Hex(spider.Position)} {Hex(spider.Velocity)} {(spider.Climbing ? "true" : "false")} "
                              + (spider.HorizontalCollision ? "true" : "false");
                string theirs = string.Join(' ', line[3..]);
                if (ours != theirs) {
                    failures.Add($"{run.Key} tick {line[2]}: vanilla {Describe(line[3..])}, ours {Describe(ours.Split(' '))}");
                    break;
                }
            }
        }

        Assert.That(failures, Is.Empty, string.Join('\n', failures));
    }

    private static float FloatBits(string hex) => BitConverter.Int32BitsToSingle(Convert.ToInt32(hex, 16));

    private static string Hex(float value) => BitConverter.SingleToInt32Bits(value).ToString("x");

    private static void SetPrivate(object target, string name, object? value) {
        Type? type = target.GetType();
        while (type != null) {
            if (type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) is { } field) {
                field.SetValue(target, value);
                return;
            }

            if (type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is { } property) {
                property.GetSetMethod(true)!.Invoke(target, [value]);
                return;
            }

            type = type.BaseType;
        }

        throw new MissingMemberException(target.GetType().Name, name);
    }

    /// <summary>
    /// <c>LeapAtTargetGoal.start</c> from a spider moving three ways towards seven targets, two of them
    /// within the 1.0E-7 a leap is not normalised under. Covers the push and the velocity it keeps.
    /// </summary>
    [Test]
    public void TestLeapIsVanillas() {
        List<string[]> lines = Section("LEAP");
        Assert.That(lines, Has.Count.EqualTo(21));

        using Scene scene = new(WallScene());
        foreach (string[] line in lines) {
            Spider spider = Prepare(new Spider(), scene.World, 0.25, 0.0, -0.75, 0.0f, 1);
            spider.Velocity = new Vec3<double>(Bits(line[4]), Bits(line[5]), Bits(line[6]));
            Spider target = new() { Position = new Vec3<double>(0.25 + Bits(line[2]), 0.0, -0.75 + Bits(line[3])) };

            LeapAtTargetGoal goal = new(spider, 0.4f);
            SetPrivate(goal, "_target", target);
            goal.Start();

            Assert.That(Hex(spider.Velocity), Is.EqualTo(string.Join(' ', line[7..10])), $"case {line[1]}");
        }
    }

    /// <summary>
    /// <c>WallClimberNavigation.tick</c> with no route: aiming straight at the remembered block, or
    /// forgetting it once within a body width of its centre or of the column above it. Both spider
    /// widths, three destinations, eight standing points. Not covered: the route half, which is the
    /// ground navigation's.
    /// </summary>
    [Test]
    public void TestWallClimberAimsWhereVanillaDoes() {
        List<string[]> lines = Section("NAV");
        Assert.That(lines, Has.Count.EqualTo(48));

        using Scene scene = new(WallScene());
        foreach (string[] line in lines) {
            Spider spider = line[2] == "spider" ? new Spider() : new CaveSpider();
            Prepare(spider, scene.World, Bits(line[6]), Bits(line[7]), Bits(line[8]), 0.0f, 1);
            WallClimberNavigation navigation = (WallClimberNavigation)spider.Navigation;
            SetPrivate(navigation, nameof(WallClimberNavigation.PathToPosition),
                new Vec3<int>(int.Parse(line[3]), int.Parse(line[4]), int.Parse(line[5])));
            SetPrivate(navigation, nameof(PathNavigation.SpeedModifier), 0.85);
            navigation.Tick();

            string ours = $"{(spider.MoveControl.HasWanted ? "wanted" : "none")} {Hex(spider.MoveControl.WantedX)} "
                          + $"{Hex(spider.MoveControl.WantedY)} {Hex(spider.MoveControl.WantedZ)} "
                          + (navigation.PathToPosition != null ? "true" : "false");
            Assert.That(ours, Is.EqualTo(string.Join(' ', line[9..])), $"case {line[1]}");
        }
    }

    /// <summary>
    /// A slime of sizes 1, 2 and 4 and a magma cube of 1 and 3, with their own goals and nothing to
    /// fight, on a flat floor for 240 ticks. Covers the jump delay and its draws (a magma cube's four
    /// times longer), the random headings and the target goals' draws between them, the jump itself and
    /// the air speed that carries it, and the landing draws. Not covered: chasing a target, liquids.
    /// </summary>
    [Test]
    public void TestCubeMobsJumpAsVanillaDoes() {
        List<string[]> lines = Section("CUBE");
        Assert.That(lines, Has.Count.EqualTo(1200));

        MethodInfo tick = typeof(Entity).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        List<string> failures = [];
        int run = 0;
        foreach (IGrouping<string, string[]> group in lines.GroupBy(line => line[1])) {
            string[] name = group.Key.Split('_');
            using Scene scene = new(FloorScene());
            AbstractCubeMob cube = name[0] == "slime" ? new Slime() : new MagmaCube();
            cube.SetSize(int.Parse(name[^1]), true);
            Prepare(cube, scene.World, 0.5, 0.0, 0.5, 0.0f, 7 + run++);
            cube.WasOnGround = true;
            MobAiRegistry.Vanilla.Apply(cube);

            foreach (string[] line in group) {
                tick.Invoke(cube, null);
                EntityPhysics.Tick(scene.World, cube);

                string ours = $"{Hex(cube.Position)} {Hex(cube.Velocity)} {Hex(cube.Yaw.DegreesF)} {(cube.OnGround ? "true" : "false")}";
                if (ours != string.Join(' ', line[3..])) {
                    failures.Add($"{group.Key} tick {line[2]}: vanilla {Describe(line[3..])}, ours {Describe(ours.Split(' '))}");
                    break;
                }
            }
        }

        Assert.That(failures, Is.Empty, string.Join('\n', failures));
    }

    internal static Dictionary<Vec3<int>, uint> FloorScene() {
        Dictionary<Vec3<int>, uint> blocks = [];
        for (int x = -40; x <= 40; x++) {
            for (int z = -40; z <= 40; z++) {
                blocks[new Vec3<int>(x, -1, z)] = Block.Stone.StateId;
            }
        }

        return blocks;
    }

    /// <summary>
    /// <c>AbstractCubeMob.remove</c> on a dead slime and magma cube of sizes 2, 3, 4 and 8, four seeds
    /// each: how many, where, facing which way and how big. Not covered: what a child copies from its
    /// parent, which is a list of assignments.
    /// </summary>
    [Test]
    public void TestSplitsAreVanillas() {
        List<string[]> lines = Section("SPLIT");
        using Scene scene = new(FloorScene());

        foreach (IGrouping<string, string[]> group in lines.GroupBy(line => line[1])) {
            string[] first = group.First();
            AbstractCubeMob parent = first[2] == "slime" ? new Slime() : new MagmaCube();
            parent.SetSize(int.Parse(first[3]), true);
            parent.Random = new LegacyRandomSource(long.Parse(first[4]));
            parent.Position = new Vec3<double>(1.3, 0.25, -2.7);
            parent.Health = 0.0f;

            List<AbstractCubeMob> children = SlimeSplitFeature.Split(scene.World, parent);
            List<string> ours = children.Select((child, i) =>
                $"{i} {Hex(child.Position)} {Hex(child.Yaw.DegreesF)} {child.Size}").ToList();
            List<string> theirs = group.Where(line => line[5] != "none").Select(line => string.Join(' ', line[5..])).ToList();
            Assert.That(ours, Is.EqualTo(theirs), $"case {group.Key}: {string.Join(' ', first[2..5])}");

            foreach (AbstractCubeMob child in children) {
                child.Despawn();
            }
        }
    }

    /// <summary>The harness's <c>roughScene</c>.</summary>
    internal static Dictionary<Vec3<int>, uint> RoughScene() {
        Dictionary<Vec3<int>, uint> blocks = [];
        for (int x = -48; x <= 48; x++) {
            for (int z = -48; z <= 48; z++) {
                int h = Mth.FloorMod(x * 7 + z * 13, 11) == 0 ? 3 : 0;
                for (int y = -1; y < h; y++) {
                    blocks[new Vec3<int>(x, y, z)] = Block.Stone.StateId;
                }

                if (x is >= 4 and <= 12 && z is >= -6 and <= 6) {
                    blocks[new Vec3<int>(x, -1, z)] = Block.Water.StateId;
                    blocks[new Vec3<int>(x, -2, z)] = Block.Stone.StateId;
                }

                if (x is <= -10 and >= -20 && z is >= 0 and <= 10) {
                    blocks[new Vec3<int>(x, -1, z)] = Block.MagmaBlock.StateId;
                }

                if (x >= 20 && z >= 20) {
                    blocks[new Vec3<int>(x, -1, z)] = Block.Bedrock.StateId;
                }

                if (x <= -25 && z <= -25) {
                    blocks[new Vec3<int>(x, 2, z)] = Block.Stone.StateId;
                }
            }
        }

        return blocks;
    }

    /// <summary>
    /// <c>Enderman.teleport()</c> for sixty seeds and <c>teleportTowards</c> for thirty, over towers, a
    /// pool, magma, bedrock and an overhang: whether it landed and where. Covers the target draws, the
    /// column drop to <c>entities_can_teleport_to</c>, the box checks for blocks and liquid, the two
    /// avoidance tags and the water underneath rule. Not covered: entities in the way, the world border.
    /// </summary>
    [Test]
    public void TestEndermanTeleportsWhereVanillaDoes() {
        List<string[]> lines = Section("TP");
        Assert.That(lines, Has.Count.EqualTo(90));

        using Scene scene = new(RoughScene());
        foreach (string[] line in lines) {
            Enderman enderman = Prepare(new Enderman(), scene.World, 0.5, 0.0, 0.5, 0.0f, long.Parse(line[2]));
            bool ok;
            if (line[1] == "random") {
                ok = enderman.Teleport();
            }
            else {
                Spider towards = new() { Position = new Vec3<double>(Bits(line[7]), Bits(line[8]), Bits(line[9])) };
                ok = enderman.TeleportTowards(towards);
            }

            Assert.That($"{(ok ? "true" : "false")} {Hex(enderman.Position)}", Is.EqualTo(string.Join(' ', line[3..7])),
                $"{line[1]} seed {line[2]}");
            enderman.Despawn();
        }
    }

    /// <summary>
    /// <c>isLookingAtMe</c> as the stare check asks it, from eight places and 81 aims around the
    /// enderman's eye each: the narrowing cone and the collider sight line, a wall in some of the way.
    /// The looker is a zombie on both sides, a player being out of the harness's reach; only its eye
    /// height differs from a player's. Then the disguise tag's contents.
    /// </summary>
    [Test]
    public void TestStareCheckIsVanillas() {
        List<string[]> lines = Section("STARE");
        Assert.That(lines, Has.Count.EqualTo(648));

        using Scene scene = new(WallScene());
        Enderman enderman = Prepare(new Enderman(), scene.World, 0.5, 0.0, 0.5, 0.0f, 1);
        Mob zombie = new(EntityType.Zombie);
        zombie.SetWorld(scene.World);

        List<string> failures = [];
        foreach (string[] line in lines) {
            zombie.Position = new Vec3<double>(Bits(line[2]), Bits(line[3]), Bits(line[4]));
            zombie.HeadYaw = Angle.FromDegrees(FloatBits(line[5]));
            zombie.Yaw = zombie.HeadYaw;
            zombie.Pitch = Angle.FromDegrees(FloatBits(line[6]));

            bool ours = MobGeometry.IsLookingAt(zombie, enderman, 0.025, true, MobGeometry.EyeY(enderman));
            if ((ours ? "true" : "false") != line[7]) {
                failures.Add($"case {line[1]}: vanilla {line[7]}");
            }
        }

        Assert.That(failures, Is.Empty, string.Join('\n', failures.Take(20)));

        string[] gaze = Section("GAZE").Single()[1..];
        Minecraft.Registry.MinecraftRegistry registry = scene.Server.Registry;
        string[] ourGaze = registry.Items.Tags[MonsterTags.GazeDisguiseEquipment].GetValueIds(registry)
            .Select(id => id.ToString()).Order().ToArray();
        Assert.That(ourGaze, Is.EqualTo(gaze.Order().ToArray()));
    }

    /// <summary>The harness's <c>gardenScene</c>.</summary>
    internal static Dictionary<Vec3<int>, uint> GardenScene() {
        Dictionary<Vec3<int>, uint> blocks = [];
        for (int x = -6; x <= 6; x++) {
            for (int z = -6; z <= 6; z++) {
                blocks[new Vec3<int>(x, -1, z)] = (x + z) % 3 == 0 ? Block.Dirt.StateId : Block.GrassBlock.StateId;
                blocks[new Vec3<int>(x, -2, z)] = Block.Dirt.StateId;
            }
        }

        for (int x = -2; x <= 2; x++) {
            for (int z = -2; z <= 2; z++) {
                if ((x != 0 || z != 0) && Mth.FloorMod(x * 5 + z * 3, 3) != 0) {
                    blocks[new Vec3<int>(x, Mth.FloorMod(x - z, 3), z)] =
                        Mth.FloorMod(x + z, 2) == 0 ? Block.GrassBlock.StateId : Block.Gravel.StateId;
                }
            }
        }

        blocks[new Vec3<int>(1, 0, 1)] = Block.Poppy.StateId;
        blocks[new Vec3<int>(-1, 0, 0)] = Block.Dandelion.StateId;
        blocks[new Vec3<int>(0, 0, -2)] = Block.StoneSlab.StateId;
        blocks[new Vec3<int>(2, 1, 0)] = Block.Melon.StateId;
        blocks[new Vec3<int>(2, 0, 0)] = Block.Stone.StateId;
        blocks[new Vec3<int>(-2, 0, -1)] = Block.OakLog.StateId;
        blocks[new Vec3<int>(-2, 1, -1)] = Block.Pumpkin.StateId;
        blocks[new Vec3<int>(1, 0, -1)] = Block.Bedrock.StateId;
        blocks[new Vec3<int>(1, 1, -1)] = Block.Snow.StateId;
        blocks[new Vec3<int>(-1, 0, 1)] = Block.Sand.StateId;
        blocks[new Vec3<int>(0, -1, 1)] = Block.Bedrock.StateId;
        blocks[new Vec3<int>(0, 1, -1)] = Block.Snow.StateId;
        for (int y = 0; y < 3; y++) {
            blocks[new Vec3<int>(0, y, 2)] = Block.Glass.StateId;
        }

        return blocks;
    }

    /// <summary>
    /// <c>EndermanTakeBlockGoal.tick</c> from three standing points, 120 seeds each: which block it took
    /// and from where. Covers the draws, the holdable tag, and the outline ray that has to reach the
    /// block first, glass and a slab in the way of some. Not covered: <c>canUse</c>'s game rule.
    /// </summary>
    [Test]
    public void TestEndermanTakesWhatVanillaTakes() {
        List<string[]> lines = Section("TAKE");
        Assert.That(lines, Has.Count.EqualTo(360));

        List<string> failures = [];
        foreach (IGrouping<string, string[]> point in lines.GroupBy(line => string.Join(' ', line[2..5]))) {
            using Scene scene = new(GardenScene());
            foreach (string[] line in point) {
                Enderman enderman = Prepare(new Enderman(), scene.World, Bits(line[2]), Bits(line[3]), Bits(line[4]), 0.0f,
                    long.Parse(line[5]));
                List<(Vec3<int> Pos, IBlock Before)> changes = Watch(scene.World, () => new EndermanTakeBlockGoal(enderman).Tick());

                string ours = enderman.CarriedBlock is { } carried
                    ? $"{carried.Identifier} {Coordinates(changes.Single().Pos)}"
                    : "none -";
                if (ours != string.Join(' ', line[6..])) {
                    failures.Add($"case {line[1]}: vanilla {string.Join(' ', line[6..])}, ours {ours}");
                }

                Restore(scene.World, changes);
                enderman.Despawn();
            }
        }

        Assert.That(failures, Is.Empty, string.Join('\n', failures.Take(20)));
    }

    /// <summary>
    /// <c>EndermanLeaveBlockGoal.tick</c> carrying grass, a poppy or a pumpkin from three standing points,
    /// forty seeds each: whether and where it put the block down and as what state. Covers the draws, the
    /// air, full cube, bedrock and survival checks, and the neighbour shape pass that turns a poppy with
    /// nothing to grow in into air, which vanilla then places. Not covered: an entity in the way.
    /// </summary>
    [Test]
    public void TestEndermanLeavesWhatVanillaLeaves() {
        List<string[]> lines = Section("LEAVE");
        Assert.That(lines, Has.Count.EqualTo(360));

        List<string> failures = [];
        using Scene scene = new(GardenScene(), placementRules: true);
        foreach (string[] line in lines) {
            Enderman enderman = Prepare(new Enderman(), scene.World, Bits(line[2]), Bits(line[3]), Bits(line[4]), 0.0f,
                long.Parse(line[5]));
            enderman.CarriedBlock = scene.Server.Registry.Blocks[Identifier.Parse(line[6])];
            List<(Vec3<int> Pos, IBlock Before)> changes = Watch(scene.World, () => new EndermanLeaveBlockGoal(enderman).Tick());

            string ours = enderman.CarriedBlock == null ? "placed " : "kept ";
            ours += changes.Count == 0 ? "-" : $"{Coordinates(changes[0].Pos)}|{StateJson(scene.World.GetBlockOr(changes[0].Pos, Block.Air))}";

            if (ours != string.Join(' ', line[7..])) {
                failures.Add($"case {line[1]}: vanilla {string.Join(' ', line[7..])}, ours {ours}");
            }

            Restore(scene.World, changes);
            enderman.Despawn();
        }

        Assert.That(failures, Is.Empty, string.Join('\n', failures.Take(20)));
    }

    private static string Coordinates(Vec3<int> pos) => $"{pos.X},{pos.Y},{pos.Z}";

    /// <summary>
    /// <c>BlockState.CODEC</c> as the harness prints it: a default state is its bare name, anything else
    /// its properties and then the name.
    /// </summary>
    private static string StateJson(IBlock state) {
        IBlock standard = Minecraft.Data.Generated.VanillaRegistry.Data.Blocks[state.Identifier];
        if (state.StateId == standard.StateId) {
            return $"\"{state.Identifier}\"";
        }

        string properties = string.Join(',', state.ToStateNbt().Children
            .Select(child => $"\"{child.key}\":\"{((NBT.Tags.StringTag)child.child).Value}\""));
        return $"{{\"properties\":{{{properties}}},\"id\":\"{state.Identifier}\"}}";
    }

    /// <summary>Every block write an action makes, with what was there before, in order.</summary>
    private static List<(Vec3<int> Pos, IBlock Before)> Watch(World world, Action action) {
        List<(Vec3<int>, IBlock)> changes = [];
        Action remove = world.Events.AddListener<Events.WorldChangeEvent>(e => changes.Add((e.Position, e.OldState)));
        try {
            action();
        }
        finally {
            remove();
        }

        return changes;
    }

    /// <summary>
    /// Puts back what an action wrote, with no shape updates: the harness builds its scene afresh for
    /// every seed, and a cascade from undoing one write (snow falling off grass taken from under it) would
    /// leave the next seed a different scene.
    /// </summary>
    private static void Restore(World world, List<(Vec3<int> Pos, IBlock Before)> changes) {
        const int quiet = Minecraft.Placement.BlockUpdateFlags.Clients | Minecraft.Placement.BlockUpdateFlags.KnownShape
                          | Minecraft.Placement.BlockUpdateFlags.SkipOnPlace;
        for (int i = changes.Count - 1; i >= 0; i--) {
            world.SetBlock(changes[i].Pos, changes[i].Before, flags: quiet);
        }
    }

    internal static string Hex(Vec3<double> v) => $"{Hex(v.X)} {Hex(v.Y)} {Hex(v.Z)}";

    internal static string Hex(double value) => BitConverter.DoubleToInt64Bits(value).ToString("x");

    internal static string Describe(string[] fields) {
        return string.Join(' ', fields.Select(field =>
            field.Length > 8 || field.All(Uri.IsHexDigit) && field.Length > 4
                ? Bits(field).ToString("R", System.Globalization.CultureInfo.InvariantCulture)
                : field));
    }
}
