using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Features.Basic;
using ManagedServer.Features.Impl;
using ManagedServer.Inventories;
using ManagedServer.Items;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Generated;
using Minecraft.Implementations.Server.Connections;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Packets;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Items;

/// <summary>
/// Which uses wear an item and when, the half <see cref="DurabilityConformanceTest"/> cannot see: the
/// features' wiring onto breaks, hits, armour and orbs, and the order a break reaches the client in.
/// </summary>
[TestFixture]
public class DurabilityFeaturesTest {
    private sealed class RecordingConnection : PlayerConnection {
        private readonly List<MinecraftPacket> _sent = [];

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

    private static readonly ItemStack Pickaxe = new(Item.WoodenPickaxe);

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
        _player.GameMode = GameMode.Survival;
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

    private PlayerBreakBlockEvent Break(Vec3<int> pos) {
        PlayerBreakBlockEvent e = new() {
            Player = _player,
            Position = pos,
            Block = _world.GetBlock(pos),
            World = _world
        };
        _world.Events.CallEvent(e);
        return e;
    }

    private int HeldDamage => _player.HeldItem.GetDamageValue();

    /// <summary>The break event is only callable once the feature that calls it is registered.</summary>
    private void AddMining() {
        _server.AddFeature(new BlockBreakingFeature());
        _server.AddFeature(new MiningDurabilityFeature());
    }

    [Test]
    public void BreakingABlockWearsTheToolTheTickAfter() {
        AddMining();
        _player.HeldItem = Pickaxe;
        _world.SetBlock(new Vec3<int>(8, 63, 8), Block.Stone);

        Break(new Vec3<int>(8, 63, 8));
        Assert.That(HeldDamage, Is.Zero, "a later listener can still cancel the break");

        Tick();
        Assert.That(HeldDamage, Is.EqualTo(1));
    }

    [Test]
    public void ABlockWithNoHardnessDoesNotWearATool() {
        AddMining();
        _player.HeldItem = Pickaxe;
        _world.SetBlock(new Vec3<int>(8, 64, 8), Block.Torch);

        Break(new Vec3<int>(8, 64, 8));
        Tick();
        Assert.That(HeldDamage, Is.Zero);
    }

    /// <summary><c>ShearsItem.mineBlock</c> wears on anything but fire, grass included.</summary>
    [Test]
    public void ShearsWearOnGrass() {
        AddMining();
        _player.HeldItem = new ItemStack(Item.Shears);
        _world.SetBlock(new Vec3<int>(8, 64, 8), Block.ShortGrass);

        Break(new Vec3<int>(8, 64, 8));
        Tick();
        Assert.That(HeldDamage, Is.EqualTo(1));
    }

    [Test]
    public void ACancelledOrCreativeBreakDoesNotWearTheTool() {
        AddMining();
        _player.HeldItem = Pickaxe;
        _world.SetBlock(new Vec3<int>(8, 63, 8), Block.Stone);

        Break(new Vec3<int>(8, 63, 8)).Cancelled = true;
        Tick();
        Assert.That(HeldDamage, Is.Zero);

        _player.GameMode = GameMode.Creative;
        Break(new Vec3<int>(8, 63, 8));
        Tick();
        Assert.That(HeldDamage, Is.Zero);
    }

    [Test]
    public void WithoutTheFeatureNothingWears() {
        _server.AddFeature(new BlockBreakingFeature());
        _player.HeldItem = Pickaxe;
        _world.SetBlock(new Vec3<int>(8, 63, 8), Block.Stone);

        Break(new Vec3<int>(8, 63, 8));
        Tick();
        Assert.That(HeldDamage, Is.Zero);
    }

