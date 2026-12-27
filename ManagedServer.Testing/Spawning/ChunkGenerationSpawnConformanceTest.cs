using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using ManagedServer.Spawning;
using ManagedServer.Terrain;
using ManagedServer.Terrain.Biomes;
using ManagedServer.Terrain.Data;
using ManagedServer.Testing.Terrain;
using Minecraft.Data.Attributes;
using Minecraft.Data.Entities;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Storage;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Testing.Spawning;

/// <summary>
/// Replays <c>Conformance/spawning.sh</c>: the port of <c>spawnMobsForChunkGeneration</c> over the scenes
/// the harness built, against what the real spawner placed on them.
/// </summary>
/// <remarks>
/// The fixture holds the blocks, light, heightmaps and biomes vanilla's spawner read, so a difference is
/// the spawner or a <c>finalizeSpawn</c> and never terrain. A chunk compares whole: the same mobs in the
/// same order, at the same exact position and yaw, with the same draws behind them. A chunk the port
/// reads outside of what the fixture recorded fails, since vanilla never read there.
/// </remarks>
[TestFixture]
public class ChunkGenerationSpawnConformanceTest {
    private const string FixtureName = "vanilla-spawns.bin.gz";

    [Test]
    public void EveryChunkSpawnsWhatVanillaSpawned() {
        Fixture fixture = Read(Path.Combine(TestContext.CurrentContext.TestDirectory, "Spawning", FixtureName));
        MinecraftRegistry registry = VanillaRegistry.Data;
        VanillaTerrainGenerator generator = VanillaTerrainGenerator.Overworld(VanillaPack.Source, fixture.Seed);
        VanillaSpawnData data = VanillaSpawnData.Load(VanillaPack.Source, registry);
        uint[] states = fixture.BlockPalette.Select(name => BlockStateStrings.Parse(registry, name)).ToArray();

        int chunks = 0, mobs = 0, diverged = 0;
        Dictionary<string, int> byType = [];
        List<string> failures = [];

        foreach (FixtureChunk chunk in fixture.Chunks) {
            chunks++;
            FixtureLevel level = new(fixture, chunk, states, registry, generator.BiomeZoom);
            ChunkGenerationSpawner.Outcome outcome = ChunkGenerationSpawner.SpawnOriginalMobs(level, data,
                generator.RegionRandom(chunk.X, chunk.Z), fixture.Seed, chunk.X, chunk.Z);

            if (outcome.Diverged) {
                diverged++;
            }

            List<string> expected = chunk.Entities.Select(Describe).ToList();
            List<string> actual = outcome.Mobs.Select(Describe).ToList();
            mobs += expected.Count;
            foreach (CompoundTag entity in chunk.Entities) {
                string id = entity["id"].GetString();
                byType[id] = byType.GetValueOrDefault(id) + 1;
            }

            if (!expected.SequenceEqual(actual)) {
                failures.Add($"chunk {chunk.X},{chunk.Z}:\n  vanilla {string.Join("\n          ", expected)}\n  ours    {string.Join("\n          ", actual)}");
            }
        }

        TestContext.Out.WriteLine($"{chunks} chunks, {mobs} mobs, {diverged} cut short, {failures.Count} differ");
        TestContext.Out.WriteLine(string.Join(", ", byType.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));
        foreach (string failure in failures.Take(10)) {
            TestContext.Out.WriteLine(failure);
        }

        Assert.That(failures, Is.Empty);
    }

