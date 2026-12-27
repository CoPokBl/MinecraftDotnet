using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using ManagedServer.Ai.Control;
using ManagedServer.Ai.Goals.Impl;
using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Entities.Types.Projectiles;
using ManagedServer.Events;
using ManagedServer.Features.Undead;
using ManagedServer.Projectiles;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Blocks;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Projectiles;

/// <summary>
/// Replays what vanilla's projectiles, bow and undead arithmetic did, as <c>Conformance/projectiles.sh</c>
/// recorded it, against the port. Every number is compared bit for bit.
/// <p/>
/// What it covers: <c>Projectile.shoot</c> and <c>shootFromRotation</c> with their draws; the bow's power
/// curve; a mob arrow's base damage by difficulty; arrows, tridents and snowballs ticked through open
/// air, a wall, a row of odd collision shapes (fence, slab, cobweb, pane, stairs) and a pool, every tick's
/// position, velocity, rotation and stuck flag, and every hit's damage, crits, piercing three targets, a
/// graze through the entity margin and an arrow turned back by a target that refused the hit; a skeleton's
/// <c>RangedBowAttackGoal</c> at three ranges on normal and hard, its draws, shots, strafing and turning;
/// the sun burn draw over every brightness with and without sky; experience with equipment and babies;
/// and equipment drops over chances and kill types.
/// <p/>
/// What it does not: the client's own simulation of the same entities (this is the server's, which is what
/// the client is corrected to), the movement sync, an owner (every flight is ownerless), weapon
/// enchantments, Flame, potion effects, deflection off a <c>minecraft:deflects_projectiles</c> entity,
/// flowing water, and what a hit does to its target past the damage it is asked for.
/// </summary>
[TestFixture]
public class ProjectileConformanceTest {
    private const string Fixture = "Projectiles/vanilla-projectiles.txt.gz";

    private static List<string[]>? _lines;

    private static List<string[]> Lines {
        get {
            if (_lines != null) {
                return _lines;
            }

            string path = Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
            using FileStream file = File.OpenRead(path);
            using GZipStream unzipped = new(file, CompressionMode.Decompress);
            using StreamReader reader = new(unzipped);
            List<string[]> lines = [];
            while (reader.ReadLine() is { } line) {
                lines.Add(line.Split(' '));
            }

            return _lines = lines;
        }
    }

    private static double D(string hex) => BitConverter.Int64BitsToDouble(long.Parse(hex, NumberStyles.HexNumber));

    private static float F(string hex) => BitConverter.Int32BitsToSingle(int.Parse(hex, NumberStyles.HexNumber));

    private static string Bits(double v) => BitConverter.DoubleToInt64Bits(v).ToString("x");

    private static string Bits(float v) => BitConverter.SingleToInt32Bits(v).ToString("x");

    private static void Same(string expected, double actual, string what) {
        Assert.That(Bits(actual), Is.EqualTo(BitConverter.DoubleToInt64Bits(D(expected)).ToString("x")),
            $"{what}: vanilla {D(expected):R}, port {actual:R}");
    }

    private static void Same(string expected, float actual, string what) {
        Assert.That(Bits(actual), Is.EqualTo(BitConverter.SingleToInt32Bits(F(expected)).ToString("x")),
            $"{what}: vanilla {F(expected):R}, port {actual:R}");
    }

    private static IEnumerable<string[]> Section(string name) => Lines.Where(line => line[0] == name);

    [Test]
    public void ShootDrawsMatchVanilla() {
        int cases = 0;
        foreach (string[] l in Section("shoot")) {
            Arrow arrow = new() { Random = new LegacyRandomSource(long.Parse(l[1])) };
            arrow.Shoot(D(l[2]), D(l[3]), D(l[4]), F(l[5]), F(l[6]));
            string what = $"shoot {string.Join(' ', l[1..7])}";
            Same(l[7], arrow.Velocity.X, what + " x");
            Same(l[8], arrow.Velocity.Y, what + " y");
            Same(l[9], arrow.Velocity.Z, what + " z");
            Same(l[10], arrow.YRot, what + " yRot");
            Same(l[11], arrow.XRot, what + " xRot");
            cases++;
        }

        Assert.That(cases, Is.EqualTo(360));
    }

