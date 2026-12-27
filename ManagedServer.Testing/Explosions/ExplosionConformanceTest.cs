using System.IO.Compression;
using System.Reflection;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Explosions;
using ManagedServer.Loot;
using ManagedServer.Testing.Terrain;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Blocks;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Explosions;

/// <summary>
/// Replays <c>Conformance/explosion.sh</c>, which ran the real <c>ServerExplosion</c>, <c>PrimedTnt</c>
/// and loot tables over built scenes.
/// <p/>
/// Covered: which positions the ray shell reaches and the order its hash set lists them in, and that it
/// draws one float per ray; <c>getSeenPercent</c> against the real collision shapes; the damage and push
/// <c>hurtEntities</c> gives entities of six sizes, TNT's origin branch included; a primed TNT's every
/// tick on a floor, against a wall, into a pit and onto slime; and every block loot table under three
/// explosion radii, which is <c>survives_explosion</c> and <c>explosion_decay</c>.
/// <p/>
/// Not covered: <c>explosion_knockback_resistance</c> (the harness builds no living entity, so it reads
/// zero on both sides), a block's <c>onExplosionHit</c>, the shuffle and the merged drops (all of which
/// <c>ExplosionTest</c> pins on our side only), and the explode packet, whose wire form the packet
/// conformance run covers.
/// </summary>
[TestFixture]
public class ExplosionConformanceTest {
    private const string Fixture = "Explosions/vanilla-explosion.txt.gz";

    private static readonly MinecraftRegistry Registry = VanillaRegistry.Data;

    private sealed record Scene(string Name, Dictionary<(int, int, int), uint> Blocks, List<string[]> Lines);

    private static readonly Lazy<(List<Scene> Scenes, List<string> Loot)> Parsed = new(Read);

