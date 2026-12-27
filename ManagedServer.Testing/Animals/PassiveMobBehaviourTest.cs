using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Ambient;
using ManagedServer.Entities.Types.Equine;
using ManagedServer.Entities.Types.Tamable;
using ManagedServer.Entities.Types.Water;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Impl;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Animals;

/// <summary>
/// The passive mobs given vanilla's AI on a grass field with a pond: that each one actually moves, and
/// stays where its kind belongs. These are behaviour checks, not parity; the arithmetic under them is
/// pinned by the navigation and control conformance tests.
/// </summary>
[TestFixture]
public class PassiveMobBehaviourTest {
    private ManagedMinecraftServer _server = null!;
    private World _world = null!;

    /// <summary>Grass at game y 0 (protocol 63), and a pond four deep from x 20 to 30.</summary>
    private sealed class FieldProvider : PerBlockTerrainProvider {
        public override uint GetBlock(int x, int y, int z) {
            bool pond = x is >= 20 and <= 30 && z is >= -6 and <= 6;
            if (pond) {
                return y switch {
                    <= 59 => Block.Stone.StateId,
                    <= 63 => Block.Water.StateId,
                    _ => Block.Air.StateId
                };
            }

            return y < 63 ? Block.Dirt.StateId : y == 63 ? Block.GrassBlock.StateId : Block.Air.StateId;
        }
    }

    [SetUp]
    public void Setup() {
        _server = new ManagedMinecraftServer { LogAction = _ => { } };
        _server.AddFeature(new PhysicsFeature());
        _server.AddFeature(new VanillaMobAiFeature());
        _world = _server.CreateWorld(new FieldProvider(), "minecraft:overworld", new FullBrightLightingProvider());
        for (int x = -2; x <= 3; x++) {
            for (int z = -2; z <= 2; z++) {
                _world.LoadChunk(new Vec2<int>(x, z)).Wait();
            }
        }
    }

    [TearDown]
    public void TearDown() {
        _server.Stop();
    }

    private void Advance(int ticks, Action? each = null) {
        for (int i = 0; i < ticks; i++) {
            typeof(ManagedMinecraftServer).GetProperty(nameof(ManagedMinecraftServer.CurrentTick))!
                .SetValue(_server, _server.CurrentTick + 1);
            _server.Events.CallEvent(new ServerTickEvent {
                Delta = TimeSpan.FromMilliseconds(50), TargetDelta = TimeSpan.FromMilliseconds(50), Server = _server
            });
            each?.Invoke();
        }
    }

    private T Place<T>(T mob, double x, double y, double z) where T : Mob {
        mob.Position = new Vec3<double>(x, y, z);
        mob.OnGround = y == 0.0;
        mob.SetWorld(_world);
        return mob;
    }

    /// <summary>Walks a mob for a while, resetting its idle time as a nearby player would, and returns how far it went.</summary>
    private double Wander(Mob mob, int ticks) {
        double path = 0.0;
        Vec3<double> last = mob.Position;
        Advance(ticks, () => {
            mob.NoActionTime = 0;
            Vec3<double> now = mob.Position;
            path += Math.Sqrt(Math.Pow(now.X - last.X, 2) + Math.Pow(now.Y - last.Y, 2) + Math.Pow(now.Z - last.Z, 2));
            last = now;
        });
        return path;
    }

    [Test]
    public void LandAnimalsWander() {
        foreach (Mob mob in new Mob[] { new Rabbit(), new Fox(), new Wolf(), new Turtle(), new Horse(), new MushroomCow(), new Ocelot(), new Cat(), new PolarBear(), new Llama() }) {
            Place(mob, 0.5, 0.0, 0.5);
            double path = Wander(mob, 1200);
            Assert.That(path, Is.GreaterThan(2.0), $"{mob.Type.Identifier} stood still");
            mob.SetWorld(null);
        }
    }

    [Test]
    public void FishSwimAndStayInWater() {
        foreach (Mob mob in new Mob[] { new Cod(), new Salmon(), new TropicalFish(), new Pufferfish(), new Squid(), new GlowSquid(), new Dolphin() }) {
            Place(mob, 25.5, -2.0, 0.5);
            double path = Wander(mob, 1200);
            Assert.That(path, Is.GreaterThan(2.0), $"{mob.Type.Identifier} did not swim");
            Assert.That(((LivingEntity)mob).IsInWater, Is.True, $"{mob.Type.Identifier} left the water");
            mob.SetWorld(null);
        }
    }

    [Test]
    public void BatFlies() {
        Bat bat = Place(new Bat(), 0.5, 3.0, 0.5);
        double path = Wander(bat, 400);
        Assert.That(bat.Resting, Is.False, "a bat under open sky does not stay resting");
        Assert.That(path, Is.GreaterThan(5.0));
    }

    [Test]
    public void ParrotFlies() {
        Parrot parrot = Place(new Parrot(), 0.5, 0.0, 0.5);
        double maxY = 0.0;
        Advance(2400, () => {
            parrot.NoActionTime = 0;
            maxY = Math.Max(maxY, parrot.Position.Y);
        });
        Assert.That(maxY, Is.GreaterThan(1.0), "the parrot never left the ground");
    }
}
