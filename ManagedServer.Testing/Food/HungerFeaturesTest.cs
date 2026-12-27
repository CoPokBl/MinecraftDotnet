using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Impl;
using ManagedServer.Food;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.GameTests;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Connections;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Packets;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Packets.Play.ServerBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Food;

/// <summary>
/// The features around <see cref="FoodData"/>: what charges exhaustion and how much, what ticks it, and
/// what the client is told. <c>FoodDataConformanceTest</c> pins the arithmetic itself against the jar.
/// </summary>
[TestFixture]
public class HungerFeaturesTest {
    private sealed class RecordingConnection : PlayerConnection {
        private readonly List<MinecraftPacket> _sent = [];

        /// <summary>A copy, since the world streams chunks to the player from another thread.</summary>
        public List<MinecraftPacket> Sent {
            get {
                lock (_sent) {
                    return _sent.ToList();
                }
            }
        }

        public void Clear() {
            lock (_sent) {
                _sent.Clear();
            }
        }

        protected override void SendPacketInternal(MinecraftPacket packet) {
            lock (_sent) {
                _sent.Add(packet);
            }
        }
        public override void InitialiseEncryption() { }
        public override Task HandlePackets() => Task.CompletedTask;
        public override void Disconnect() { }
    }

    private ManagedMinecraftServer _server = null!;
    private World _world = null!;
    private Player _player = null!;
    private RecordingConnection _connection = null!;

    [SetUp]
    public void Setup() {
        _server = new ManagedMinecraftServer();
        _server.LogAction = _ => { };
        _world = _server.CreateWorld(new VoidProvider(), "minecraft:overworld", new FullBrightLightingProvider());
        _world.LoadChunk(new Vec2<int>(0, 0)).Wait();

        _connection = new RecordingConnection();
        _player = new Player(_server, _connection, "tester") {
            Position = new Vec3<double>(8.5, 64, 8.5),
            OnGround = true
        };
        _player.SetWorld(_world);
        _connection.Clear();
    }

    [TearDown]
    public void TearDown() {
        _server.Stop();
    }

    private void Tick(int count = 1) {
        for (int i = 0; i < count; i++) {
            typeof(ManagedMinecraftServer)
                .GetProperty(nameof(ManagedMinecraftServer.CurrentTick))!
                .SetValue(_server, _server.CurrentTick + 1);

            _server.Events.CallEvent(new ServerTickEvent {
                Delta = TimeSpan.FromMilliseconds(50),
                TargetDelta = TimeSpan.FromMilliseconds(50),
                Server = _server
            });
        }
    }

    private void MoveTo(Vec3<double> to, bool onGround) {
        _player.HandlePacket(new ServerBoundSetPlayerPositionPacket {
            Position = to,
            Flags = onGround ? MovePlayerFlags.OnGround : MovePlayerFlags.None
        });
    }

    private void Sprint(bool sprinting) {
        _player.HandlePacket(new ServerBoundPlayerCommandPacket {
            EntityId = _player.NetId,
            PlayAction = sprinting ? PlayerAction.StartSprinting : PlayerAction.StopSprinting,
            JumpBoost = 0
        });
    }

    /// <summary>Walks east along the ground in quarter block steps, the size of a sprinting tick.</summary>
    private void WalkEast(int steps) {
        for (int i = 0; i < steps; i++) {
            MoveTo(_player.Position + new Vec3<double>(0.25, 0, 0), true);
        }
    }

    [Test]
    public void ABareServerDoesNotGetHungry() {
        Sprint(true);
        WalkEast(400);
        _player.Health = 10;
        Tick(400);

        Assert.That(_player.FoodData.FoodLevel, Is.EqualTo(20));
        Assert.That(_player.FoodData.SaturationLevel, Is.EqualTo(5.0f));
        Assert.That(_player.FoodData.ExhaustionLevel, Is.Zero);
        Assert.That(_player.Health, Is.EqualTo(10.0f));
    }

