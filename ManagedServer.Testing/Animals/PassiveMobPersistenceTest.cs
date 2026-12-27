using ManagedServer.Entities.Persistence;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Ambient;
using ManagedServer.Entities.Types.Equine;
using ManagedServer.Entities.Types.Tamable;
using ManagedServer.Entities.Types.Water;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using NBT;
using NBT.Tags;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Testing.Animals;

/// <summary>Each passive mob's vanilla keys survive a save and a load, and the keys are vanilla's names.</summary>
[TestFixture]
public class PassiveMobPersistenceTest {
    private ManagedMinecraftServer _server = null!;
    private World _world = null!;

    [SetUp]
    public void Setup() {
        _server = new ManagedMinecraftServer { LogAction = _ => { } };
        _world = _server.CreateWorld(new VoidProvider(), "minecraft:overworld", new FullBrightLightingProvider());
        _world.LoadChunk(new Vec2<int>(0, 0)).Wait();
    }

    [TearDown]
    public void TearDown() {
        _server.Stop();
    }

    private T RoundTrip<T>(T entity, out CompoundTag saved) where T : Entity {
        EntitySerialiser serialiser = new(_server.Registry);
        entity.Position = new Vec3<double>(1.5, 2.0, 3.5);
        saved = serialiser.Save(entity, _world)!;
        return (T)serialiser.Load(saved, _world)!;
    }

    [Test]
    public void RabbitTypeAndCarrots() {
        Rabbit loaded = RoundTrip(new Rabbit { Variant = Rabbit.RabbitVariant.Gold, MoreCarrotTicks = 17 }, out CompoundTag tag);
        Assert.That(tag["RabbitType"]!.GetInteger(), Is.EqualTo(4));
        Assert.That(loaded.Variant, Is.EqualTo(Rabbit.RabbitVariant.Gold));
        Assert.That(loaded.MoreCarrotTicks, Is.EqualTo(17));
    }

    [Test]
    public void TameWolf() {
        Wolf wolf = new() { OwnerUuid = Guid.NewGuid(), OrderedToSit = true, CollarColor = DyeColor.Lime };
        wolf.SetTame(true, true);
        wolf.Variant = WolfVariant.Ashen;
        Wolf loaded = RoundTrip(wolf, out CompoundTag tag);
        Assert.That(tag["Owner"], Is.InstanceOf<ArrayTag<int>>());
        Assert.That(tag["variant"] is StringTag { Value: var s1 } ? s1 : null, Is.EqualTo("minecraft:ashen"));
        Assert.That(loaded.IsTame, Is.True);
        Assert.That(loaded.OwnerUuid, Is.EqualTo(wolf.OwnerUuid));
        Assert.That(loaded.OrderedToSit, Is.True);
        Assert.That(loaded.CollarColor, Is.EqualTo(DyeColor.Lime));
        Assert.That(loaded.Variant.Identifier, Is.EqualTo(WolfVariant.Ashen.Identifier));
        Assert.That(loaded.GetAttributeValue(Attribute.MaxHealth), Is.EqualTo(40.0));
    }

    [Test]
    public void FoxTypeAndTrust() {
        Guid trusted = Guid.NewGuid();
        Fox fox = new() { Variant = Fox.FoxType.Snow };
        fox.AddTrusted(trusted);
        Fox loaded = RoundTrip(fox, out CompoundTag tag);
        Assert.That(tag["Type"] is StringTag { Value: var s1 } ? s1 : null, Is.EqualTo("snow"));
        Assert.That(loaded.Variant, Is.EqualTo(Fox.FoxType.Snow));
        Assert.That(loaded.TrustedUuids, Is.EqualTo(new[] { trusted }));
    }

    [Test]
    public void FishAndSquid() {
        Assert.That(RoundTrip(new Salmon { Variant = Salmon.Size.Large }, out CompoundTag salmon).Variant, Is.EqualTo(Salmon.Size.Large));
        Assert.That(salmon["type"] is StringTag { Value: var s1 } ? s1 : null, Is.EqualTo("large"));
        Assert.That(RoundTrip(new TropicalFish { PackedVariant = TropicalFish.CommonVariants[5] }, out _).PackedVariant,
            Is.EqualTo(TropicalFish.CommonVariants[5]));
        Assert.That(RoundTrip(new Pufferfish { PuffState = 2 }, out _).PuffState, Is.EqualTo(2));
        Assert.That(RoundTrip(new GlowSquid { DarkTicksRemaining = 50 }, out _).DarkTicksRemaining, Is.EqualTo(50));
        Assert.That(RoundTrip(new Cod { FromBucket = true }, out _).FromBucket, Is.True);
    }

    [Test]
    public void TheRest() {
        Assert.That(RoundTrip(new Bat { Resting = false }, out _).Resting, Is.False);
        Assert.That(RoundTrip(new Parrot { Variant = Parrot.ParrotVariant.Gray }, out _).Variant, Is.EqualTo(Parrot.ParrotVariant.Gray));
        Assert.That(RoundTrip(new Turtle { HomePos = new Vec3<int>(4, 5, 6), HasEgg = true }, out _).HomePos, Is.EqualTo(new Vec3<int>(4, 5, 6)));
        Assert.That(RoundTrip(new Horse { PackedVariant = 0x0302 }, out _).PackedVariant, Is.EqualTo(0x0302));
        Llama llama = RoundTrip(new Llama { Strength = 4, Variant = Llama.LlamaVariant.Gray }, out _);
        Assert.That((llama.Strength, llama.Variant), Is.EqualTo((4, Llama.LlamaVariant.Gray)));
        MushroomCow mooshroom = RoundTrip(new MushroomCow { Colour = MushroomCow.MooshroomVariant.Brown }, out CompoundTag cow);
        Assert.That(mooshroom.Colour, Is.EqualTo(MushroomCow.MooshroomVariant.Brown));
        Assert.That(cow["variant"], Is.Null, "a mooshroom has no cow variant");
        Assert.That(RoundTrip(new Ocelot { Trusting = true }, out _).Trusting, Is.True);
    }
}