    /// <summary>A vanilla mob as the fields the port decides, in a form the two sides are compared in.</summary>
    private static string Describe(CompoundTag tag) {
        StringBuilder text = new();
        text.Append(tag["id"].GetString());

        ListTag pos = tag["Pos"].GetList();
        text.Append($" pos={R(pos.Tags[0].GetDouble())},{R(pos.Tags[1].GetDouble())},{R(pos.Tags[2].GetDouble())}");
        text.Append($" yaw={R(tag["Rotation"].GetList().Tags[0].GetFloat())}");
        text.Append($" left={Flag(tag["LeftHanded"])}");

        Dictionary<string, (double Base, double? Bonus)> attributes = [];
        if (tag["attributes"] is ListTag list) {
            foreach (INbtTag entry in list.Tags) {
                CompoundTag attribute = entry.GetCompound();
                double? bonus = null;
                if (attribute["modifiers"] is ListTag modifiers) {
                    foreach (INbtTag modifier in modifiers.Tags) {
                        if (modifier.GetCompound()["id"].GetString() == "minecraft:random_spawn_bonus") {
                            bonus = modifier.GetCompound()["amount"].GetDouble();
                        }
                    }
                }

                attributes[attribute["id"].GetString()] = (attribute["base"].GetDouble(), bonus);
            }
        }

        text.Append($" bonus={R(attributes.GetValueOrDefault("minecraft:follow_range").Bonus ?? 0)}");
        IEntityType type = VanillaRegistry.Data.EntityTypes[Identifier.Parse(tag["id"].GetString())];
        foreach (IAttribute rolled in Rolled) {
            if (attributes.TryGetValue(rolled.Identifier.ToString(), out (double Base, double? Bonus) value)
                && (type.Identifier == EntityType.Horse.Identifier || value.Base != type.DefaultAttributeValue(rolled))) {
                text.Append($" {rolled.Identifier}={R(value.Base)}");
            }
        }

        if (tag.Contains("Age")) {
            text.Append($" baby={tag["Age"].GetInteger() < 0}");
        }

        Optional(text, tag, "Color", t => ((DyeColor)t.GetByte()).ToString());
        Optional(text, tag, "variant", t => t.GetString());
        Optional(text, tag, "sound_variant", t => t.GetString());
        Optional(text, tag, "RabbitType", t => t.GetInteger().ToString());
        Optional(text, tag, "Variant", t => t.GetInteger().ToString());
        Optional(text, tag, "Strength", t => t.GetInteger().ToString());
        if (tag["id"].GetString() != EntityType.Mooshroom.Identifier.ToString()) {
            Optional(text, tag, "Type", t => t.GetString());
        }
        Optional(text, tag, "MainGene", t => t.GetString());
        Optional(text, tag, "HiddenGene", t => t.GetString());
        Optional(text, tag, "IsScreamingGoat", Flag);
        Optional(text, tag, "HasLeftHorn", Flag);
        Optional(text, tag, "HasRightHorn", Flag);

        if (tag["Brain"] is CompoundTag brain && brain["memories"] is CompoundTag memories) {
            foreach ((string key, INbtTag memory) in memories.Children.OrderBy(c => c.key, StringComparer.Ordinal)) {
                text.Append($" {key}={memory.GetCompound()["value"].GetInteger()}");
            }
        }

        if (tag["equipment"] is CompoundTag equipment && equipment["mainhand"] is CompoundTag mainhand) {
            text.Append($" mainhand={mainhand["id"].GetString()}");
        }

        return text.ToString();
    }

    /// <summary>The port's mob, described in the same terms as <see cref="Describe(CompoundTag)"/>.</summary>
    private static string Describe(SpawnedMob mob) {
        StringBuilder text = new();
        text.Append(mob.Type.Identifier);
        text.Append($" pos={R(mob.Position.X)},{R(mob.Position.Y)},{R(mob.Position.Z)}");
        text.Append($" yaw={R(mob.Yaw)}");
        text.Append($" left={(mob.LeftHanded ? "1" : "0")}");
        text.Append($" bonus={R(mob.FollowRangeBonus)}");

        foreach (IAttribute rolled in Rolled) {
            if (mob.BaseAttributes.TryGetValue(rolled.Identifier, out double value)
                && (mob.Type.Identifier == EntityType.Horse.Identifier || value != mob.Type.DefaultAttributeValue(rolled))) {
                text.Append($" {rolled.Identifier}={R(value)}");
            }
        }

        if (mob.Type.Identifier != EntityType.Frog.Identifier && mob.Type.Identifier != EntityType.Parrot.Identifier) {
            text.Append($" baby={mob.Baby}");
        }

        if (mob.SheepColor is { } color) {
            text.Append($" Color={color}");
        }

        if (mob.Variant is { } variant) {
            text.Append($" variant={variant}");
        }

        if (mob.SoundVariant is { } sound) {
            text.Append($" sound_variant={sound}");
        }

        if (mob.Type.Identifier == EntityType.Rabbit.Identifier) {
            text.Append($" RabbitType={mob.VariantId}");
        } else if (mob.VariantId is { } id) {
            text.Append($" Variant={id}");
        }

        if (mob.LlamaStrength is { } strength) {
            text.Append($" Strength={strength}");
        }

        if (mob.FoxType is { } fox) {
            text.Append($" Type={fox}");
        }

        if (mob.MainGene is { } main) {
            text.Append($" MainGene={main} HiddenGene={mob.HiddenGene}");
        }

        if (mob.ScreamingGoat is { } screaming) {
            text.Append($" IsScreamingGoat={(screaming ? "1" : "0")} HasLeftHorn={(mob.LeftHorn == true ? "1" : "0")} HasRightHorn={(mob.RightHorn == true ? "1" : "0")}");
        }

        foreach ((Identifier key, int value) in mob.Memories.OrderBy(m => m.Key.ToString(), StringComparer.Ordinal)) {
            text.Append($" {key}={value}");
        }

        if (mob.MainHandItem is { } held) {
            text.Append($" mainhand={held}");
        }

        return text.ToString();
    }

