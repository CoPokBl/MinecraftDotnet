using System.Globalization;
using System.IO.Compression;
using ManagedServer.Events;
using ManagedServer.Portals;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Terrain;
using Minecraft.Placement;
using Minecraft.Placement.Helpers;
using Minecraft.Placement.Rules;
using Minecraft.Portals;
using Minecraft.Schemas;
using Minecraft.Schemas.Blocks.BlockEnums;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;
using Axis = Minecraft.Data.Generated.BlockTypes.NetherPortalBlock.Axis;

namespace ManagedServer.Testing.Portals;

/// <summary>
/// Holds the portal ports against the vanilla methods they transcribe, run by Conformance/portal.sh
/// over generated scenes: <c>PortalShape.findAnyShape</c>, <c>PortalForcer.createPortal</c>,
/// <c>BlockUtil.getLargestRectangleAround</c>, <c>PortalShape.getRelativePosition</c> and
/// <c>findCollisionFreePosition</c>, the end portal frame's <c>BlockPattern</c>,
/// <c>BaseFireBlock.getState</c> and <c>canBePlacedAt</c>, and <c>FireBlock</c>'s flammability table.
/// <para>
/// The fixture carries the scenes as well as the answers, so this builds exactly what vanilla was asked
/// about. Every scene is in a nether typed world, bottom 0, 256 high, 128 logical, which is the level
/// the harness answers as. The harness loads every chunk, so <c>Level.getHeight</c>'s answer for a chunk
/// that is not loaded is not covered here; <see cref="PortalForcerTest"/> covers our side of it.
/// </para>
/// </summary>
[TestFixture]
public class PortalConformanceTest {
    private const string Fixture = "Portals/vanilla-portals.txt.gz";

    /// <summary>A scene is written verbatim: no shape cascade, and no fire opening a portal on the way in.</summary>
    private const int Verbatim = BlockUpdateFlags.KnownShape | BlockUpdateFlags.SkipOnPlace;

    private sealed class Columns(Dictionary<(int X, int Z), List<(uint State, int Count)>> runs) : ITerrainProvider {
        public void GetChunk(ref ChunkData chunk) {
            for (int x = 0; x < 16; x++) {
                for (int z = 0; z < 16; z++) {
                    if (!runs.TryGetValue((chunk.ChunkX * 16 + x, chunk.ChunkZ * 16 + z), out List<(uint, int)>? column)) {
                        continue;
                    }

                    int y = 0;
                    foreach ((uint state, int count) in column) {
                        for (int i = 0; i < count; i++, y++) {
                            if (state != Block.Air.StateId) {
                                chunk.SetBlock(x, y, z, state);
                            }
                        }
                    }
                }
            }

            chunk.PackData();
        }
    }

    private sealed class Nothing : ITerrainProvider {
        public void GetChunk(ref ChunkData chunk) => chunk.PackData();
    }

    private ManagedMinecraftServer _server = null!;
    private World _portals = null!;
    private World _plain = null!;
    private readonly List<string> _failures = [];
    private readonly Dictionary<string, int> _compared = [];

    [OneTimeSetUp]
    public void SetUp() {
        _server = ManagedMinecraftServer.New();
        _server.LogAction = _ => { };
        _portals = NewWorld(new Nothing());
        _plain = NewWorld(new Nothing());

        _server.BlockPlacementRules.Add(new FirePlacementRule { OpensPortals = true }, _portals);
        _server.BlockPlacementRules.Add(new SoulFirePlacementRule { OpensPortals = true }, _portals);
        _server.BlockPlacementRules.Add(new FirePlacementRule(), _plain);
        _server.BlockPlacementRules.Add(new SoulFirePlacementRule(), _plain);

        Run();
    }

    [OneTimeTearDown]
    public void TearDown() => _server.Stop();