    [Test]
    public void ShootFromRotationMatchesVanilla() {
        int cases = 0;
        foreach (string[] l in Section("rotation")) {
            Snowball snowball = new() { Random = new LegacyRandomSource(long.Parse(l[1])) };
            snowball.ShootFromRotation(F(l[2]), F(l[3]), F(l[4]), 1.5f, 1.0f,
                new Vec3<double>(D(l[5]), D(l[6]), D(l[7])), l[8] == "1");
            string what = $"rotation {string.Join(' ', l[1..9])}";
            Same(l[9], snowball.Velocity.X, what + " x");
            Same(l[10], snowball.Velocity.Y, what + " y");
            Same(l[11], snowball.Velocity.Z, what + " z");
            Same(l[12], snowball.YRot, what + " yRot");
            Same(l[13], snowball.XRot, what + " xRot");
            cases++;
        }

        Assert.That(cases, Is.EqualTo(126));
    }

    [Test]
    public void BowPowerMatchesVanilla() {
        foreach (string[] l in Section("power")) {
            Same(l[2], ProjectileWeapons.GetPowerForTime(int.Parse(l[1])), $"power {l[1]}");
        }
    }

    [Test]
    public void MobArrowDamageMatchesVanilla() {
        foreach (string[] l in Section("mobdamage")) {
            Arrow arrow = new() { Random = new LegacyRandomSource(long.Parse(l[2])) };
            arrow.SetBaseDamageFromMob(F(l[3]), (Difficulty)int.Parse(l[1]));
            Same(l[4], arrow.BaseDamage, $"mobdamage {l[1]} {l[2]} {F(l[3])}");
        }
    }

    #region worlds

    private ManagedMinecraftServer _server = null!;

    [SetUp]
    public void Setup() {
        _server = new ManagedMinecraftServer();
        _server.LogAction = _ => { };
    }

    [TearDown]
    public void TearDown() {
        _server.Stop();
    }

    /// <summary>The harness's scenes, in game y; the provider is handed protocol y, 64 above.</summary>
    private sealed class SceneProvider(string scene) : PerBlockTerrainProvider {
        public override uint GetBlock(int x, int protocolY, int z) {
            int y = protocolY - 64;
            if (scene == "none") {
                return Block.Air.StateId;
            }

            if (scene == "pool" && x is >= 6 and <= 20 && z is >= -4 and <= 4) {
                return y is >= 60 and <= 63 ? Block.Water.StateId : y == 59 ? Block.Stone.StateId : Block.Air.StateId;
            }

            if (y == 63 && x is >= -4 and <= 40 && z is >= -16 and <= 16) {
                return Block.Stone.StateId;
            }

            if (scene == "wall" && x == 14 && y is >= 64 and <= 70 && z is >= -4 and <= 4) {
                return Block.Stone.StateId;
            }

            if (scene == "shapes" && y == 64 && z is >= -4 and <= 4) {
                return x switch {
                    8 => Block.OakFence.StateId,
                    11 => Block.StoneSlab.StateId,
                    13 => Block.Cobweb.StateId,
                    15 => Block.GlassPane.StateId,
                    18 => Block.OakStairs.StateId,
                    _ => Block.Air.StateId
                };
            }

            return Block.Air.StateId;
        }
    }

    private World MakeWorld(string scene, Difficulty difficulty) {
        World world = _server.CreateWorld(new SceneProvider(scene), "minecraft:overworld", new FullBrightLightingProvider());
        world.Difficulty = difficulty;
        for (int x = -1; x <= 2; x++) {
            for (int z = -2; z <= 1; z++) {
                world.LoadChunk(new Vec2<int>(x, z)).Wait();
            }
        }

        return world;
    }

    private void AdvanceServerTick() {
        typeof(ManagedMinecraftServer).GetProperty(nameof(ManagedMinecraftServer.CurrentTick))!
            .SetValue(_server, _server.CurrentTick + 1);
    }

    #endregion

