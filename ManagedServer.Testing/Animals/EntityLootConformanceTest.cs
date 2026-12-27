using System.IO.Compression;
using ManagedServer.Entities.Types.Animals;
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

namespace ManagedServer.Testing.Animals;

/// <summary>
/// Replays <c>Conformance/entityloot.sh</c>: every vanilla entity loot table rolled by the real
/// <c>LootTable</c> over a grid of deaths, against the same rolls through <see cref="DatapackEntityLoot"/>.
/// <p/>
/// It covers the parse, every condition and function the tables use and the order they draw in. It does
/// not cover whether a real entity reports the state a table reads (the deaths here are test doubles on
/// both sides), nor the random a real death rolls from.
/// </summary>
[TestFixture]
public class EntityLootConformanceTest {
    private const string Fixture = "Animals/vanilla-entity-loot.txt.gz";

    private static readonly MinecraftRegistry Registry = VanillaRegistry.Data;

    /// <summary>
    /// The tables this build declines, each over entity state with no port here: a raid captain. A table
    /// leaving or joining this list is a change worth seeing.
    /// </summary>
    private static readonly string[] Declined = [
        "minecraft:entities/pillager"
    ];

    private static DatapackEntityLoot Loot => DatapackEntityLoot.Load(VanillaPack.Source, Registry);

    private sealed class Double(Identifier type) : ILootEntity {
        public Identifier Type { get; } = type;
        public bool IsLiving => true;
        public bool IsOnGround => false;
        public bool IsOnFire { get; init; }
        public bool IsCrouching => false;
        public bool IsSprinting => false;
        public bool IsSwimming => false;
        public bool IsInWater => false;
        public bool IsFallFlying => false;
        public bool IsFlying => false;
        public bool IsBaby => false;
        public ItemStack MainHand { get; init; } = ItemStack.Air;
        public ILootEntity? Vehicle => null;
        public DyeColor? Colour { get; init; }
        public bool? Sheared { get; init; }

        public ItemStack GetItemBySlot(EquipmentSlot slot) => slot == EquipmentSlot.MainHand ? MainHand : ItemStack.Air;

        public object? GetComponent(IDataComponent component) {
            return component.Equals(DataComponent.SheepColor) ? Colour : null;
        }

        public int EnchantmentLevel(Identifier enchantment) {
            return LootEntityView.Level(GetItemBySlot, enchantment, Registry);
        }
    }

    private sealed record Roll(string Line, Identifier Table, long Seed, bool OnFire, bool Player, int Looting,
        bool FireAspect, DyeColor? Colour, bool Sheared, string[] Expected);

    private static readonly Lazy<(Roll[] Rolls, Dictionary<string, string[]> Food)> Parsed = new(Read);

    private static (Roll[], Dictionary<string, string[]>) Read() {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        using FileStream file = File.OpenRead(path);
        using GZipStream unzipped = new(file, CompressionMode.Decompress);
        using StreamReader reader = new(unzipped);

        List<Roll> rolls = [];
        Dictionary<string, string[]> food = [];

        while (reader.ReadLine() is { } line) {
            string[] halves = line.Split(" =>");
            string[] head = halves[0].Split(' ');
            string[] tail = halves[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (head[0] == "F") {
                food[head[1]] = tail;
                continue;
            }

            // Cube mob rolls by size, which CubeMobLootConformanceTest replays.
            if (head[0] == "S") {
                continue;
            }

            rolls.Add(new Roll(line, Identifier.Parse(head[1]), long.Parse(head[2]), head[3] == "1", head[4] == "1",
                int.Parse(head[5]), head[6] == "1", head[7] == "-" ? null : ColourOf(head[7]), head[8] == "1",
                // createStackSplitter passes an emptied stack through; spawnAtLocation is what drops it.
                tail.Where(stack => !stack.EndsWith("*0")).ToArray()));
        }

        return (rolls.ToArray(), food);
    }

    private static DyeColor ColourOf(string name) {
        return Enum.GetValues<DyeColor>().First(colour =>
            System.Text.Json.JsonNamingPolicy.SnakeCaseLower.ConvertName(colour.ToString()) == name);
    }

    private static string[] Replay(Roll roll, LootTable table) {
        ItemStack sword = new(Item.DiamondSword);
        List<(Minecraft.Data.Enchantments.IEnchantment, int)> enchantments = [];
        if (roll.Looting > 0) {
            enchantments.Add((Enchantment.Looting, roll.Looting));
        }

        if (roll.FireAspect) {
            enchantments.Add((Enchantment.FireAspect, 2));
        }

        if (enchantments.Count > 0) {
            sword = sword.With(DataComponent.Enchantments, enchantments.ToArray());
        }

        Double self = new(new Identifier("minecraft", roll.Table.Key["entities/".Length..])) {
            IsOnFire = roll.OnFire,
            Colour = roll.Colour,
            Sheared = roll.Colour == null ? null : roll.Sheared
        };
        Double attacker = new(roll.Player ? EntityType.Player.Identifier : EntityType.Zombie.Identifier) {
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
    public void TestEveryReadableTableRollsWhatVanillaRolls() {
        Roll[] rolls = Parsed.Value.Rolls;
        Assert.That(rolls, Has.Length.GreaterThan(20000), "The fixture is missing most of its rolls.");

        List<string> failures = [];
        int replayed = 0;

        foreach (Roll roll in rolls) {
            if (Loot.Table(roll.Table) is not { } table) {
                continue;
            }

            replayed++;
            string[] ours = Replay(roll, table);
            if (!ours.SequenceEqual(roll.Expected)) {
                failures.Add($"{roll.Line}\n   ours: {string.Join(' ', ours)}");
            }
        }

        Assert.That(replayed, Is.GreaterThan(20000));
        Assert.That(failures, Is.Empty, $"{failures.Count} of {replayed} differ, first:\n"
                                        + string.Join('\n', failures.Take(10)));
    }

    [Test]
    public void TestOnlyTheTablesOverUnportedEntityStateAreDeclined() {
        string[] fixtureTables = Parsed.Value.Rolls.Select(roll => roll.Table.ToString()).Distinct().ToArray();
        string[] missing = fixtureTables.Where(id => Loot.Table(Identifier.Parse(id)) == null).Order().ToArray();

        Assert.That(missing, Is.EqualTo(Declined));
        Assert.That(Loot.Declined.Keys.Select(id => id.ToString()).Where(id => id.StartsWith("minecraft:entities/")).Order(),
            Is.EqualTo(Declined));
    }

    /// <summary>
    /// <c>isFood</c> is a tag read on every animal, so this pins both the tag each animal names and that
    /// the registry's copy of it holds what vanilla's does.
    /// </summary>
    [TestCase("minecraft:cow")]
    [TestCase("minecraft:pig")]
    [TestCase("minecraft:sheep")]
    [TestCase("minecraft:chicken")]
    public void TestAnimalFoodIsVanillas(string animal) {
        Identifier tag = animal switch {
            "minecraft:cow" => AnimalTags.CowFood,
            "minecraft:pig" => AnimalTags.PigFood,
            "minecraft:sheep" => AnimalTags.SheepFood,
            _ => AnimalTags.ChickenFood
        };

        string[] ours = Registry.Items.All
            .Where(item => Registry.Items.Tags.Contains(Registry, tag, item.Identifier))
            .Select(item => item.Identifier.ToString())
            .Order()
            .ToArray();

        Assert.That(ours, Is.EqualTo(Parsed.Value.Food[animal].Order().ToArray()));
    }
}
