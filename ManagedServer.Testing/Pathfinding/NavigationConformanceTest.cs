using System.IO.Compression;
using System.Text;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Pathfinding;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using Path = ManagedServer.Pathfinding.Path;

namespace ManagedServer.Testing.Pathfinding;

/// <summary>
/// Replays what the real <c>PathFinder</c> found through the swim, fly and amphibious node evaluators,
/// recorded by <c>Conformance/navigation.sh</c>: every node of every route, with its type, cost malus and
/// walked distance, and every path type malus of the mob before the search.
/// <p/>
/// What it covers: <c>SwimNodeEvaluator</c>'s classification (breach, blocked, the last corner of the box),
/// its neighbour order and diagonals; <c>FlyNodeEvaluator</c>'s per block rule, the fence below the start,
/// the 26 neighbourhood and its start in water; <c>AmphibiousNodeEvaluator</c>'s maluses, water border and
/// vertical neighbours; and the class constructors' maluses for a cod, a pufferfish, a parrot and a chicken.
/// What it does not: the navigations around them (when a search runs, the node a move control is handed),
/// a start the fly evaluator has to search for with random draws, and a mob wider than a block.
/// </summary>
[TestFixture]
public class NavigationConformanceTest {
    private const string Fixture = "Pathfinding/vanilla-navigation.bin.gz";
    private const int Verbatim = BlockUpdateFlags.KnownShape;

    public sealed record FixtureNode(int X, int Y, int Z, string Type, float CostMalus, float WalkedDistance);

    public sealed record FixturePath(bool Reached, float DistToTarget, FixtureNode[] Nodes);

    public sealed record Scene(string Name, Identifier Entity, string Evaluator, bool Breach, bool CanFloat,
        Vec3<double> Position, bool InWater, bool OnGround, Vec3<int> Target, int Reach, int MaxNodes, float MaxLength,
        (Vec3<int> Pos, uint State)[] Blocks, float[] Malus, FixturePath? Path);

    private static IEnumerable<TestCaseData> Scenes() {
        (string[] types, Scene[] scenes) = Load();
        foreach (Scene scene in scenes) {
            yield return new TestCaseData(types, scene).SetName($"Navigation({scene.Name})");
        }
    }

    [TestCaseSource(nameof(Scenes))]
    public void TheRouteMatchesVanilla(string[] typeNames, Scene scene) {
        ManagedMinecraftServer server = new() { LogAction = _ => { } };
        try {
            World world = server.CreateWorld(new VoidProvider(), "minecraft:overworld", new FullBrightLightingProvider());
            for (int x = -2; x <= 2; x++) {
                for (int z = -2; z <= 2; z++) {
                    world.LoadChunk(new Vec2<int>(x, z)).Wait();
                }
            }

            foreach ((Vec3<int> pos, uint state) in scene.Blocks) {
                world.SetBlock(pos, server.Registry.Blocks.StatesByStateId[state].WithState(state), flags: Verbatim);
            }

            Mob mob = (Mob)Mobs.Create(server.Registry.EntityTypes[scene.Entity])!;
            mob.Position = scene.Position;
            mob.OnGround = scene.OnGround;
            mob.SetWorld(world);
            Assert.That(mob.IsInWater, Is.EqualTo(scene.InWater), "the scene's water flag disagrees with the port's");

            for (int i = 0; i < typeNames.Length; i++) {
                PathType type = Enum.Parse<PathType>(typeNames[i].Replace("_", ""), true);
                Assert.That(mob.GetPathfindingMalus(type), Is.EqualTo(scene.Malus[i]), $"{scene.Entity}'s malus for {type}");
            }

            NodeEvaluator evaluator = scene.Evaluator switch {
                "swim" => new SwimNodeEvaluator(scene.Breach) { CanPassDoors = false },
                "fly" => new FlyNodeEvaluator(),
                "amphibious" => new AmphibiousNodeEvaluator(false),
                _ => throw new ArgumentException(scene.Evaluator)
            };
            evaluator.CanFloat = scene.CanFloat;

            Path? path = new PathFinder(evaluator, scene.MaxNodes).FindPath(world, mob, [scene.Target], scene.MaxLength,
                scene.Reach, 1.0f);

            Assert.That(path != null, Is.EqualTo(scene.Path != null), "whether a path was found");
            if (path == null || scene.Path == null) {
                return;
            }

            string ours = string.Join(" ", Enumerable.Range(0, path.NodeCount).Select(i => {
                Node n = path.GetNode(i);
                return $"({n.X},{n.Y},{n.Z} {n.Type})";
            }));
            string theirs = string.Join(" ", scene.Path.Nodes.Select(n => $"({n.X},{n.Y},{n.Z} {n.Type.Replace("_", "")})"));
            Assert.That(ours, Is.EqualTo(theirs).IgnoreCase, "the route");

            for (int i = 0; i < path.NodeCount; i++) {
                Node node = path.GetNode(i);
                FixtureNode wanted = scene.Path.Nodes[i];
                Assert.That(node.CostMalus, Is.EqualTo(wanted.CostMalus), $"node {i}'s cost malus");
                Assert.That(node.WalkedDistance, Is.EqualTo(wanted.WalkedDistance), $"node {i}'s walked distance");
            }

            Assert.That(path.CanReach, Is.EqualTo(scene.Path.Reached), "whether the target was reached");
            Assert.That(path.DistanceToTarget, Is.EqualTo(scene.Path.DistToTarget), "the distance left to the target");
        }
        finally {
            server.Stop();
        }
    }

