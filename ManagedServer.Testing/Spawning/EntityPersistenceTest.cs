using System.Buffers.Binary;
using System.IO.Compression;
using ManagedServer.Entities.Persistence;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Features.Impl;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Generated;
using Minecraft.Implementations.AnvilWorld;
using Minecraft.Implementations.Server.Terrain;
using Minecraft.Implementations.Storage;
using Minecraft.Implementations.Storage.Stores;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;

namespace ManagedServer.Testing.Spawning;

[TestFixture]
public class EntityPersistenceTest {
    private sealed class FlatTerrain : ITerrainProvider {
        public void GetChunk(ref ChunkData chunk) {
            chunk.SetBlock(0, 0, 0, Block.Stone);
        }
    }

    private static ManagedMinecraftServer NewServer() {
        ManagedMinecraftServer server = ManagedMinecraftServer.New();
        server.LogAction = _ => { };
        return server;
    }

    private static World NewWorld(ManagedMinecraftServer server, MemoryChunkBlobStore terrain) {
        World world = server.CreateWorld(new FlatTerrain(), "minecraft:overworld", new FullBrightLightingProvider());
        world.Sink = new CodecTerrainStore(new AnvilChunkCodec(VanillaRegistry.Data), terrain);
        return world;
    }

    private static void Tick(ManagedMinecraftServer server) {
        server.Events.CallEvent(new ServerTickEvent {
            Delta = TimeSpan.Zero,
            TargetDelta = TimeSpan.FromMilliseconds(50),
            Server = server
        });
    }

    private static Mob[] Mobs(World world) => world.Entities.GetEntities().OfType<Mob>().ToArray();

    [Test]
    public void ARoundTripKeepsWhatTheSerialiserOwns() {
        ManagedMinecraftServer server = NewServer();
        World world = NewWorld(server, new MemoryChunkBlobStore());
        EntitySerialiser serialiser = new(server.Registry);

        Mob sheep = (Mob)serialiser.Factory.Create(EntityType.Sheep)!;
        sheep.Position = new Vec3<double>(12.5, 70, -3.25);
        sheep.Velocity = new Vec3<double>(0.1, -0.08, 0);
        sheep.Yaw = Angle.FromDegrees(143.3257f);
        sheep.Pitch = Angle.FromDegrees(-12f);
        sheep.LeftHanded = true;
        sheep.Health = 5.5f;
        sheep.FallDistance = 1.25;
        sheep.OnGround = true;
        sheep.SetEquipmentItem(Minecraft.Schemas.Entities.EquipmentSlot.MainHand, new ItemStack(Item.Wheat, 3));

        CompoundTag saved = serialiser.Save(sheep, world)!;
        Mob loaded = (Mob)serialiser.Load(saved, world)!;

        Assert.Multiple(() => {
            Assert.That(loaded.Type.Identifier, Is.EqualTo(EntityType.Sheep.Identifier));
            Assert.That(loaded.Uuid, Is.EqualTo(sheep.Uuid));
            Assert.That(loaded.Position, Is.EqualTo(sheep.Position));
            Assert.That(loaded.Velocity, Is.EqualTo(sheep.Velocity));
            Assert.That(loaded.Yaw.DegreesF, Is.EqualTo(143.3257f));
            Assert.That(loaded.Pitch.DegreesF, Is.EqualTo(-12f));
            Assert.That(loaded.LeftHanded, Is.True);
            Assert.That(loaded.Health, Is.EqualTo(5.5f));
            Assert.That(loaded.FallDistance, Is.EqualTo(1.25));
            Assert.That(loaded.OnGround, Is.True);
            Assert.That(loaded.GetEquipmentItem(Minecraft.Schemas.Entities.EquipmentSlot.MainHand).Count, Is.EqualTo(3));
        });

        ItemEntity item = new(new ItemStack(Item.Cobblestone, 17)) { Position = new Vec3<double>(1, 2, 3), Age = 40, PickupDelay = 7 };
        ItemEntity itemBack = (ItemEntity)serialiser.Load(serialiser.Save(item, world)!, world)!;
        Assert.Multiple(() => {
            Assert.That(itemBack.Item!.Type.Identifier, Is.EqualTo(Item.Cobblestone.Identifier));
            Assert.That(itemBack.Item!.Count, Is.EqualTo(17));
            Assert.That(itemBack.Age, Is.EqualTo(40));
            Assert.That(itemBack.PickupDelay, Is.EqualTo(7));
        });
    }