    private World NewWorld(ITerrainProvider terrain) {
        World world = _server.CreateWorld(terrain, "minecraft:the_nether", new FullBrightLightingProvider());
        for (int x = -3; x <= 2; x++) {
            for (int z = -3; z <= 2; z++) {
                world.LoadChunk(new Vec2<int>(x, z)).Wait(TimeSpan.FromSeconds(30));
            }
        }

        return world;
    }

    [Test]
    public void TheFlammabilityTableIsFireBlocks() => AssertKind("flam");

    [Test]
    public void FindAnyShapeAgreesWithVanilla() => AssertKind("shape");

    [Test]
    public void WhereFireGoesAgreesWithVanilla() => AssertKind("fire");

    [Test]
    public void CreatePortalAgreesWithVanilla() => AssertKind("create");

    [Test]
    public void TheLargestRectangleAgreesWithVanilla() => AssertKind("rect");

    [Test]
    public void TheRelativePositionAgreesWithVanilla() => AssertKind("relpos");

    [Test]
    public void TheFreePositionAgreesWithVanilla() => AssertKind("free");

    [Test]
    public void TheEndPortalPatternAgreesWithVanilla() => AssertKind("pattern");

    private void AssertKind(string kind) {
        Assert.That(_compared.GetValueOrDefault(kind), Is.GreaterThan(0), $"the fixture has no {kind} lines");
        List<string> failed = _failures.Where(f => f.StartsWith(kind + " ", StringComparison.Ordinal)).ToList();
        TestContext.Out.WriteLine($"{kind}: {_compared[kind]} answers compared, {failed.Count} differ");
        Assert.That(failed, Is.Empty,
            $"{failed.Count} of {_compared[kind]} disagree:{Environment.NewLine}{string.Join(Environment.NewLine, failed.Take(20))}");
    }

    private void Run() {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        using Stream raw = File.OpenRead(path);
        using GZipStream zipped = new(raw, CompressionMode.Decompress);
        using StreamReader reader = new(zipped);

        Assert.That(reader.ReadLine(), Is.EqualTo("MCPORTAL1"));
        World scene = _portals;
        List<Vec3<int>> written = [];
        HashSet<uint> flammable = [];
        Dictionary<(int, int), List<(uint, int)>>? forcerRuns = null;

        while (reader.ReadLine() is { } line) {
            string[] t = line.Split(' ');
            switch (t[0]) {
                case "flam": {
                    IBlock state = _server.Registry.Blocks.GetByStateId(uint.Parse(t[1]));
                    flammable.Add(state.StateId);
                    Compare("flam", line, $"{FireFlammability.IgniteOdds(state)} {FireFlammability.BurnOdds(state)}",
                        $"{t[2]} {t[3]}");
                    break;
                }

                case "shapescene" or "firescene" or "rectscene" or "freescene" or "patternscene": {
                    Clear(written);
                    int count = int.Parse(t[1]);
                    List<(Vec3<int>, uint)> blocks = [];
                    for (int i = 0; i < count; i++) {
                        string[] b = reader.ReadLine()!.Split(' ');
                        blocks.Add((P(b, 1), uint.Parse(b[4])));
                    }

                    foreach (World world in new[] { _portals, _plain }) {
                        foreach ((Vec3<int> pos, uint state) in blocks) {
                            world.SetBlock(pos, _server.Registry.Blocks.GetByStateId(state), flags: Verbatim);
                        }
                    }

                    written.AddRange(blocks.Select(b => b.Item1));
                    scene = _portals;
                    break;
                }

                case "forcerscene": {
                    int from = int.Parse(t[1]), to = int.Parse(t[2]);
                    Dictionary<(int, int), List<(uint, int)>> runs = [];
                    for (int i = 0; i < (to - from + 1) * (to - from + 1); i++) {
                        string[] c = reader.ReadLine()!.Split(' ');
                        List<(uint, int)> column = [];
                        for (int j = 3; j < c.Length; j += 2) {
                            column.Add((uint.Parse(c[j]), int.Parse(c[j + 1])));
                        }

                        runs[(int.Parse(c[1]), int.Parse(c[2]))] = column;
                    }

                    forcerRuns = runs;
                    break;
                }

                case "shape":
                    CompareShape(scene, line, t);
                    break;

                case "fire":
                    CompareFire(line, t);
                    break;

                case "create":
                    // Each origin gets the scene fresh, as vanilla's did: it ran on a copy.
                    CompareCreate(reader, NewForcerWorld(forcerRuns!), line, t);
                    break;

                case "rect":
                    CompareRect(scene, line, t);
                    break;

                case "relpos":
                    CompareRelative(line, t);
                    break;

                case "free":
                    CompareFree(scene, line, t);
                    break;

                case "pattern": {
                    Vec3<int>? found = EndPortalFrameShape.Find(scene, P(t, 1));
                    Compare("pattern", line, found is { } f ? $"{f.X} {f.Y} {f.Z}" : "none", string.Join(' ', t[4..]));
                    break;
                }

                case "wrote":
                    throw new InvalidDataException("a write outside a create: " + line);

                case "end":
                    // Every state vanilla gives no odds is in no table here either.
                    foreach (uint id in _server.Registry.Blocks.StatesByStateId.Keys) {
                        if (flammable.Contains(id)) {
                            continue;
                        }

                        IBlock state = _server.Registry.Blocks.GetByStateId(id);
                        Compare("flam", $"flam {id} 0 0", $"{FireFlammability.IgniteOdds(state)} {FireFlammability.BurnOdds(state)}", "0 0");
                    }

                    return;

                default:
                    throw new InvalidDataException("unknown line: " + line);
            }
        }

        throw new InvalidDataException("the fixture ended without its end line");
    }

