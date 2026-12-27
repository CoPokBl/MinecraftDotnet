using System.IO.Compression;
using System.Text;
using ManagedServer.Ai.Control;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Pathfinding;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using Path = ManagedServer.Pathfinding.Path;

namespace ManagedServer.Testing.Ai;

/// <summary>
/// Replays one tick of vanilla's <c>SmoothSwimmingMoveControl</c> (with the dolphin's arguments),
/// <c>FlyingMoveControl</c> (the parrot's) and <c>AbstractFish.FishMoveControl</c>, recorded by
/// <c>Conformance/swimflycontrols.sh</c> over 180 seeded states: the rotations, speed, the three inputs, the
/// velocity and the gravity flag, all compared exactly.
/// <p/>
/// Not covered: the fish's rise while its eyes are under water, since the harness's mob has no fluid
/// tracker, and anything about the travel the inputs feed.
/// </summary>
[TestFixture]
public class SwimFlyControlConformanceTest {
    private const string Fixture = "Ai/vanilla-swimfly-controls.bin.gz";

    public sealed record Case(string Kind, Identifier Entity, Vec3<double> Position, float Yaw, float Pitch, float Speed,
        Vec3<double> Velocity, bool InWater, bool OnGround, bool MoveTo, Vec3<double> Wanted, double Modifier,
        float YawAfter, float PitchAfter, float BodyAfter, float HeadAfter, float SpeedAfter, float Xxa, float Yya, float Zza,
        Vec3<double> VelocityAfter, bool NoGravity);

    private static IEnumerable<TestCaseData> Cases() {
        Case[] cases = Load();
        for (int i = 0; i < cases.Length; i++) {
            yield return new TestCaseData(cases[i]).SetName($"Control({cases[i].Kind} {i})");
        }
    }

    private static ManagedMinecraftServer? _server;
    private static World? _world;

    [OneTimeSetUp]
    public void Setup() {
        _server = new ManagedMinecraftServer { LogAction = _ => { } };
        _world = _server.CreateWorld(new VoidProvider(), "minecraft:overworld", new FullBrightLightingProvider());
        for (int x = -2; x <= 1; x++) {
            for (int z = -2; z <= 1; z++) {
                _world.LoadChunk(new Vec2<int>(x, z)).Wait();
            }
        }
    }

    [OneTimeTearDown]
    public void TearDown() {
        _server?.Stop();
    }