    /// <summary>The animal classes are what the factory builds, and their own state goes under vanilla's keys.</summary>
    [Test]
    public void AnAnimalsOwnStateRoundTrips() {
        ManagedMinecraftServer server = NewServer();
        World world = NewWorld(server, new MemoryChunkBlobStore());
        EntitySerialiser serialiser = new(server.Registry);

        Sheep sheep = (Sheep)serialiser.Factory.Create(EntityType.Sheep)!;
        sheep.Age = -1200;
        sheep.ForcedAge = 40;
        sheep.InLove = 300;
        sheep.Color = DyeColor.Lime;
        sheep.Sheared = true;

        Chicken chicken = (Chicken)serialiser.Factory.Create(EntityType.Chicken)!;
        chicken.EggTime = 4321;
        chicken.Variant = ChickenVariant.Warm;

        Cow cow = (Cow)serialiser.Factory.Create(EntityType.Cow)!;
        cow.Variant = CowVariant.Cold;

        CompoundTag savedSheep = serialiser.Save(sheep, world)!;
        Sheep sheepBack = (Sheep)serialiser.Load(savedSheep, world)!;
        Chicken chickenBack = (Chicken)serialiser.Load(serialiser.Save(chicken, world)!, world)!;
        Cow cowBack = (Cow)serialiser.Load(serialiser.Save(cow, world)!, world)!;

        Assert.Multiple(() => {
            Assert.That(savedSheep["Color"]!.GetByte(), Is.EqualTo((sbyte)DyeColor.Lime));
            Assert.That(sheepBack.Age, Is.EqualTo(-1200));
            Assert.That(sheepBack.IsBaby, Is.True);
            Assert.That(sheepBack.ForcedAge, Is.EqualTo(40));
            Assert.That(sheepBack.InLove, Is.EqualTo(300));
            Assert.That(sheepBack.Color, Is.EqualTo(DyeColor.Lime));
            Assert.That(sheepBack.Sheared, Is.True);
            Assert.That(chickenBack.EggTime, Is.EqualTo(4321));
            Assert.That(chickenBack.Variant.Identifier, Is.EqualTo(ChickenVariant.Warm.Identifier));
            Assert.That(cowBack.Variant.Identifier, Is.EqualTo(CowVariant.Cold.Identifier));
        });
    }

    /// <summary>The keys a feature adds on save come back to it on load, which is the extension point.</summary>
    [Test]
    public void AFeaturesOwnKeysTravelThroughTheEvents() {
        ManagedMinecraftServer server = NewServer();
        World world = NewWorld(server, new MemoryChunkBlobStore());
        EntitySerialiser serialiser = new(server.Registry);

        world.Events.AddListener<EntitySaveEvent>(e => e.Data["Color"] = new ByteTag(14));
        sbyte? color = null;
        world.Events.AddListener<EntityLoadEvent>(e => color = e.Data["Color"]?.GetByte());

        Entity sheep = serialiser.Factory.Create(EntityType.Sheep)!;
        CompoundTag saved = serialiser.Save(sheep, world)!;
        serialiser.Load(saved, world);

        Assert.That(color, Is.EqualTo(14));
    }