    /// <summary>
    /// A wooden pickaxe lasts fifty nine blocks, and the client is told it broke while the slot still
    /// holds it: its <c>breakItem</c> plays whatever is in the hand when the event arrives.
    /// </summary>
    [Test]
    public void AWoodenPickaxeBreaksOnItsFiftyNinthBlockAndSaysSoFirst() {
        AddMining();
        _player.HeldItem = Pickaxe;
        Vec3<int> stone = new(8, 63, 8);
        _world.SetBlock(stone, Block.Stone);

        for (int i = 1; i < 59; i++) {
            Break(stone);
            Tick();
            Assert.That(HeldDamage, Is.EqualTo(i));
        }

        _connection.Clear();
        Break(stone);
        Tick();

        Assert.That(_player.HeldItem.IsAir(), Is.True);
        List<MinecraftPacket> sent = _connection.Sent;
        int broke = sent.FindIndex(p => p is ClientBoundEntityEventPacket {
            Status: ClientBoundEntityEventPacket.EntityEventType.LivingEntityMainHandBreak
        });
        int emptied = sent.FindIndex(p => p is ClientBoundSetContainerSlotPacket { SlotId: PlayerInventory.HotbarSlot1 } slot
                                          && slot.Data.IsAir());
        Assert.Multiple(() => {
            Assert.That(broke, Is.GreaterThanOrEqualTo(0), "the break was announced");
            Assert.That(emptied, Is.GreaterThan(broke), "the slot emptied after the announcement");
        });
    }

    /// <summary>An unbreakable tool never wears, and a creative player's never does either.</summary>
    [Test]
    public void UnbreakableAndCreativeAreLeftAlone() {
        _player.HeldItem = Pickaxe.With(DataComponent.Unbreakable, new None());
        Assert.That(_player.HurtAndBreak(EquipmentSlot.MainHand, 100), Is.False);
        Assert.That(HeldDamage, Is.Zero);

        _player.HeldItem = Pickaxe;
        _player.GameMode = GameMode.Creative;
        Assert.That(_player.HurtAndBreak(EquipmentSlot.MainHand, 100), Is.False);
        Assert.That(HeldDamage, Is.Zero);
    }

    /// <summary>Wear back to zero is no patch at all, as vanilla's <c>set</c> leaves it.</summary>
    [Test]
    public void RepairedToNewIsTheSameStackAsNew() {
        ItemStack worn = Pickaxe.WithDamageValue(10);
        Assert.That(worn.WithDamageValue(0).CanStackWith(Pickaxe), Is.True);
    }

    private LivingEntity SpawnZombie() {
        LivingEntity zombie = new(EntityType.Zombie) {
            Position = new Vec3<double>(8.5, 64, 10.5)
        };
        zombie.SetWorld(_world);
        return zombie;
    }

    private DamageSource Melee() {
        return new DamageSource(DamageType.PlayerAttack) {
            Attacker = _player,
            Direct = _player,
            Weapon = _player.HeldItem
        };
    }

    [TestCase("minecraft:wooden_sword", 1)]
    [TestCase("minecraft:wooden_pickaxe", 2)]
    [TestCase("minecraft:stick", 0)]
    public void ALandedHitWearsTheWeapon(string item, int expected) {
        _server.AddFeature(new WeaponDurabilityFeature());
        _player.HeldItem = new ItemStack(_server.Registry.Items[(Identifier)item]);
        LivingEntity zombie = SpawnZombie();

        Assert.That(zombie.Damage(Melee(), 1f), Is.True);
        Assert.That(_player.HeldItem.GetOrDefault(DataComponent.Damage, 0), Is.EqualTo(expected));
    }

    /// <summary>
    /// A hit thrown away by the invulnerable window did not land, so it costs the weapon nothing; nor
    /// does an arrow, whose direct entity is not the player.
    /// </summary>
    [Test]
    public void OnlyALandedMeleeHitWears() {
        _server.AddFeature(new WeaponDurabilityFeature());
        _player.HeldItem = new ItemStack(Item.WoodenSword);
        LivingEntity zombie = SpawnZombie();

        zombie.Damage(Melee(), 2f);
        Assert.That(zombie.Damage(Melee(), 1f), Is.False);
        Assert.That(HeldDamage, Is.EqualTo(1));

        LivingEntity other = SpawnZombie();
        other.Damage(new DamageSource(DamageType.PlayerAttack) { Attacker = _player, Direct = zombie }, 1f);
        Assert.That(HeldDamage, Is.EqualTo(1));
    }

