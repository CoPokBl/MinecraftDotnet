using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Features.Undead;
using ManagedServer.Fluids;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using EnvironmentAttribute = Minecraft.Data.Generated.EnvironmentAttribute;

namespace ManagedServer.Testing.Undead;

/// <summary>
/// <see cref="SunBurnFeature"/> in a world: the timeline decides whether monsters burn at all, a helmet
/// takes the sun instead, and a husk is not in the tag. The draw itself is pinned by
/// <c>ProjectileConformanceTest.SunBurnDecisionsMatchVanilla</c>.
/// </summary>
[TestFixture]
public class SunBurnFeatureTest {
    private ManagedMinecraftServer _server = null!;
    private World _world = null!;

    private sealed class Floor : PerBlockTerrainProvider {
        public override uint GetBlock(int x, int y, int z) => y == 63 ? Block.Stone.StateId : Block.Air.StateId;
    }

    [SetUp]
    public void Setup() {
        _server = new ManagedMinecraftServer { LogAction = _ => { } };
        _world = _server.CreateWorld(new Floor(), "minecraft:overworld", new FullBrightLightingProvider());
        _world.LoadChunk(new Vec2<int>(0, 0)).Wait();
    }

    [TearDown]
    public void TearDown() => _server.Stop();

    private T Spawn<T>(T mob) where T : Monster {
        mob.Position = new Vec3<double>(8.5, 0, 8.5);
        mob.SetWorld(_world);
        return mob;
    }

    private void BurnFor(Monster mob, int ticks) {
        for (int i = 0; i < ticks; i++) {
            SunBurnFeature.BurnUndead(_world, mob);
        }
    }

    [Test]
    public void MonstersBurnByDayAndNotByNight() {
        _world.Time = 1000;
        Assert.That(_world.EnvironmentValue(EnvironmentAttribute.GameplayMonstersBurn, new Vec3<double>(8.5, 1, 8.5)), Is.True);
        _world.Time = 18000;
        Assert.That(_world.EnvironmentValue(EnvironmentAttribute.GameplayMonstersBurn, new Vec3<double>(8.5, 1, 8.5)), Is.False);
    }

    [Test]
    public void AZombieInDaylightCatchesFire() {
        _world.Time = 1000;
        Zombie zombie = Spawn(new Zombie());
        Assert.That(SunBurnFeature.BurnsInDaylight(_server.Registry, zombie), Is.True);
        BurnFor(zombie, 200);
        Assert.That(EntityFluids.FireTicks(zombie), Is.EqualTo(160));
        Assert.That(((zombie.Meta.Status ?? EntityStatus.None) & EntityStatus.OnFire) != 0, Is.True);
    }

    [Test]
    public void AHelmetTakesTheSunAndWears() {
        _world.Time = 1000;
        Skeleton skeleton = Spawn(new Skeleton());
        skeleton.SetEquipmentItem(EquipmentSlot.Helmet, new ItemStack(Item.LeatherHelmet));
        BurnFor(skeleton, 400);
        Assert.That(EntityFluids.FireTicks(skeleton), Is.Zero);
        Assert.That(skeleton.GetEquipmentItem(EquipmentSlot.Helmet).GetDamageValue(), Is.GreaterThan(0));
    }

    [Test]
    public void AHuskNeverBurns() {
        _world.Time = 1000;
        Husk husk = Spawn(new Husk());
        Assert.That(SunBurnFeature.BurnsInDaylight(_server.Registry, husk), Is.False);
    }

    [Test]
    public void NothingBurnsAtNight() {
        _world.Time = 18000;
        Zombie zombie = Spawn(new Zombie());
        BurnFor(zombie, 400);
        Assert.That(EntityFluids.FireTicks(zombie), Is.Zero);
    }
}