    /// <summary>
    /// Vanilla's own saved mobs, out of the spawning fixture, read through the serialiser and written
    /// back: every key it owns comes out with the value vanilla wrote.
    /// </summary>
    [Test]
    public void VanillasSavedMobsReadBack() {
        ManagedMinecraftServer server = NewServer();
        World world = NewWorld(server, new MemoryChunkBlobStore());
        EntitySerialiser serialiser = new(server.Registry);

        string[] owned = ["id", "Pos", "Motion", "Rotation", "fall_distance", "OnGround", "UUID", "Air", "Health", "AbsorptionAmount", "LeftHanded"];
        int compared = 0;
        foreach (CompoundTag vanilla in VanillaMobs().Take(60)) {
            Entity entity = serialiser.Load(vanilla, world)!;
            CompoundTag ours = serialiser.Save(entity, world)!;
            foreach (string key in owned) {
                Assert.That(ours[key], Is.EqualTo(vanilla[key]), $"{vanilla["id"].GetString()}'s {key}");
            }

            compared++;
        }

        Assert.That(compared, Is.GreaterThan(0));
    }

    [Test]
    public void TheStoreWritesVanillasEntityChunk() {
        MemoryChunkBlobStore blobs = new();
        EntityChunkStore store = new(blobs);
        CompoundTag entity = new(("id", new StringTag("minecraft:pig")));

        store.Write(new Vec2<int>(-3, 7), [entity]);
        Assert.That(blobs.TryRead(new Vec2<int>(-3, 7), out byte[] bytes), Is.True);

        CompoundTag root = NbtRoot.Parse(bytes);
        Assert.Multiple(() => {
            Assert.That(root["DataVersion"].GetInteger(), Is.EqualTo(GameVersion.DataVersion));
            Assert.That(root["Position"].GetIntegers().ToArray(), Is.EqualTo(new[] { -3, 7 }));
            Assert.That(root["Entities"].GetList().Tags.Length, Is.EqualTo(1));
        });

        store.Write(new Vec2<int>(-3, 7), []);
        Assert.That(blobs.TryRead(new Vec2<int>(-3, 7), out _), Is.False, "an emptied chunk is deleted");
    }

    /// <summary>
    /// A mob saved by one server is loaded by the next exactly once, at the same place with the same
    /// UUID, and saving again does not grow the file.
    /// </summary>
    [Test]
    public void EntitiesComeBackOnceAcrossARestart() {
        MemoryChunkBlobStore terrain = new();
        MemoryChunkBlobStore entityBlobs = new();

        ManagedMinecraftServer first = NewServer();
        World before = NewWorld(first, terrain);
        before.AddFeature(new EntityPersistenceFeature(new EntityChunkStore(entityBlobs)));
        before.LoadChunks([new Vec2<int>(0, 0), new Vec2<int>(1, 0)]).Wait(TimeSpan.FromSeconds(30));

        Mob cow = new(EntityType.Cow) { Position = new Vec3<double>(20.5, 1, 4.5) };
        before.Spawn(cow);
        before.Save(before.Sink!);
        before.Save(before.Sink!);

        Assert.That(new EntityChunkStore(entityBlobs).TryRead(new Vec2<int>(1, 0), out IReadOnlyList<CompoundTag> stored), Is.True);
        Assert.That(stored, Has.Count.EqualTo(1));

        ManagedMinecraftServer second = NewServer();
        World after = NewWorld(second, terrain);
        after.AddFeature(new EntityPersistenceFeature(new EntityChunkStore(entityBlobs)));
        after.LoadChunks([new Vec2<int>(0, 0), new Vec2<int>(1, 0)]).Wait(TimeSpan.FromSeconds(30));
        for (int i = 0; i < 5; i++) {
            Tick(second);
        }

        Mob[] mobs = Mobs(after);
        Assert.That(mobs, Has.Length.EqualTo(1));
        Assert.Multiple(() => {
            Assert.That(mobs[0].Uuid, Is.EqualTo(cow.Uuid));
            Assert.That(mobs[0].Position, Is.EqualTo(cow.Position));
        });

        // Walking it into the next chunk moves it there on the next save, and the chunk it left is
        // deleted rather than keeping a second copy.
        mobs[0].Position = new Vec3<double>(4.5, 1, 4.5);
        after.Save(after.Sink!);
        EntityChunkStore check = new(entityBlobs);
        Assert.That(check.TryRead(new Vec2<int>(1, 0), out _), Is.False);
        Assert.That(check.TryRead(new Vec2<int>(0, 0), out IReadOnlyList<CompoundTag> moved), Is.True);
        Assert.That(moved, Has.Count.EqualTo(1));
    }