    private void Clear(List<Vec3<int>> written) {
        foreach (World world in new[] { _portals, _plain }) {
            foreach (Vec3<int> pos in written) {
                world.SetBlock(pos, Block.Air, flags: Verbatim);
            }
        }

        written.Clear();
    }

    private World NewForcerWorld(Dictionary<(int, int), List<(uint, int)>> runs) {
        World world = _server.CreateWorld(new Columns(runs), "minecraft:the_nether", new FullBrightLightingProvider());
        for (int x = -3; x <= 2; x++) {
            for (int z = -3; z <= 2; z++) {
                world.LoadChunk(new Vec2<int>(x, z)).Wait(TimeSpan.FromSeconds(30));
            }
        }

        return world;
    }

    private void CompareShape(World scene, string line, string[] t) {
        PortalShape shape = PortalShape.FindAnyShape(scene, P(t, 1), ParseAxis(t[4]));
        string ours = $"{shape.NumPortalBlocks} {shape.BottomLeft.X} {shape.BottomLeft.Y} {shape.BottomLeft.Z} "
                      + $"{shape.Width} {shape.Height} {(shape.IsValid() ? 1 : 0)} {(shape.IsComplete() ? 1 : 0)}";
        Compare("shape", line, ours, string.Join(' ', t[5..]));
    }

    private void CompareFire(string line, string[] t) {
        Vec3<int> pos = P(t, 1);
        Direction facing = DirectionExtensions.FromString(t[4]);
        World world = t[5] == "1" ? _portals : _plain;
        bool placeable = BaseFirePlacementRule.CanBePlacedAt(world, pos, facing);
        uint state = BaseFirePlacementRule.GetState(world, pos).StateId;
        Compare("fire", line, $"{(placeable ? 1 : 0)} {state}", $"{t[6]} {t[7]}");
    }