    [Test]
    public void FlightsMatchVanilla() {
        int flights = 0;
        int index = 0;
        List<string[]> lines = Lines;
        while (index < lines.Count) {
            if (lines[index][0] != "flight") {
                index++;
                continue;
            }

            string[] header = lines[index++];
            string kind = header[1];
            World world = MakeWorld(header[2], Difficulty.Normal);
            int targetCount = int.Parse(header[14]);

            List<LivingEntity> targets = [];
            Dictionary<LivingEntity, bool> accept = [];
            for (int i = 0; i < targetCount; i++) {
                string[] t = lines[index++];
                LivingEntity target = new(EntityType.ArmorStand) {
                    Position = new Vec3<double>(D(t[1]), D(t[2]), D(t[3]))
                };
                target.SetWorld(world);
                targets.Add(target);
                accept[target] = t[4] == "1";
            }

            List<(int Tick, int Target, float Amount)> hurts = [];
            int tick = 0;
            world.Events.AddListener<EntityDamageEvent>(e => {
                int which = targets.IndexOf(e.LivingEntity);
                hurts.Add((tick, which, e.Amount));
                e.Cancelled = !accept[e.LivingEntity];
            });

            Projectile projectile = kind switch {
                "arrow" => new Arrow(),
                "trident" => new ThrownTrident(),
                _ => new Snowball()
            };
            projectile.Random = new LegacyRandomSource(long.Parse(header[3]));
            projectile.Position = new Vec3<double>(D(header[4]), D(header[5]), D(header[6]));
            projectile.Shoot(D(header[7]), D(header[8]), D(header[9]), F(header[10]), F(header[11]));
            if (projectile is AbstractArrow arrow) {
                arrow.CritArrow = header[12] == "1";
                arrow.PierceLevel = sbyte.Parse(header[13]);
            }

            projectile.SetWorld(world);
            WorldProjectileLevel level = new(world);
            string name = string.Join(' ', header[1..4]);

            List<(int Tick, int Target, float Amount)> expectedHurts = [];
            while (lines[index][0] != "end") {
                string[] l = lines[index++];
                if (l[0] == "hurt") {
                    expectedHurts.Add((int.Parse(l[1]), int.Parse(l[2]), F(l[3])));
                    continue;
                }

                tick = int.Parse(l[1]);
                projectile.RunTick(level);
                string what = $"{name} tick {tick}";
                Same(l[2], projectile.Position.X, what + " x");
                Same(l[3], projectile.Position.Y, what + " y");
                Same(l[4], projectile.Position.Z, what + " z");
                Same(l[5], projectile.Velocity.X, what + " vx");
                Same(l[6], projectile.Velocity.Y, what + " vy");
                Same(l[7], projectile.Velocity.Z, what + " vz");
                Same(l[8], projectile.YRot, what + " yRot");
                Same(l[9], projectile.XRot, what + " xRot");
                Assert.That(projectile is AbstractArrow { InGround: true } ? "1" : "0", Is.EqualTo(l[10]), what + " in ground");
                Assert.That(projectile.IsRemoved ? "1" : "0", Is.EqualTo(l[11]), what + " removed");
            }

            index++;
            Assert.That(hurts, Is.EqualTo(expectedHurts), $"{name} hurts");
            flights++;
        }

        Assert.That(flights, Is.EqualTo(20));
    }

    [Test]
    public void RangedBowAttackGoalMatchesVanilla() {
        FieldInfo forwards = typeof(MoveControl).GetField("_strafeForwards", BindingFlags.NonPublic | BindingFlags.Instance)!;
        FieldInfo right = typeof(MoveControl).GetField("_strafeRight", BindingFlags.NonPublic | BindingFlags.Instance)!;

        int scenarios = 0;
        int index = 0;
        List<string[]> lines = Lines;
        while (index < lines.Count) {
            if (lines[index][0] != "bowgoal") {
                index++;
                continue;
            }

            string[] header = lines[index++];
            World world = MakeWorld("none", (Difficulty)int.Parse(header[1]));
            double distance = D(header[2]);

            Skeleton skeleton = new() { Random = new LegacyRandomSource(long.Parse(header[3])) };
            skeleton.Position = new Vec3<double>(0.5, 70, 0.5);
            skeleton.SetEquipmentItem(EquipmentSlot.MainHand, new ItemStack(Item.Bow));
            skeleton.SetWorld(world);

            LivingEntity target = new(EntityType.ArmorStand) { Position = new Vec3<double>(0.5 + distance, 70, 0.5) };
            target.SetWorld(world);
            skeleton.Target = target;

            RangedBowAttackGoal goal = new(skeleton, skeleton, 1.0, 20, 15.0f);
            skeleton.SetWeaponGoals(goal, new MeleeAttackGoal(skeleton, 1.2, false));
            goal.Start();

            int arrowsBefore = Arrows(world);
            List<int> fired = [], expectedFired = [];
            string name = string.Join(' ', header);
            while (lines[index][0] != "end") {
                string[] l = lines[index++];
                if (l[0] == "fired") {
                    expectedFired.Add(int.Parse(l[1]));
                    continue;
                }

                int tick = int.Parse(l[1]);
                AdvanceServerTick();
                skeleton.TickCount++;
                skeleton.Sensing.Tick();
                goal.Tick();
                int arrows = Arrows(world);
                for (; arrowsBefore < arrows; arrowsBefore++) {
                    fired.Add(tick);
                }

                string what = $"{name} tick {tick}";
                Assert.That(skeleton.IsUsingItem ? "1" : "0", Is.EqualTo(l[2]), what + " using");
                Assert.That(skeleton.TicksUsingItem.ToString(), Is.EqualTo(l[3]), what + " ticks using");
                Same(l[4], (float)forwards.GetValue(skeleton.MoveControl)!, what + " strafe forwards");
                Same(l[5], (float)right.GetValue(skeleton.MoveControl)!, what + " strafe right");
                Same(l[6], skeleton.Yaw.DegreesF, what + " yRot");
                Same(l[7], skeleton.Pitch.DegreesF, what + " xRot");
            }

            index++;
            Assert.That(fired, Is.EqualTo(expectedFired), name + " fired");
            scenarios++;
        }

        Assert.That(scenarios, Is.EqualTo(18));
    }