    private static (List<Scene>, List<string>) Read() {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        using FileStream file = File.OpenRead(path);
        using GZipStream unzipped = new(file, CompressionMode.Decompress);
        using StreamReader reader = new(unzipped);

        List<Scene> scenes = [];
        List<string> loot = [];
        while (reader.ReadLine() is { } line) {
            string[] parts = line.Split(' ');
            switch (parts[0]) {
                case "B":
                    scenes.Add(new Scene(parts[1], [], []));
                    break;
                case "K":
                    Dictionary<(int, int, int), uint> blocks = scenes[^1].Blocks;
                    (int, int, int) at = (int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]));
                    uint state = uint.Parse(parts[4]);
                    if (state == 0) {
                        blocks.Remove(at);
                    }
                    else {
                        blocks[at] = state;
                    }

                    break;
                case "L":
                    loot.Add(line);
                    break;
                default:
                    scenes[^1].Lines.Add(parts);
                    break;
            }
        }

        return (scenes, loot);
    }

    private sealed class SceneTerrain(Dictionary<(int, int, int), uint> blocks) : PerBlockTerrainProvider {
        public override uint GetBlock(int x, int y, int z) {
            return blocks.TryGetValue((x, y - 64, z), out uint state) ? state : Block.Air.StateId;
        }
    }

    private ManagedMinecraftServer _server = null!;

    [SetUp]
    public void SetUp() {
        _server = new ManagedMinecraftServer();
        _server.LogAction = _ => { };
    }

    [TearDown]
    public void TearDown() {
        _server.Stop();
    }

    private World Build(Scene scene) {
        World world = _server.CreateWorld(new SceneTerrain(scene.Blocks), "minecraft:overworld", new FullBrightLightingProvider());
        List<Vec2<int>> chunks = [];
        for (int x = -2; x <= 1; x++) {
            for (int z = -2; z <= 1; z++) {
                chunks.Add(new Vec2<int>(x, z));
            }
        }

        world.LoadChunks(chunks.ToArray()).Wait(TimeSpan.FromSeconds(30));
        return world;
    }

    private static double D(string bits) => BitConverter.Int64BitsToDouble(long.Parse(bits));

    private static float F(string bits) => BitConverter.Int32BitsToSingle(int.Parse(bits));

    private static Vec3<double> V(string[] parts, int from) => new(D(parts[from]), D(parts[from + 1]), D(parts[from + 2]));

    [Test]
    public void TestTheShellReachesWhatVanillasDoesInTheSameOrder() {
        List<string> failures = [];
        int cases = 0;

        foreach (Scene scene in Parsed.Value.Scenes) {
            World? world = null;
            foreach (string[] line in scene.Lines.Where(l => l[0] == "X")) {
                world ??= Build(scene);
                cases++;

                Vec3<double> center = V(line, 1);
                float radius = F(line[4]);
                long seed = long.Parse(line[5]);
                world.Random = new LegacyRandomSource(seed);

                Explosion explosion = new(world, null, null, null, center, radius, false, BlockInteraction.Destroy);
                string[] ours = explosion.CalculateExplodedPositions().Select(p => $"{p.X},{p.Y},{p.Z}").ToArray();
                string[] expected = line.Skip(8).ToArray();
                int next = world.Random.NextInt();

                if (!ours.SequenceEqual(expected) || next != int.Parse(line[7])) {
                    int at = ours.Zip(expected).TakeWhile(pair => pair.First == pair.Second).Count();
                    failures.Add($"{scene.Name} r={radius} seed={seed}: {ours.Length} positions against {expected.Length}, "
                                 + $"first difference at {at}, next draw {next} against {line[7]}");
                }
            }
        }

        Assert.That(cases, Is.GreaterThanOrEqualTo(30));
        Assert.That(failures, Is.Empty, string.Join('\n', failures));
    }

    private static IEntityType TypeOf(string id) => Registry.EntityTypes[Identifier.Parse(id)];

    [Test]
    public void TestEntitiesAreSeenHurtAndPushedAsVanillasAre() {
        List<string> failures = [];
        int entities = 0;

        foreach (Scene scene in Parsed.Value.Scenes) {
            World? world = null;
            for (int i = 0; i < scene.Lines.Count; i++) {
                string[] hurt = scene.Lines[i];
                if (hurt[0] != "H") {
                    continue;
                }

                world ??= Build(scene);
                Vec3<double> center = V(hurt, 1);
                float radius = F(hurt[4]);

                List<(Entity Entity, string[] Line)> spawned = [];
                Dictionary<Entity, float> damage = [];
                for (int j = i + 1; j < scene.Lines.Count && scene.Lines[j][0] == "N"; j++) {
                    string[] line = scene.Lines[j];
                    IEntityType type = TypeOf(line[1]);
                    Entity entity = type.Identifier == EntityType.Tnt.Identifier ? new PrimedTnt()
                        : type.Identifier == EntityType.Item.Identifier ? new ItemEntity(new ItemStack(Item.Stone))
                        : new LivingEntity(type);
                    entity.Position = V(line, 2);
                    entity.SetWorld(world);
                    spawned.Add((entity, line));
                }

                // Seen before the blast, which an item does not survive.
                Dictionary<Entity, float> seenBefore = spawned.ToDictionary(s => s.Entity, s => Explosion.GetSeenPercent(center, s.Entity));
                Action remove = world.Events.AddListener<EntityDamageEvent>(e => damage[e.LivingEntity] = e.Amount);
                world.Random = new LegacyRandomSource(1L);
                new Explosion(world, null, null, null, center, radius, false, BlockInteraction.Keep).Explode();
                remove();

                foreach ((Entity entity, string[] line) in spawned) {
                    entities++;
                    float seen = seenBefore[entity];
                    Vec3<double> push = entity.Velocity;
                    Vec3<double> expectedPush = V(line, 8);
                    bool hurtExpected = line[7] != "-";
                    bool damageMatches = entity switch {
                        LivingEntity living => hurtExpected
                            ? damage.TryGetValue(living, out float amount) && amount == F(line[7])
                            : !damage.ContainsKey(living),
                        _ => true
                    };

                    if (seen != F(line[6]) || !damageMatches || push != expectedPush) {
                        string ours = entity is LivingEntity hit && damage.TryGetValue(hit, out float dealt) ? dealt.ToString("R") : "-";
                        string theirs = hurtExpected ? F(line[7]).ToString("R") : "-";
                        failures.Add($"{scene.Name} {line[1]} at {entity.Position}: seen {seen} against {F(line[6])}, "
                                     + $"damage {ours} against {theirs}, push {push} against {expectedPush}");
                    }

                    entity.Despawn();
                }
            }
        }

        Assert.That(entities, Is.GreaterThanOrEqualTo(25));
        Assert.That(failures, Is.Empty, string.Join('\n', failures));
    }

    private static readonly MethodInfo TickMethod = typeof(PrimedTnt).GetMethod("Tick", BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>
    /// <c>tnt_explodes</c> is off on our side so the scene survives every case; the explode call is checked
    /// by its centre, which is the last position a sixteenth of the box up.
    /// </summary>
    [Test]
    public void TestPrimedTntMovesAndBurnsAsVanillasDoes() {
        List<string> failures = [];
        int ticks = 0;
        _server.GameRules.TntExplodes = false;

        foreach (Scene scene in Parsed.Value.Scenes) {
            World? world = null;
            for (int i = 0; i < scene.Lines.Count; i++) {
                string[] start = scene.Lines[i];
                if (start[0] != "T") {
                    continue;
                }

                world ??= Build(scene);
                world.Random = new LegacyRandomSource(long.Parse(start[4]));
                PrimedTnt tnt = new(world, V(start, 1), null);
                world.Spawn(tnt);

                int j = i + 1;
                for (; j < scene.Lines.Count && scene.Lines[j][0] == "t"; j++) {
                    string[] line = scene.Lines[j];
                    TickMethod.Invoke(tnt, null);
                    ticks++;
                    Vec3<double> pos = V(line, 1);
                    Vec3<double> velocity = V(line, 4);
                    bool onGround = line[7] == "1";
                    int fuse = int.Parse(line[8]);
                    if (tnt.Position != pos || tnt.Velocity != velocity || tnt.OnGround != onGround || tnt.Fuse != fuse) {
                        failures.Add($"{string.Join(' ', start)} tick {j - i}: at {tnt.Position} moving {tnt.Velocity} "
                                     + $"ground {tnt.OnGround} fuse {tnt.Fuse}, vanilla at {pos} moving {velocity} "
                                     + $"ground {onGround} fuse {fuse}");
                        break;
                    }
                }

                if (j < scene.Lines.Count && scene.Lines[j][0] == "e") {
                    Vec3<double> center = tnt.Position.WithY(tnt.Position.Y + tnt.BbHeight * 0.0625);
                    if (center != V(scene.Lines[j], 1) || tnt.World != null) {
                        failures.Add($"{string.Join(' ', start)}: explodes at {center} against {V(scene.Lines[j], 1)}");
                    }
                }

                tnt.Despawn();
            }
        }

        Assert.That(failures, Is.Empty, string.Join('\n', failures.Take(10)));
        Assert.That(ticks, Is.GreaterThanOrEqualTo(700));
    }

    [Test]
    public void TestEveryBlockTableDecaysAsVanillasDoes() {
        DatapackBlockLoot loot = DatapackBlockLoot.Load(VanillaPack.Source);
        List<string> failures = [];
        int rolls = 0;

        foreach (string line in Parsed.Value.Loot) {
            string[] halves = line.Split(" =>");
            string[] head = halves[0].Split(' ');
            // createStackSplitter passes an emptied stack through; nothing spawns from it.
            string[] expected = halves[1].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(stack => !stack.EndsWith("*0")).ToArray();

            IBlock block = Registry.Blocks[Identifier.Parse(head[1])];
            if (loot.TableFor(block) is not { } table) {
                failures.Add($"{head[1]} has no table");
                continue;
            }

            rolls++;
            LootContext context = new(block, Vec3<int>.Zero, new LegacyRandomSource(long.Parse(head[3])), Registry) {
                Tool = ItemStack.Air,
                ExplosionRadius = F(head[2]),
                BlockAt = _ => Block.Air
            };
            string[] ours = table.GetRandomItems(context).Select(stack => $"{stack.Type.Identifier}*{stack.Count}")
                .Where(stack => !stack.EndsWith("*0")).ToArray();
            if (!ours.SequenceEqual(expected)) {
                failures.Add($"{line}\n   ours: {string.Join(' ', ours)}");
            }
        }

        Assert.That(rolls, Is.GreaterThan(13000));
        Assert.That(failures, Is.Empty, $"{failures.Count} of {rolls} differ, first:\n" + string.Join('\n', failures.Take(10)));
    }
}