    private void CompareCreate(StreamReader reader, World world, string line, string[] t) {
        Dictionary<Vec3<int>, uint> ours = [];
        Action<WorldChangeEvent> record = e => {
            if (ReferenceEquals(e.World, world)) {
                ours[e.Position] = e.NewState.StateId;
            }
        };

        Action remove = _server.Events.AddListener(record);
        FoundRectangle? found;
        try {
            found = new PortalForcer(world, new NetherPortalPoi(world), world.LoadedChunks().ToArray())
                .CreatePortal(P(t, 1), ParseAxis(t[4]));
        } finally {
            remove();
        }

        string rectangle = found is { } r ? $"{r.MinCorner.X} {r.MinCorner.Y} {r.MinCorner.Z} {r.Axis1Size} {r.Axis2Size}" : "none";
        Compare("create", line, rectangle, string.Join(' ', t[5..]));

        Dictionary<Vec3<int>, uint> theirs = [];
        while (reader.Peek() == 'w') {
            string[] w = reader.ReadLine()!.Split(' ');
            theirs[P(w, 1)] = uint.Parse(w[4]);
        }

        foreach ((Vec3<int> pos, uint state) in theirs) {
            if (!ours.TryGetValue(pos, out uint got) || got != state) {
                Compare("create", line + $" (write at {pos})", ours.TryGetValue(pos, out uint g) ? g.ToString() : "nothing", state.ToString());
            }
        }

        foreach (Vec3<int> pos in ours.Keys.Where(p => !theirs.ContainsKey(p))) {
            Compare("create", line + $" (write at {pos})", ours[pos].ToString(), "nothing");
        }
    }

    private void CompareRect(World scene, string line, string[] t) {
        Vec3<int> center = P(t, 1);
        uint cell = scene.GetBlock(center).StateId;
        FoundRectangle found = BlockUtil.GetLargestRectangleAround(center, ParseAxis(t[4]) == Axis.X, 21, 21,
            p => scene.GetBlockOr(p, Block.Air).StateId == cell);
        Compare("rect", line, $"{found.MinCorner.X} {found.MinCorner.Y} {found.MinCorner.Z} {found.Axis1Size} {found.Axis2Size}",
            string.Join(' ', t[5..]));
    }

    private void CompareRelative(string line, string[] t) {
        FoundRectangle rectangle = new(P(t, 1), int.Parse(t[4]), int.Parse(t[5]));
        Vec3<double> position = new(D(t[7]), D(t[8]), D(t[9]));
        float width = float.Parse(t[10], CultureInfo.InvariantCulture);
        float height = float.Parse(t[11], CultureInfo.InvariantCulture);
        Vec3<double> got = PortalShape.GetRelativePosition(rectangle, ParseAxis(t[6]), position, width, height);
        Compare("relpos", line, $"{R(got.X)} {R(got.Y)} {R(got.Z)}", $"{R(D(t[12]))} {R(D(t[13]))} {R(D(t[14]))}");
    }

    private void CompareFree(World scene, string line, string[] t) {
        Vec3<double> bottom = new(D(t[1]), D(t[2]), D(t[3]));
        float width = float.Parse(t[4], CultureInfo.InvariantCulture);
        float height = float.Parse(t[5], CultureInfo.InvariantCulture);
        Vec3<double> got = FreePosition.FindCollisionFreePosition(scene, bottom, width, height);
        Compare("free", line, $"{R(got.X)} {R(got.Y)} {R(got.Z)}", $"{R(D(t[6]))} {R(D(t[7]))} {R(D(t[8]))}");
    }

    private void Compare(string kind, string line, string ours, string theirs) {
        _compared[kind] = _compared.GetValueOrDefault(kind) + 1;
        if (ours != theirs) {
            _failures.Add($"{kind} {line}{Environment.NewLine}    ours   {ours}{Environment.NewLine}    theirs {theirs}");
        }
    }

    private static Vec3<int> P(string[] t, int at) => new(int.Parse(t[at]), int.Parse(t[at + 1]), int.Parse(t[at + 2]));

    private static double D(string value) => double.Parse(value, CultureInfo.InvariantCulture);

    /// <summary>Round trip formatting, so a comparison of the strings is a comparison of the doubles.</summary>
    private static string R(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static Axis ParseAxis(string axis) => axis == "x" ? Axis.X : Axis.Z;
}