    [TestCaseSource(nameof(Cases))]
    public void TheTickMatchesVanilla(Case c) {
        World world = _world!;
        Vec3<int> at = c.Position.ToBlockPos();
        bool water = c.InWater && c.Kind != "fish";
        for (int x = at.X - 2; x <= at.X + 2; x++) {
            for (int y = at.Y - 2; y <= at.Y + 3; y++) {
                for (int z = at.Z - 2; z <= at.Z + 2; z++) {
                    world.SetBlock(new Vec3<int>(x, y, z), water ? Block.Water : Block.Air);
                }
            }
        }

        Mob mob = (Mob)Mobs.Create(world.Server.Registry.EntityTypes[c.Entity])!;
        mob.Position = c.Position;
        mob.SetWorld(world);
        try {
            MoveControl control = c.Kind switch {
                "flying" => new FlyingMoveControl(mob, 10, false),
                "fish" => mob.MoveControl,
                _ => new SmoothSwimmingMoveControl(mob, 85, 10, 0.02f, 0.1f, true)
            };

            mob.Yaw = Angle.FromDegrees(c.Yaw);
            mob.Pitch = Angle.FromDegrees(c.Pitch);
            mob.BodyYaw = Angle.FromDegrees(c.Yaw);
            mob.HeadYaw = Angle.FromDegrees(c.Yaw);
            mob.Speed = c.Speed;
            mob.Velocity = c.Velocity;
            mob.OnGround = c.OnGround;
            Assert.That(mob.IsInWater, Is.EqualTo(water), "the scene's water");
            mob.Navigation.MoveTo(new Path([new Node(0, 0, 0)], Vec3<int>.Zero, true), 1.0);
            if (c.MoveTo) {
                control.SetWantedPosition(c.Wanted.X, c.Wanted.Y, c.Wanted.Z, c.Modifier);
            }

            control.Tick();

            Assert.Multiple(() => {
                Assert.That(mob.Yaw.DegreesF, Is.EqualTo(c.YawAfter), "yaw");
                Assert.That(mob.Pitch.DegreesF, Is.EqualTo(c.PitchAfter), "pitch");
                Assert.That(mob.BodyYaw.DegreesF, Is.EqualTo(c.BodyAfter), "body yaw");
                Assert.That(mob.HeadYaw.DegreesF, Is.EqualTo(c.HeadAfter), "head yaw");
                Assert.That(mob.Speed, Is.EqualTo(c.SpeedAfter), "speed");
                Assert.That(mob.Xxa, Is.EqualTo(c.Xxa), "xxa");
                Assert.That(mob.Yya, Is.EqualTo(c.Yya), "yya");
                Assert.That(mob.Zza, Is.EqualTo(c.Zza), "zza");
                Assert.That(mob.Velocity.X, Is.EqualTo(c.VelocityAfter.X), "velocity x");
                Assert.That(mob.Velocity.Y, Is.EqualTo(c.VelocityAfter.Y), "velocity y");
                Assert.That(mob.Velocity.Z, Is.EqualTo(c.VelocityAfter.Z), "velocity z");
                Assert.That(mob.NoGravity, Is.EqualTo(c.NoGravity), "no gravity");
            });
        }
        finally {
            mob.SetWorld(null);
        }
    }

    private static Case[] Load() {
        string path = System.IO.Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        if (!File.Exists(path)) {
            throw new FileNotFoundException($"{Fixture} is missing. Regenerate it with Conformance/swimflycontrols.sh.");
        }

        using FileStream file = File.OpenRead(path);
        using GZipStream unzipped = new(file, CompressionMode.Decompress);
        using BinaryReader r = new(unzipped);
        if (Encoding.ASCII.GetString(r.ReadBytes(6)) != "MCSFC1") {
            throw new InvalidDataException("unexpected fixture format");
        }

        Case[] cases = new Case[ReadInt(r)];
        for (int i = 0; i < cases.Length; i++) {
            string kind = ReadUtf(r);
            Identifier entity = Identifier.Parse(ReadUtf(r));
            Vec3<double> pos = new(ReadDouble(r), ReadDouble(r), ReadDouble(r));
            float yaw = ReadFloat(r), pitch = ReadFloat(r), speed = ReadFloat(r);
            Vec3<double> velocity = new(ReadDouble(r), ReadDouble(r), ReadDouble(r));
            bool inWater = r.ReadBoolean(), onGround = r.ReadBoolean(), moveTo = r.ReadBoolean();
            Vec3<double> wanted = new(ReadDouble(r), ReadDouble(r), ReadDouble(r));
            double modifier = ReadDouble(r);
            float yawAfter = ReadFloat(r), pitchAfter = ReadFloat(r), body = ReadFloat(r), head = ReadFloat(r);
            float speedAfter = ReadFloat(r), xxa = ReadFloat(r), yya = ReadFloat(r), zza = ReadFloat(r);
            Vec3<double> velocityAfter = new(ReadDouble(r), ReadDouble(r), ReadDouble(r));
            bool noGravity = r.ReadBoolean();
            cases[i] = new Case(kind, entity, pos, yaw, pitch, speed, velocity, inWater, onGround, moveTo, wanted, modifier,
                yawAfter, pitchAfter, body, head, speedAfter, xxa, yya, zza, velocityAfter, noGravity);
        }

        return cases;
    }

    private static int ReadInt(BinaryReader reader) {
        byte[] b = reader.ReadBytes(4);
        return (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
    }

    private static float ReadFloat(BinaryReader reader) => BitConverter.Int32BitsToSingle(ReadInt(reader));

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