    /// <summary>An entity this build cannot make is written back as it was stored rather than dropped.</summary>
    [Test]
    public void AnEntityThatCannotLoadIsKeptOnDisk() {
        MemoryChunkBlobStore terrain = new();
        MemoryChunkBlobStore entityBlobs = new();
        CompoundTag stand = new(
            ("id", new StringTag(EntityType.ArmorStand.Identifier.ToString())),
            ("Pos", new ListTag(new DoubleTag(3.5), new DoubleTag(1), new DoubleTag(3.5))),
            ("Invisible", new ByteTag(1)));
        new EntityChunkStore(entityBlobs).Write(new Vec2<int>(0, 0), [stand]);

        ManagedMinecraftServer server = NewServer();
        World world = NewWorld(server, terrain);
        world.AddFeature(new EntityPersistenceFeature(new EntityChunkStore(entityBlobs)));
        world.LoadChunks([new Vec2<int>(0, 0)]).Wait(TimeSpan.FromSeconds(30));
        for (int i = 0; i < 5; i++) {
            Tick(server);
        }

        world.Save(world.Sink!);
        world.Save(world.Sink!);

        Assert.That(new EntityChunkStore(entityBlobs).TryRead(new Vec2<int>(0, 0), out IReadOnlyList<CompoundTag> stored), Is.True);
        Assert.Multiple(() => {
            Assert.That(stored, Has.Count.EqualTo(1));
            Assert.That(stored[0]["id"]!.GetString(), Is.EqualTo(EntityType.ArmorStand.Identifier.ToString()));
            Assert.That(stored[0]["Invisible"]!.GetByte(), Is.EqualTo((sbyte)1));
        });
    }

    /// <summary>The mobs the spawning fixture's real spawner saved, as their compounds.</summary>
    private static IEnumerable<CompoundTag> VanillaMobs() {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Spawning", "vanilla-spawns.bin.gz");
        using FileStream file = File.OpenRead(path);
        using GZipStream gzip = new(file, CompressionMode.Decompress);
        using BinaryReader reader = new(gzip);

        reader.ReadBytes(8 + 4 + 4);
        for (int palettes = 0; palettes < 2; palettes++) {
            int count = ReadInt32(reader);
            for (int i = 0; i < count; i++) {
                reader.ReadBytes(BinaryPrimitives.ReadUInt16BigEndian(reader.ReadBytes(2)));
            }
        }

        int grids = ReadInt32(reader);
        for (int i = 0; i < grids; i++) {
            reader.ReadBytes(8 + 16 * 2);
        }

        List<CompoundTag> mobs = [];
        int chunks = ReadInt32(reader);
        for (int i = 0; i < chunks; i++) {
            reader.ReadBytes(8);
            if (reader.ReadByte() != 0) {
                reader.ReadBytes(256 * 2 * 2);
                reader.ReadBytes(4 + 4);
                for (int layer = 0; layer < 3; layer++) {
                    int runs = ReadInt32(reader);
                    reader.ReadBytes(runs * 8);
                }
            }

            int entities = ReadInt32(reader);
            for (int e = 0; e < entities; e++) {
                mobs.Add(NbtRoot.Parse(reader.ReadBytes(ReadInt32(reader))));
            }
        }

        return mobs;
    }

    private static int ReadInt32(BinaryReader reader) => BinaryPrimitives.ReadInt32BigEndian(reader.ReadBytes(4));
}