    /// <summary>
    /// The attributes a <c>finalizeSpawn</c> rolls a base for: a horse's three, and a panda's when its
    /// genes make it weak or lazy. Compared where the value is not the type's own default, since that is
    /// when vanilla's save lists it.
    /// </summary>
    private static readonly IAttribute[] Rolled = [Attribute.MaxHealth, Attribute.MovementSpeed, Attribute.JumpStrength];

    private static void Optional(StringBuilder text, CompoundTag tag, string key, Func<INbtTag, string> describe) {
        if (tag[key] is { } value) {
            text.Append($" {key}={describe(value)}");
        }
    }

    private static string Flag(INbtTag? tag) => tag switch {
        ByteTag b => b.Value != 0 ? "1" : "0",
        _ => "?"
    };

    private static string R(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string R(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// One chunk of the fixture as a spawn level. A read outside the recorded band, or outside the chunk,
    /// throws: vanilla never read there, so the port should not either.
    /// </summary>
    private sealed class FixtureLevel(Fixture fixture, FixtureChunk chunk, uint[] states, MinecraftRegistry registry,
        BiomeZoom zoom) : ISpawnLevel {

        private readonly BiomeZoom.Resolver _resolver = zoom.NewResolver();

        public MinecraftRegistry Registry => registry;
        public Identifier DimensionType => "minecraft:overworld";
        public int MinY => fixture.MinY;
        public int Height => fixture.Height;
        public int SeaLevel => 63;
        public bool HasCeiling => false;
        public float AmbientLight => 0.0f;

        private int Index(int x, int y, int z) {
            int localX = x - (chunk.X << 4) + Ring;
            int localZ = z - (chunk.Z << 4) + Ring;
            if (localX < 0 || localX >= Side || localZ < 0 || localZ >= Side
                || y < chunk.BandMinY || y >= chunk.BandMinY + chunk.BandHeight) {
                throw new InvalidOperationException($"Read at {x},{y},{z}, outside what chunk {chunk.X},{chunk.Z} recorded.");
            }

            return ((y - chunk.BandMinY) * Side + localZ) * Side + localX;
        }

        public uint GetState(int x, int y, int z) => states[chunk.Blocks![Index(x, y, z)]];

        public int GetHeight(HeightmapType type, int x, int z) {
            if (x >> 4 != chunk.X || z >> 4 != chunk.Z) {
                throw new InvalidOperationException($"Heightmap read at {x},{z}, outside chunk {chunk.X},{chunk.Z}.");
            }

            int column = (z & 15) * 16 + (x & 15);
            return type switch {
                HeightmapType.MotionBlocking => chunk.MotionBlocking![column],
                HeightmapType.MotionBlockingNoLeaves => chunk.MotionBlockingNoLeaves![column],
                _ => throw new InvalidOperationException($"The fixture holds no {type} heightmap.")
            };
        }

        public int GetRawBrightness(int x, int y, int z) {
            int at = Index(x, y, z);
            return Math.Max(chunk.SkyLight![at], chunk.BlockLight![at]);
        }

        public Identifier GetBiome(int x, int y, int z) {
            (int quartX, int quartY, int quartZ) = _resolver.Resolve(x, y, z);
            return GetNoiseBiome(quartX, quartY, quartZ);
        }

        /// <remarks>The scenes' biomes do not change with height, so the fixture holds one layer.</remarks>
        public Identifier GetNoiseBiome(int quartX, int quartY, int quartZ) {
            int[] layer = fixture.Biomes[new Vec2<int>(quartX >> 2, quartZ >> 2)];
            return Identifier.Parse(fixture.BiomePalette[layer[(quartZ & 3) * 4 + (quartX & 3)]]);
        }
    }

    /// <summary>How far past the chunk's edge the band is recorded, and how wide that makes it.</summary>
    private const int Ring = 1, Side = 16 + 2 * Ring;

    private sealed record Fixture(long Seed, int MinY, int Height, string[] BlockPalette, string[] BiomePalette,
        Dictionary<Vec2<int>, int[]> Biomes, List<FixtureChunk> Chunks);

    private sealed record FixtureChunk(int X, int Z, int[]? MotionBlocking, int[]? MotionBlockingNoLeaves,
        int BandMinY, int BandHeight, int[]? Blocks, int[]? SkyLight, int[]? BlockLight, List<CompoundTag> Entities);

    private static Fixture Read(string path) {
        using FileStream file = File.OpenRead(path);
        using GZipStream gzip = new(file, CompressionMode.Decompress);
        using BinaryReader reader = new(gzip);

        long seed = BinaryPrimitives.ReadInt64BigEndian(reader.ReadBytes(8));
        int minY = ReadInt32(reader);
        int height = ReadInt32(reader);
        string[] blockPalette = ReadPalette(reader);
        string[] biomePalette = ReadPalette(reader);

        Dictionary<Vec2<int>, int[]> biomes = [];
        int grids = ReadInt32(reader);
        for (int i = 0; i < grids; i++) {
            int x = ReadInt32(reader);
            int z = ReadInt32(reader);
            biomes[new Vec2<int>(x, z)] = ReadShorts(reader, 16);
        }

        List<FixtureChunk> chunks = [];
        int count = ReadInt32(reader);
        for (int i = 0; i < count; i++) {
            int x = ReadInt32(reader);
            int z = ReadInt32(reader);
            bool terrain = reader.ReadByte() != 0;
            int[]? motionBlocking = null, noLeaves = null, blocks = null, sky = null, block = null;
            int bandMinY = 0, bandHeight = 0;
            if (terrain) {
                motionBlocking = ReadShorts(reader, 256);
                noLeaves = ReadShorts(reader, 256);
                bandMinY = ReadInt32(reader);
                bandHeight = ReadInt32(reader);
                blocks = ReadRuns(reader, bandHeight * Side * Side);
                sky = ReadRuns(reader, bandHeight * Side * Side);
                block = ReadRuns(reader, bandHeight * Side * Side);
            }

            List<CompoundTag> entities = [];
            int entityCount = ReadInt32(reader);
            for (int e = 0; e < entityCount; e++) {
                entities.Add(NbtRoot.Parse(reader.ReadBytes(ReadInt32(reader))));
            }

            chunks.Add(new FixtureChunk(x, z, motionBlocking, noLeaves, bandMinY, bandHeight, blocks, sky, block, entities));
        }

        return new Fixture(seed, minY, height, blockPalette, biomePalette, biomes, chunks);
    }

    private static int[] ReadShorts(BinaryReader reader, int count) {
        int[] values = new int[count];
        for (int i = 0; i < count; i++) {
            values[i] = BinaryPrimitives.ReadInt16BigEndian(reader.ReadBytes(2));
        }

        return values;
    }

    private static int[] ReadRuns(BinaryReader reader, int cells) {
        int[] values = new int[cells];
        int runs = ReadInt32(reader);
        int at = 0;
        for (int run = 0; run < runs; run++) {
            int length = ReadInt32(reader);
            int value = ReadInt32(reader);
            for (int i = 0; i < length; i++) {
                values[at++] = value;
            }
        }

        if (at != cells) {
            throw new InvalidDataException($"The runs cover {at} cells, not {cells}.");
        }

        return values;
    }

    private static string[] ReadPalette(BinaryReader reader) {
        string[] values = new string[ReadInt32(reader)];
        for (int i = 0; i < values.Length; i++) {
            int length = BinaryPrimitives.ReadUInt16BigEndian(reader.ReadBytes(2));
            values[i] = Encoding.UTF8.GetString(reader.ReadBytes(length));
        }

        return values;
    }

    private static int ReadInt32(BinaryReader reader) => BinaryPrimitives.ReadInt32BigEndian(reader.ReadBytes(4));
}