    [Test]
    public void ArmourWearsByAQuarterOfTheHitWhenAskedTo() {
        _server.AddFeature(new ArmourFeature { DamageArmour = true });
        _player.Inventory.Chestplate = new ItemStack(Item.IronChestplate);
        _player.Inventory.Boots = new ItemStack(Item.NetheriteBoots);

        _player.Damage(new DamageSource(DamageType.PlayerAttack), 9f);
        Assert.Multiple(() => {
            Assert.That(_player.Inventory.Chestplate.GetDamageValue(), Is.EqualTo(2));
            Assert.That(_player.Inventory.Boots.GetDamageValue(), Is.EqualTo(2));
        });
    }

    /// <summary>
    /// Fall damage bypasses armour, so it never reaches the wear; lava does not, but netherite is
    /// resistant to fire and so is not worn by it.
    /// </summary>
    [Test]
    public void ArmourIsNotWornByWhatItIgnores() {
        _server.AddFeature(new ArmourFeature { DamageArmour = true });
        _player.Inventory.Chestplate = new ItemStack(Item.IronChestplate);
        _player.Inventory.Boots = new ItemStack(Item.NetheriteBoots);

        _player.Damage(new DamageSource(DamageType.Fall), 8f);
        Assert.That(_player.Inventory.Chestplate.GetDamageValue(), Is.Zero);

        Tick(20);
        _player.Damage(new DamageSource(DamageType.Lava), 8f);
        Assert.Multiple(() => {
            Assert.That(_player.Inventory.Chestplate.GetDamageValue(), Is.EqualTo(2));
            Assert.That(_player.Inventory.Boots.GetDamageValue(), Is.Zero);
        });
    }

    [Test]
    public void ArmourDoesNotWearByDefault() {
        _server.AddFeature(new ArmourFeature());
        _player.Inventory.Chestplate = new ItemStack(Item.IronChestplate);

        _player.Damage(new DamageSource(DamageType.PlayerAttack), 9f);
        Assert.That(_player.Inventory.Chestplate.GetDamageValue(), Is.Zero);
    }

    private void Absorb(int value) {
        Entity orb = new(EntityType.ExperienceOrb) { Position = _player.Position };
        _world.Spawn(orb);
        orb.Meta = new ExperienceOrbMeta(value);
        Tick();
    }

    [Test]
    public void MendingSpendsAnOrbOnRepairsFirst() {
        _server.AddFeature(new ExperiencePickupFeature());
        _server.AddFeature(new MendingFeature());
        _player.HeldItem = Pickaxe.WithDamageValue(10)
            .With(DataComponent.Enchantments, [(Enchantment.Mending, 1)]);

        Absorb(3);
        Assert.Multiple(() => {
            Assert.That(HeldDamage, Is.EqualTo(4));
            Assert.That(_player.TotalExperience, Is.Zero);
        });

        Absorb(7);
        Assert.Multiple(() => {
            Assert.That(HeldDamage, Is.Zero);
            Assert.That(_player.TotalExperience, Is.EqualTo(5), "two points mended the last four, five are left");
        });
    }

    [Test]
    public void WithoutMendingTheOrbIsAllExperience() {
        _server.AddFeature(new ExperiencePickupFeature());
        _player.HeldItem = Pickaxe.WithDamageValue(10)
            .With(DataComponent.Enchantments, [(Enchantment.Mending, 1)]);

        Absorb(3);
        Assert.Multiple(() => {
            Assert.That(HeldDamage, Is.EqualTo(10));
            Assert.That(_player.TotalExperience, Is.EqualTo(3));
        });
    }

    /// <summary>
    /// Unbreaking comes out of the enchantment registry's <c>item_damage</c> effect, so a level III tool
    /// takes about a quarter of what an unenchanted one does.
    /// </summary>
    [Test]
    public void UnbreakingSkipsMostWear() {
        _player.HeldItem = new ItemStack(Item.DiamondPickaxe)
            .With(DataComponent.Enchantments, [(Enchantment.Unbreaking, 3)]);
        _world.Random = new LegacyRandomSource(1);

        for (int i = 0; i < 400; i++) {
            _player.HurtAndBreak(EquipmentSlot.MainHand, 1);
        }

        Assert.That(HeldDamage, Is.InRange(70, 130));
    }
}
