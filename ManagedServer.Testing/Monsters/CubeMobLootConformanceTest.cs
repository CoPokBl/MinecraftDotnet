using System.IO.Compression;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Loot;
using ManagedServer.Testing.Terrain;
using Minecraft.Data.Components;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Testing.Monsters;

/// <summary>
/// Replays the <c>S</c> lines of <c>Conformance/entityloot.sh</c>: the slime and magma cube tables
/// rolled by the real <c>LootTable</c> with a real cube of sizes 1, 2, 3, 4 and 8 as the victim, killed
/// by a zombie or a player with looting 0, 1 or 3.
/// <p/>
/// It covers <c>minecraft:type_specific/cube_mob</c> with an exact size and with a lower bound, and
/// everything around it in the two tables. Not covered: a frog's kill, which needs a frog with a
/// variant, and whether a live cube reports its size (<c>CubeMobTest</c> does that half).
/// </summary>
[TestFixture]
public class CubeMobLootConformanceTest {
    private const string Fixture = "Animals/vanilla-entity-loot.txt.gz";

    private static readonly MinecraftRegistry Registry = VanillaRegistry.Data;

    private static DatapackEntityLoot Loot => DatapackEntityLoot.Load(VanillaPack.Source, Registry);

    private sealed class Victim(Identifier type, int? size) : ILootEntity {
        public Identifier Type { get; } = type;
        public bool IsLiving => true;
        public bool IsOnGround => false;
        public bool IsOnFire => false;
        public bool IsCrouching => false;
        public bool IsSprinting => false;
        public bool IsSwimming => false;
        public bool IsInWater => false;
        public bool IsFallFlying => false;
        public bool IsFlying => false;
        public bool IsBaby => false;
        public ItemStack MainHand { get; init; } = ItemStack.Air;
        public ILootEntity? Vehicle => null;
        public bool? Sheared => null;
        public int? CubeMobSize { get; } = size;

        public ItemStack GetItemBySlot(EquipmentSlot slot) => slot == EquipmentSlot.MainHand ? MainHand : ItemStack.Air;
        public object? GetComponent(IDataComponent component) => null;
        public int EnchantmentLevel(Identifier enchantment) => LootEntityView.Level(GetItemBySlot, enchantment, Registry);
    }

    private sealed record Roll(string Line, Identifier Table, long Seed, bool Player, int Looting, int Size, string[] Expected);

    private static readonly Lazy<Roll[]> Rolls = new(() => {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        using FileStream file = File.OpenRead(path);
        using GZipStream unzipped = new(file, CompressionMode.Decompress);
        using StreamReader reader = new(unzipped);

        List<Roll> rolls = [];
        while (reader.ReadLine() is { } line) {
            if (!line.StartsWith("S ")) {
                continue;
            }

            string[] halves = line.Split(" =>");
            string[] head = halves[0].Split(' ');
            rolls.Add(new Roll(line, Identifier.Parse(head[1]), long.Parse(head[2]), head[4] == "1", int.Parse(head[5]),
                int.Parse(head[7]),
                halves[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(stack => !stack.EndsWith("*0")).ToArray()));
        }

        return rolls.ToArray();
    });

    private static string[] Replay(Roll roll, LootTable table, int? size) {
        ItemStack sword = new(Item.DiamondSword);
        if (roll.Looting > 0) {
            sword = sword.With(DataComponent.Enchantments, [(Enchantment.Looting, roll.Looting)]);
        }

        Victim self = new(new Identifier("minecraft", roll.Table.Key["entities/".Length..]), size);
        Victim attacker = new(roll.Player ? EntityType.Player.Identifier : EntityType.Zombie.Identifier, null) {
            MainHand = sword
        };
        Identifier damage = roll.Player ? DamageType.PlayerAttack.Identifier : DamageType.MobAttack.Identifier;

        LootContext context = new(null, Vec3<int>.Zero, new LegacyRandomSource(roll.Seed), Registry) {
            Tool = null,
            HasBreaker = true,
            ThisEntity = self,
            Origin = Vec3<double>.Zero,
            DamageSource = new LootDamageSource(damage,
                tag => Registry.DamageTypes.Tags.Contains(Registry, tag, damage), attacker, attacker, true),
            AttackingEntity = attacker,
            DirectAttackingEntity = attacker,
            LastDamagePlayer = roll.Player ? attacker : null,
            Tables = Loot.Table,
            Smelt = Loot.Smelt
        };

        return table.GetRandomItems(context).Select(stack => $"{stack.Type.Identifier}*{stack.Count}").ToArray();
    }

    [Test]
    public void TestCubeTablesRollWhatVanillaRollsBySize() {
        Roll[] rolls = Rolls.Value;
        Assert.That(rolls, Has.Length.EqualTo(720), "The fixture is missing its cube rolls.");

        List<string> failures = [];
        foreach (Roll roll in rolls) {
            LootTable table = Loot.Table(roll.Table) ?? throw new AssertionException($"{roll.Table} is declined");
            string[] ours = Replay(roll, table, roll.Size);
            if (!ours.SequenceEqual(roll.Expected)) {
                failures.Add($"{roll.Line}\n   ours: {string.Join(' ', ours)}");
            }
        }

        Assert.That(failures, Is.Empty, $"{failures.Count} of {rolls.Length} differ, first:\n" + string.Join('\n', failures.Take(10)));
    }

    /// <summary>
    /// The fixture's rolls are the only evidence the size is read at all: a victim reporting no size has
    /// to come out differently somewhere, or the replay above passes for a predicate that ignores it.
    /// </summary>
    [Test]
    public void TestTheSizeDecidesSomething() {
        int differing = Rolls.Value.Count(roll =>
            !Replay(roll, Loot.Table(roll.Table)!, null).SequenceEqual(roll.Expected));
        Assert.That(differing, Is.GreaterThan(100));
    }

    [Test]
    public void TestALiveCubeReportsItsSize() {
        Slime slime = new();
        slime.SetSize(4, true);
        Assert.That(new LootEntityView(slime, Registry).CubeMobSize, Is.EqualTo(4));
        Assert.That(new LootEntityView(new Spider(), Registry).CubeMobSize, Is.Null);
    }
}
