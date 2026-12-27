using System.Globalization;
using ManagedServer.Entities.Persistence;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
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
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;

namespace ManagedServer.Testing.Spawning;

/// <summary>
/// Writes an <c>entities/</c> region folder through <see cref="EntityPersistenceFeature"/>, with a list of
/// what each entity in it was, for <c>Conformance/entitystorage.sh</c> to load with vanilla's own
/// <c>EntityType.loadEntityRecursive</c> and compare.
/// </summary>
/// <remarks>
/// Explicit, since it writes outside the test directory: the script runs it with
/// <c>ENTITY_SAMPLES_DIR</c> set.
/// </remarks>
[TestFixture]
[Explicit]
public class EntityStorageSamples {
    private sealed class FlatTerrain : ITerrainProvider {
        public void GetChunk(ref ChunkData chunk) {
            chunk.SetBlock(0, 0, 0, Block.Stone);
        }
    }

    [Test]
    public void Write() {
        string directory = Environment.GetEnvironmentVariable("ENTITY_SAMPLES_DIR")
                           ?? Path.Combine(TestContext.CurrentContext.TestDirectory, "entity-samples");
        string entities = Path.Combine(directory, "entities");
        if (Directory.Exists(entities)) {
            Directory.Delete(entities, true);
        }

        ManagedMinecraftServer server = ManagedMinecraftServer.New();
        server.LogAction = _ => { };
        World world = server.CreateWorld(new FlatTerrain(), "minecraft:overworld", new FullBrightLightingProvider());
        world.Sink = new CodecTerrainStore(new AnvilChunkCodec(VanillaRegistry.Data), new MemoryChunkBlobStore());

        EntityChunkStore store = new(new AnvilRegionBlobStore(entities));
        world.AddFeature(new EntityPersistenceFeature(store));
        world.AddFeature(new ChunkGenerationSpawnFeature(
            VanillaTerrainGeneratorFor(), EntityFactory.Default));
        world.LoadChunks([new Vec2<int>(0, 0), new Vec2<int>(-1, 2), new Vec2<int>(5, -3)]).Wait(TimeSpan.FromSeconds(30));

        EntityFactory factory = EntityFactory.Default;
        List<string> expected = [];

        Mob sheep = (Mob)factory.Create(EntityType.Sheep)!;
        sheep.Position = new Vec3<double>(3.5, 64, 7.25);
        sheep.Yaw = Angle.FromDegrees(91.30834f);
        sheep.LeftHanded = true;
        sheep.Health = 6.5f;
        sheep.SetTag(ChunkGenerationSpawnFeature.FinalizedData, new CompoundTag(
            ("Color", new ByteTag(15)), ("Age", new IntegerTag(-24000))));
        world.Spawn(sheep);
        expected.Add(Line(sheep, "health=6.5 left=true color=15 baby=true"));

        Mob cow = (Mob)factory.Create(EntityType.Cow)!;
        cow.Position = new Vec3<double>(-10.75, 70, 40.5);
        cow.Yaw = Angle.FromDegrees(208.35219f);
        cow.SetTag(ChunkGenerationSpawnFeature.FinalizedData, new CompoundTag(
            ("variant", new StringTag("minecraft:cold")), ("sound_variant", new StringTag("minecraft:moody"))));
        world.Spawn(cow);
        expected.Add(Line(cow, "health=10.0 left=false variant=minecraft:cold sound_variant=minecraft:moody"));

        Mob rabbit = (Mob)factory.Create(EntityType.Rabbit)!;
        rabbit.Position = new Vec3<double>(84.49000000953674, 65, -40);
        rabbit.SetTag(ChunkGenerationSpawnFeature.FinalizedData, new CompoundTag(("RabbitType", new IntegerTag(5))));
        world.Spawn(rabbit);
        expected.Add(Line(rabbit, "health=3.0 left=false rabbit_type=5"));

        Slime slime = (Slime)factory.Create(EntityType.Slime)!;
        slime.SetSize(3, true);
        slime.Position = new Vec3<double>(6.5, 64, -2.5);
        slime.WasOnGround = true;
        world.Spawn(slime);
        expected.Add(Line(slime, "health=9.0 left=false size=3 was_on_ground=true"));

        Enderman enderman = (Enderman)factory.Create(EntityType.Enderman)!;
        enderman.Position = new Vec3<double>(-4.5, 64, 9.5);
        enderman.CarriedBlock = Block.GrassBlock;
        enderman.PersistentAngerEndTime = 123456;
        // No angry_at: vanilla resolves it against the level's entity manager on load, which the
        // harness's level has not got. It is written with the same UUID codec as the entity's own.
        world.Spawn(enderman);
        expected.Add(Line(enderman, "health=40.0 left=false carried=minecraft:grass_block anger_end=123456"));

        Endermite endermite = (Endermite)factory.Create(EntityType.Endermite)!;
        endermite.Position = new Vec3<double>(0.5, 64, 12.5);
        endermite.Life = 1234;
        world.Spawn(endermite);
        expected.Add(Line(endermite, "health=8.0 left=false lifetime=1234"));

        ItemEntity item = new(new ItemStack(Item.Cobblestone, 17)) { Position = new Vec3<double>(1.25, 65, 2.5), Age = 40, PickupDelay = 7 };
        world.Spawn(item);
        expected.Add(Line(item, "item=minecraft:cobblestone count=17 age=40 pickup_delay=7"));

        Entity orb = factory.Create(EntityType.ExperienceOrb)!;
        orb.Meta = new ExperienceOrbMeta(7);
        orb.Position = new Vec3<double>(2.5, 66, 3.5);
        world.Spawn(orb);
        expected.Add(Line(orb, "value=7"));

        ManagedServer.Entities.Types.Monsters.Creeper creeper = (ManagedServer.Entities.Types.Monsters.Creeper)factory.Create(EntityType.Creeper)!;
        creeper.Position = new Vec3<double>(5.5, 64, -3.5);
        creeper.Powered = true;
        creeper.MaxSwell = 42;
        creeper.ExplosionRadius = 5;
        creeper.Ignite();
        world.Spawn(creeper);
        expected.Add(Line(creeper, "health=20.0 left=false powered=true max_swell=42 explosion_radius=5 ignited=true"));

        PrimedTnt tnt = new() { Position = new Vec3<double>(6.5, 64, 4.5), Fuse = 33, ExplosionPower = 9.5f };
        world.Spawn(tnt);
        expected.Add(Line(tnt, "fuse=33 explosion_power=9.5 block_state=minecraft:tnt"));

        world.Save(world.Sink);
        store.Dispose();
        File.WriteAllLines(Path.Combine(directory, "expected.txt"), expected);
        TestContext.Out.WriteLine($"Wrote {expected.Count} entities to {entities}");
    }

    private static ManagedServer.Terrain.VanillaTerrainGenerator VanillaTerrainGeneratorFor() {
        return ManagedServer.Terrain.VanillaTerrainGenerator.Overworld(ManagedServer.Testing.Terrain.VanillaPack.Source, 0);
    }

    private static string Line(Entity entity, string extra) {
        string F(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        return $"{entity.Uuid} {entity.Type.Identifier} {F(entity.Position.X)} {F(entity.Position.Y)} {F(entity.Position.Z)} "
               + $"yaw={entity.Yaw.DegreesF.ToString("R", CultureInfo.InvariantCulture)} {extra}";
    }
}