    private static (string[] Types, Scene[] Scenes) Load() {
        string path = System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        if (!File.Exists(path)) {
            throw new FileNotFoundException($"{Fixture} is missing. Regenerate it with Conformance/navigation.sh.");
        }

        using FileStream file = File.OpenRead(path);
        using GZipStream unzipped = new(file, CompressionMode.Decompress);
        using BinaryReader reader = new(unzipped);

        string magic = Encoding.ASCII.GetString(reader.ReadBytes(6));
        if (magic != "MCNAV1") {
            throw new InvalidDataException("unexpected fixture format");
        }

        string[] types = new string[ReadInt(reader)];
        for (int i = 0; i < types.Length; i++) {
            types[i] = ReadUtf(reader);
        }

        Scene[] scenes = new Scene[ReadInt(reader)];
        for (int s = 0; s < scenes.Length; s++) {
            string name = ReadUtf(reader);
            Identifier entity = Identifier.Parse(ReadUtf(reader));
            string evaluator = ReadUtf(reader);
            bool breach = reader.ReadBoolean();
            bool canFloat = reader.ReadBoolean();
            Vec3<double> position = new(ReadDouble(reader), ReadDouble(reader), ReadDouble(reader));
            bool inWater = reader.ReadBoolean();
            bool onGround = reader.ReadBoolean();
            Vec3<int> target = new(ReadInt(reader), ReadInt(reader), ReadInt(reader));
            int reach = ReadInt(reader);
            int maxNodes = ReadInt(reader);
            float maxLength = ReadFloat(reader);

            (Vec3<int>, uint)[] blocks = new (Vec3<int>, uint)[ReadInt(reader)];
            for (int i = 0; i < blocks.Length; i++) {
                blocks[i] = (new Vec3<int>(ReadInt(reader), ReadInt(reader), ReadInt(reader)), (uint)ReadInt(reader));
            }

            float[] malus = new float[types.Length];
            for (int i = 0; i < malus.Length; i++) {
                malus[i] = ReadFloat(reader);
            }

            FixturePath? found = null;
            if (reader.ReadBoolean()) {
                bool reached = reader.ReadBoolean();
                float dist = ReadFloat(reader);
                FixtureNode[] nodes = new FixtureNode[ReadInt(reader)];
                for (int i = 0; i < nodes.Length; i++) {
                    nodes[i] = new FixtureNode(ReadInt(reader), ReadInt(reader), ReadInt(reader), ReadUtf(reader),
                        ReadFloat(reader), ReadFloat(reader));
                }

                found = new FixturePath(reached, dist, nodes);
            }

            scenes[s] = new Scene(name, entity, evaluator, breach, canFloat, position, inWater, onGround, target, reach,
                maxNodes, maxLength, blocks, malus, found);
        }

        return (types, scenes);
    }

    private static int ReadInt(BinaryReader reader) {
        byte[] b = reader.ReadBytes(4);
        return (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
    }

    private static float ReadFloat(BinaryReader reader) {
        return BitConverter.Int32BitsToSingle(ReadInt(reader));
    }

    private static double ReadDouble(BinaryReader reader) {
        long high = (uint)ReadInt(reader);
        long low = (uint)ReadInt(reader);
        return BitConverter.Int64BitsToDouble((high << 32) | low);
    }

    private static string ReadUtf(BinaryReader reader) {
        int length = (reader.ReadByte() << 8) | reader.ReadByte();
        return Encoding.UTF8.GetString(reader.ReadBytes(length));
    }
}
