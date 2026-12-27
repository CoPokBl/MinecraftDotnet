using System.IO.Compression;
using ManagedServer.Events;
using ManagedServer.Ticking;
using ManagedServer.Ticking.Rules;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Placement;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Ticking;

/// <summary>
/// The growth rules against the game's own <c>randomTick</c>, <c>tick</c> and bone meal, scene by scene,
/// write by write, with the same seeded random on both sides. A rule that grows the right block at the
/// wrong rate, or draws its numbers in a different order, writes something else here.
/// <para>
/// The fixture is the real methods run out of the server jar over a stub level; regenerate it on a
/// version bump with Conformance/growth.sh. The stub records writes rather than cascading them, so the
/// world replaying a scene has its shape updates off, and both sides compare only the rule's own writes.
/// </para>
/// </summary>
[TestFixture]
public class GrowthConformanceTest {
    private const string Fixture = "Ticking/vanilla-growth.txt.gz";

    private sealed record Scenario(string Name, char Call, long Seed, int Sky, int Block, int Darken,
        List<(Vec3<int> Pos, uint State)> Scene, bool? Valid, List<string> Writes);

    private static (List<Scenario> Scenarios, List<string[]> Picks) Load() {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        Assert.That(File.Exists(path), Is.True, $"{Fixture} is missing. Regenerate it with Conformance/growth.sh.");

        List<Scenario> scenarios = [];
        List<string[]> picks = [];
        using StreamReader reader = new(new GZipStream(File.OpenRead(path), CompressionMode.Decompress));
        Scenario? current = null;

        while (reader.ReadLine() is { } line) {
            string[] parts = line.Split(' ');
            switch (parts[0]) {
                case "S":
                    current = new Scenario(parts[1], parts[2][0], long.Parse(parts[3]), int.Parse(parts[4]),
                        int.Parse(parts[5]), int.Parse(parts[6]), [], null, []);
                    break;
                case "B":
                    current!.Scene.Add((Rel(parts), uint.Parse(parts[4])));
                    break;
                case "V":
                    current = current! with { Valid = parts[1] == "1" };
                    break;
                case "W":
                case "D":
                    current!.Writes.Add(line);
                    break;
                case "E":
                    scenarios.Add(current!);
                    current = null;
                    break;
                case "G":
                case "C":
                    picks.Add(parts);
                    break;
            }
        }

        return (scenarios, picks);
    }

    private static Vec3<int> Rel(string[] parts) => new(int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]));

    [Test]
    public void EveryCallWritesWhatVanillaWrites() {
        (List<Scenario> scenarios, _) = Load();
        GrowthScene scene = new();
        World world = scene.World;
        MinecraftRegistry registry = world.Server.Registry;
        world.ShapeUpdates = false;

        List<string> recorded = [];
        bool recording = false;
        world.Events.AddListener<WorldChangeEvent>(e => {
            if (!recording) {
                return;
            }

            Vec3<int> rel = e.Position - GrowthScene.Origin;
            recorded.Add(e.Destroy
                ? $"D {rel.X} {rel.Y} {rel.Z} {((e.Flags & BlockUpdateFlags.SuppressDrops) == 0 ? 1 : 0)}"
                : $"W {rel.X} {rel.Y} {rel.Z} {e.NewState.StateId} {e.Flags}");
        });

        HashSet<Vec3<int>> dirty = [];
        Dictionary<string, (int Total, int Failed, string? First)> byName = [];
        int compared = 0;

        foreach (Scenario scenario in scenarios) {
            foreach (Vec3<int> pos in dirty) {
                scene.Put(pos, Block.Air);
            }

            dirty.Clear();
            foreach ((Vec3<int> rel, uint state) in scenario.Scene) {
                Vec3<int> pos = GrowthScene.Origin + rel;
                scene.Put(pos, registry.Blocks.GetByStateId(state));
                dirty.Add(pos);
            }

            scene.Light.Sky = scenario.Sky;
            scene.Light.Block = scenario.Block;
            world.SkyDarken = scenario.Darken;
            world.Random = new LegacyRandomSource(scenario.Seed);

            IBlock target = world.GetBlock(GrowthScene.Origin);
            bool? valid = null;
            recorded.Clear();
            recording = true;
            switch (scenario.Call) {
                case 'R':
                    if (target.RandomlyTicking) {
                        scene.TickRule(target)?.RandomTick(target, world, GrowthScene.Origin, world.Random);
                    }

                    break;
                case 'T':
                    scene.TickRule(target)?.Tick(target, world, GrowthScene.Origin, world.Random);
                    break;
                case 'M':
                    IBonemealableRule? rule = scene.BonemealRule(target);
                    valid = rule != null && rule.IsValidBonemealTarget(target, world, GrowthScene.Origin);
                    if (valid.Value && rule!.IsBonemealSuccess(target, world, GrowthScene.Origin, world.Random)) {
                        rule.PerformBonemeal(target, world, GrowthScene.Origin, world.Random);
                    }

                    break;
            }

            recording = false;
            foreach (string write in recorded) {
                string[] parts = write.Split(' ');
                dirty.Add(GrowthScene.Origin + Rel(parts));
            }

            compared++;
            bool same = valid == scenario.Valid && recorded.SequenceEqual(scenario.Writes);
            (int total, int failed, string? first) = byName.GetValueOrDefault(scenario.Name);
            if (!same && first == null) {
                first = $"{scenario.Call} seed {scenario.Seed} on {target.Identifier}: vanilla "
                        + $"[{(scenario.Valid is { } v ? "valid=" + v + "; " : "")}{string.Join(", ", scenario.Writes)}] "
                        + $"we [{(valid is { } w ? "valid=" + w + "; " : "")}{string.Join(", ", recorded)}]";
            }

            byName[scenario.Name] = (total + 1, failed + (same ? 0 : 1), first);
        }

        string report = string.Join(Environment.NewLine, byName
            .Where(entry => entry.Value.Failed > 0)
            .Select(entry => $"  {entry.Key}: {entry.Value.Failed} of {entry.Value.Total}, first {entry.Value.First}"));
        Assert.That(compared, Is.EqualTo(scenarios.Count));
        Assert.That(report, Is.Empty, "scenarios that wrote something else:" + Environment.NewLine + report);
    }

    [Test]
    public void EverySaplingPicksTheTreeVanillaPicks() {
        (_, List<string[]> picks) = Load();
        Assert.That(picks, Is.Not.Empty);

        foreach (string[] pick in picks) {
            TreeGrower grower = TreeGrower.ByBlock[pick[1]];
            LegacyRandomSource random = new(long.Parse(pick[2]));
            bool flowers = pick[3] == "1";
            string first;
            string second;

            if (pick[0] == "G") {
                first = Name(grower.ConfiguredMegaFeature(random));
                second = Name(grower.ConfiguredFeature(random, flowers));
            } else {
                first = Name(grower.ConfiguredFeature(random, flowers));
                second = Name(grower.ConfiguredMegaFeature(random));
            }

            Assert.That((first, second), Is.EqualTo((pick[4], pick[5])), string.Join(' ', pick));
        }
    }

    private static string Name(Identifier? id) => id?.ToString() ?? "-";
}