    [Test]
    public void SprintingCostsATenthPerMetreAndWalkingNothing() {
        _server.AddFeature(new PlayerSprintFeature());
        _server.AddFeature(new MovementExhaustionFeature());

        WalkEast(40);
        Assert.That(_player.FoodData.ExhaustionLevel, Is.Zero, "walking is free");

        Sprint(true);
        Assert.That(_player.Sprinting, Is.True);
        WalkEast(40);

        float expected = 0.0f;
        for (int i = 0; i < 40; i++) {
            expected = Math.Min(expected + 0.1f * 25 * 0.01f, 40.0f);
        }

        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(expected));
    }

    [Test]
    public void MovingWithEyesUnderWaterCountsRisingToo() {
        _server.AddFeature(new MovementExhaustionFeature());
        for (int x = 4; x < 14; x++) {
            for (int y = 64; y < 68; y++) {
                for (int z = 6; z < 11; z++) {
                    _world.SetBlock(new Vec3<int>(x, y, z), Block.Water);
                }
            }
        }

        // The state a move is judged by is the one the last tick left.
        Tick();
        MoveTo(_player.Position + new Vec3<double>(0.3, 0.4, 0), false);

        int distance = Mth.JavaRound((float)Math.Sqrt(0.3 * 0.3 + 0.4 * 0.4) * 100.0f);
        Assert.That(distance, Is.EqualTo(50));
        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(0.01f * distance * 0.01f));
    }

    [Test]
    public void SprintingOnALadderCostsNothing() {
        _server.AddFeature(new PlayerSprintFeature());
        _server.AddFeature(new MovementExhaustionFeature());
        _world.SetBlock(new Vec3<int>(8, 64, 8), Block.Ladder);
        _world.SetBlock(new Vec3<int>(9, 64, 8), Block.Ladder);

        Sprint(true);
        WalkEast(2);
        Assert.That(_player.FoodData.ExhaustionLevel, Is.Zero);

        WalkEast(4);
        Assert.That(_player.FoodData.ExhaustionLevel, Is.GreaterThan(0.0f), "off the ladder it costs again");
    }

    [Test]
    public void ACreativePlayerIsSpared() {
        _server.AddFeature(new PlayerSprintFeature());
        _server.AddFeature(new MovementExhaustionFeature());
        _player.GameMode = GameMode.Creative;

        Sprint(true);
        WalkEast(40);

        Assert.That(_player.FoodData.ExhaustionLevel, Is.Zero);
    }

    [Test]
    public void ASprintJumpCostsFourTimesAJump() {
        _server.AddFeature(new PlayerSprintFeature());
        _server.AddFeature(new JumpExhaustionFeature());

        MoveTo(_player.Position + new Vec3<double>(0, 0.42, 0), false);
        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(0.05f));

        // Still in the air: rising further is not another jump.
        MoveTo(_player.Position + new Vec3<double>(0, 0.33, 0), false);
        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(0.05f));

        MoveTo(_player.Position - new Vec3<double>(0, 0.75, 0), true);
        Sprint(true);
        MoveTo(_player.Position + new Vec3<double>(0, 0.42, 0), false);
        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(0.05f + 0.2f));
    }

    [Test]
    public void BreakingABlockCostsOnlyWhenItCouldBeHarvested() {
        _server.AddFeature(new BlockBreakingFeature());
        _server.AddFeature(new MiningExhaustionFeature());
        Vec3<int> dirt = new(8, 63, 8);
        Vec3<int> stone = new(9, 63, 8);
        _world.SetBlock(dirt, Block.Dirt);
        _world.SetBlock(stone, Block.Stone);

        Break(stone);
        Tick();
        Assert.That(_player.FoodData.ExhaustionLevel, Is.Zero, "stone by hand drops nothing, so costs nothing");

        Break(dirt);
        Tick();
        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(0.005f));
    }

    private void Break(Vec3<int> pos) {
        _world.Events.CallEvent(new PlayerBreakBlockEvent {
            Player = _player,
            Position = pos,
            Block = _world.GetBlock(pos),
            World = _world
        });
    }

    [Test]
    public void LandingAMeleeHitCostsTheAttacker() {
        _server.AddFeature(new AttackExhaustionFeature());
        LivingEntity zombie = new(EntityType.Zombie) {
            Position = new Vec3<double>(10.5, 64, 8.5)
        };
        zombie.SetWorld(_world);

        zombie.Damage(new DamageSource(DamageType.PlayerAttack) { Attacker = _player, Direct = _player }, 1);
        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(0.1f));

        // Inside the invulnerable window and no harder, so it does not land and costs nothing.
        zombie.Damage(new DamageSource(DamageType.PlayerAttack) { Attacker = _player, Direct = _player }, 1);
        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(0.1f));
    }

    [Test]
    public void BeingHurtCostsTheDamageTypesExhaustion() {
        _server.AddFeature(new DamageExhaustionFeature());

        _player.Damage(new DamageSource(DamageType.MobAttack), 2);
        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(DamageType.MobAttack.Exhaustion));
        Assert.That(DamageType.MobAttack.Exhaustion, Is.EqualTo(0.1f));
    }

    [Test]
    public void TheHungerEffectCostsEveryTickOfItsDuration() {
        _server.AddFeature(new EffectsFeature());
        _server.AddFeature(new HungerEffectFeature());
        _player.Effects.Add(PotionEffectType.Hunger, 1, 10);

        Tick(20);

        float expected = 0.0f;
        for (int i = 0; i < 10; i++) {
            expected += 0.005f * 2;
        }

        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(expected));
    }

    [Test]
    public void TheSaturationEffectFeedsEveryTick() {
        _server.AddFeature(new EffectsFeature());
        _server.AddFeature(new SaturationEffectFeature());
        _player.FoodData.FoodLevel = 10;
        _player.FoodData.SaturationLevel = 0;
        _player.Effects.Add(PotionEffectType.Saturation, 0, 2);

        Tick(5);

        Assert.That(_player.FoodData.FoodLevel, Is.EqualTo(12));
        Assert.That(_player.FoodData.SaturationLevel, Is.EqualTo(4.0f));
    }

    [Test]
    public void EatingBreadRestoresItsFoodAndSaturation() {
        _server.AddFeature(new ConsumablesFeature());
        _server.AddFeature(new EatingFeature());
        _player.FoodData.FoodLevel = 10;
        _player.FoodData.SaturationLevel = 1;

        _world.Events.CallEvent(new PlayerConsumeItemEvent {
            Player = _player,
            World = _world,
            Item = new ItemStack(Item.Bread),
            ConsumedAmount = 1
        });

        Assert.That(_player.FoodData.FoodLevel, Is.EqualTo(15));
        Assert.That(_player.FoodData.SaturationLevel, Is.EqualTo(1.0f + 6.0f));
        Assert.That(_connection.Sent.OfType<ClientBoundSoundEffectPacket>().Count(), Is.EqualTo(2),
            "the eating sound and the burp");
    }

    [Test]
    public void APotionIsNotAMeal() {
        _server.AddFeature(new ConsumablesFeature());
        _server.AddFeature(new EatingFeature());
        _player.FoodData.FoodLevel = 10;

        _world.Events.CallEvent(new PlayerConsumeItemEvent {
            Player = _player,
            World = _world,
            Item = new ItemStack(Item.Potion),
            ConsumedAmount = 1
        });

        Assert.That(_player.FoodData.FoodLevel, Is.EqualTo(10));
    }

    [Test]
    public void AFullBarHealsHalfAHeartEveryTenTicks() {
        _server.AddFeature(new HungerFeature());
        _player.Health = 10;

        Tick(9);
        Assert.That(_player.Health, Is.EqualTo(10.0f));
        Tick();
        Assert.That(_player.Health, Is.EqualTo(10.0f + 5.0f / 6.0f));
        Assert.That(_player.FoodData.ExhaustionLevel, Is.EqualTo(5.0f));
    }

    [Test]
    public void RegenerationOffDoesNotHeal() {
        _server.AddFeature(new HungerFeature(naturalRegeneration: false));
        _player.Health = 10;

        Tick(200);

        Assert.That(_player.Health, Is.EqualTo(10.0f));
    }

    [Test]
    public void StarvingHurtsThroughTheDamagePathOnHard() {
        _server.AddFeature(new HungerFeature(Difficulty.Hard));
        _player.FoodData.FoodLevel = 0;
        _player.FoodData.SaturationLevel = 0;

        Tick(79);
        Assert.That(_player.Health, Is.EqualTo(20.0f));
        Tick();
        Assert.That(_player.Health, Is.EqualTo(19.0f));
        Assert.That(_connection.Sent.OfType<ClientBoundDamageEventPacket>().Single().SourceType.Identifier,
            Is.EqualTo(DamageType.Starve.Identifier));
    }

    [Test]
    public void EasyStopsStarvingAtTenHealth() {
        _server.AddFeature(new HungerFeature(Difficulty.Easy));
        _player.FoodData.FoodLevel = 0;
        _player.FoodData.SaturationLevel = 0;
        _player.Health = 10.5f;

        Tick(80 * 5);
        Assert.That(_player.Health, Is.EqualTo(9.5f));
    }

    [Test]
    public void PeacefulRefillsTheBar() {
        _server.AddFeature(new HungerFeature(Difficulty.Peaceful));
        _player.FoodData.FoodLevel = 10;
        _player.FoodData.SaturationLevel = 0;
        _player.Health = 10;

        Tick(100);

        Assert.That(_player.FoodData.FoodLevel, Is.EqualTo(20));
        Assert.That(_player.Health, Is.GreaterThan(10.0f));
    }

    /// <summary>
    /// <c>ServerPlayer.doTick</c> only tells the client when the food level moves or the saturation
    /// reaches or leaves zero.
    /// </summary>
    [Test]
    public void TheClientIsToldWhenTheFoodLevelMovesOrSaturationEmpties() {
        _server.AddFeature(new HungerFeature());
        _player.FoodData.SaturationLevel = 2;

        _player.FoodData.AddExhaustion(4.5f);
        Tick();
        Assert.That(_player.FoodData.SaturationLevel, Is.EqualTo(1.0f));
        Assert.That(_connection.Sent.OfType<ClientBoundSetHealthPacket>(), Is.Empty,
            "saturation moving between two non zero values is not sent");

        _player.FoodData.AddExhaustion(4.5f);
        Tick();
        ClientBoundSetHealthPacket emptied = _connection.Sent.OfType<ClientBoundSetHealthPacket>().Single();
        Assert.That(emptied.Saturation, Is.Zero);
        Assert.That(emptied.Food, Is.EqualTo(20));

        _connection.Clear();
        _player.FoodData.AddExhaustion(4.5f);
        Tick();
        Assert.That(_connection.Sent.OfType<ClientBoundSetHealthPacket>().Single().Food, Is.EqualTo(19));
    }

    [Test]
    public void RespawningResetsTheBar() {
        _server.AddFeature(new RespawnFeature());
        _player.FoodData.FoodLevel = 3;
        _player.FoodData.SaturationLevel = 0;
        _player.FoodData.ExhaustionLevel = 2;
        _player.Health = 0;

        _player.HandlePacket(new ServerBoundClientStatusPacket {
            Action = ServerBoundClientStatusPacket.StatusAction.Respawn
        });

        Assert.That(_player.FoodData.FoodLevel, Is.EqualTo(20));
        Assert.That(_player.FoodData.SaturationLevel, Is.EqualTo(5.0f));
        Assert.That(_player.FoodData.ExhaustionLevel, Is.Zero);
    }

    [Test]
    public void ACreativePlayerCanEatWhenFull() {
        Assert.That(_player.CanEat(false), Is.False);
        _player.GameMode = GameMode.Creative;
        Assert.That(_player.CanEat(false), Is.True);
    }
}