    private static int Arrows(World world) => world.Entities.GetEntities().Count(e => e is Arrow);

    [Test]
    public void SunBurnDecisionsMatchVanilla() {
        foreach (string[] l in Section("sunburn")) {
            float br = Monster.LevelLightLevelDependentMagicValue(int.Parse(l[1]), 0.0f);
            Same(l[4], br, $"sunburn {l[1]} magic value");
            LegacyRandomSource random = new(long.Parse(l[3]));
            bool sky = l[2] == "1";
            string decisions = new(Enumerable.Range(0, 40)
                .Select(_ => SunBurnFeature.SunBurnDecision(br, random, false, () => sky) ? '1' : '0').ToArray());
            Assert.That(decisions, Is.EqualTo(l[5]), $"sunburn {string.Join(' ', l[1..4])}");
        }
    }

    [Test]
    public void ExperienceWithEquipmentMatchesVanilla() {
        EquipmentSlot[] slots = [EquipmentSlot.MainHand, EquipmentSlot.OffHand, EquipmentSlot.Helmet, EquipmentSlot.Boots];
        foreach (string[] l in Section("xp")) {
            int mask = int.Parse(l[1]);
            Zombie zombie = new() { Random = new LegacyRandomSource(long.Parse(l[4])) };
            zombie.IsBaby = l[3] == "1";
            for (int i = 0; i < slots.Length; i++) {
                if ((mask & 1 << i) != 0) {
                    zombie.SetEquipmentItem(slots[i], new ItemStack(Item.IronSword));
                    zombie.SetDropChance(slots[i], F(l[2]));
                }
            }

            Assert.That(zombie.BaseExperienceReward().ToString(), Is.EqualTo(l[5]), $"xp {string.Join(' ', l[1..5])}");
        }
    }

    [Test]
    public void EquipmentDropsMatchVanilla() {
        World world = MakeWorld("floor", Difficulty.Normal);
        foreach (string[] l in Section("drops")) {
            Skeleton skeleton = new() { Random = new LegacyRandomSource(long.Parse(l[3])) };
            skeleton.Position = new Vec3<double>(0.5, 64, 0.5);
            skeleton.SetEquipmentItem(EquipmentSlot.MainHand, new ItemStack(Item.Bow));
            skeleton.SetEquipmentItem(EquipmentSlot.Helmet, new ItemStack(Item.IronHelmet));
            skeleton.SetDropChance(EquipmentSlot.MainHand, F(l[1]));
            skeleton.SetDropChance(EquipmentSlot.Helmet, F(l[1]));

            HashSet<Entity> before = [..world.Entities.GetEntities()];
            skeleton.DropCustomDeathLoot(world, new DamageSource(DamageType.Generic), l[2] == "1");
            string[] dropped = world.Entities.GetEntities().Where(e => !before.Contains(e)).OfType<ItemEntity>()
                .OrderBy(item => item.NetId)
                .Select(item => $"{item.Item!.Type.Identifier}:{item.Item.GetDamageValue()}").ToArray();
            Assert.That(dropped, Is.EqualTo(l[4..]), $"drops {string.Join(' ', l[1..4])}");
        }
    }
}
