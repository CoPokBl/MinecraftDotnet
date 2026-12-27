using System.IO.Compression;
using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Features.Impl;
using ManagedServer.Items;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Lighting;
using Minecraft.Data.Blocks;
using Minecraft.Data.DamageType;
using Minecraft.Data.Enchantments;
using Minecraft.Data.Generated;
using Minecraft.Data.Recipes;
using Minecraft.Implementations.Server.Connections;
using Minecraft.Implementations.Server.Terrain.Providers;
using Minecraft.Packets;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Vec;
using Minecraft.Data.Components.Types;

namespace ManagedServer.Testing.Items;

/// <summary>
/// Replays what vanilla's durability code decided over a corpus, written by
/// <c>Conformance/durability.sh</c>: <c>hurtAndBreak</c>, <c>hurtWithoutBreaking</c>, Unbreaking's
/// draws, <c>mineBlock</c> per tool and block, a weapon's wear per hit, armour's wear per damage type,
/// Mending's <c>repairPlayerItems</c> and the repair recipe. Random draws are pinned by the value the
/// source gives next, so a port that drew once too often fails even where the answer agreed.
/// </summary>
[TestFixture]
public class DurabilityConformanceTest {
    private const string Fixture = "Items/vanilla-durability.txt.gz";

    private sealed class SilentConnection : PlayerConnection {
        protected override void SendPacketInternal(MinecraftPacket packet) { }
        public override void InitialiseEncryption() { }
        public override Task HandlePackets() => Task.CompletedTask;
        public override void Disconnect() { }
    }

    private ManagedMinecraftServer _server = null!;
    private World _world = null!;
    private Player _player = null!;
    private MinecraftRegistry _registry = null!;

    [SetUp]
    public void Setup() {
        _server = new ManagedMinecraftServer();
        _server.LogAction = _ => { };
        _world = _server.CreateWorld(new VoidProvider(), "minecraft:overworld", new FullBrightLightingProvider());
        _world.LoadChunk(new Vec2<int>(0, 0)).Wait();
        _player = new Player(_server, new SilentConnection(), "tester") {
            Position = new Vec3<double>(8.5, 64, 8.5)
        };
        _player.SetWorld(_world);
        _player.GameMode = GameMode.Survival;
        _registry = _server.Registry;
    }

    [TearDown]
    public void TearDown() {
        _server.Stop();
    }

    [Test]
    public void AgreesWithVanilla() {
        string path = Path.Combine(TestContext.CurrentContext.TestDirectory, Fixture);
        using GZipStream gzip = new(File.OpenRead(path), CompressionMode.Decompress);
        using StreamReader reader = new(gzip);

        Dictionary<string, int> counts = [];
        List<string> failures = [];

        while (reader.ReadLine() is { } line) {
            string[] halves = line.Split(" => ");
            string[] input = halves[0].Split(' ');
            string expected = halves[1];
            string kind = input[0];
            counts[kind] = counts.GetValueOrDefault(kind) + 1;

            string actual = kind switch {
                "D" => ProcessDurabilityChange(input),
                "H" => HurtAndBreak(input),
                "S" => HurtAndBreakSeeded(input),
                "W" => HurtWithoutBreaking(input),
                "M" => MineBlock(input),
                "A" => Attack(input),
                "E" => Armour(input),
                "R" => Mending(input),
                "C" => Repair(input),
                "C3" => RepairThree(),
                _ => throw new InvalidDataException(line)
            };

            if (actual != expected) {
                failures.Add($"{halves[0]}: vanilla {expected}, ours {actual}");
            }
        }

        TestContext.Out.WriteLine(string.Join(", ", counts.OrderBy(c => c.Key).Select(c => $"{c.Key} {c.Value}")));
        Assert.Multiple(() => {
            Assert.That(counts.Keys, Is.EquivalentTo(new[] { "D", "H", "S", "W", "M", "A", "E", "R", "C", "C3" }));
            Assert.That(failures, Is.Empty, string.Join("\n", failures.Take(40)));
        });
    }

    private string ProcessDurabilityChange(string[] input) {
        ItemStack stack = Stack(input[1]);
        LegacyRandomSource random = new(long.Parse(input[3]));
        int result = EnchantmentHelper.ProcessDurabilityChange(stack, int.Parse(input[2]), random, _registry);
        return $"{result} {random.NextInt()}";
    }

    private string HurtAndBreak(string[] input) {
        ItemStack stack = Stack(input[1]);
        int creative = int.Parse(input[3]);
        _world.Random = new LegacyRandomSource(0);
        _player.GameMode = creative == 1 ? GameMode.Creative : GameMode.Survival;

        ItemDurability.Hurt hurt = ItemDurability.HurtAndBreak(stack, int.Parse(input[2]), _world,
            creative < 0 ? null : _player);
        _player.GameMode = GameMode.Survival;
        return $"{hurt.Stack.Count} {DamageOf(hurt.Stack)} {(hurt.Broken != null ? 1 : 0)}";
    }

    private string HurtAndBreakSeeded(string[] input) {
        ItemStack stack = Stack(input[1]);
        LegacyRandomSource random = new(long.Parse(input[3]));
        _world.Random = random;
        ItemDurability.Hurt hurt = ItemDurability.HurtAndBreak(stack, int.Parse(input[2]), _world, null);
        return $"{hurt.Stack.Count} {DamageOf(hurt.Stack)} {(hurt.Broken != null ? 1 : 0)} {random.NextInt()}";
    }

    private string HurtWithoutBreaking(string[] input) {
        ItemStack stack = Stack(input[1]);
        _world.Random = new LegacyRandomSource(0);
        return ItemDurability.HurtWithoutBreaking(stack, int.Parse(input[2]), _world, _player).GetDamageValue()
            .ToString();
    }

    private string MineBlock(string[] input) {
        ItemStack stack = Stack(input[1]);
        IBlock block = _registry.Blocks[(Identifier)input[2]];
        _world.Random = new LegacyRandomSource(0);

        int damage = MiningDurabilityFeature.DamagePerBlock(stack, block, _registry);
        ItemDurability.Hurt hurt = damage > 0
            ? ItemDurability.HurtAndBreak(stack, damage, _world, _player)
            : new ItemDurability.Hurt(stack, null);

        // The fixture marks a break only on the lines that set out to cause one.
        return input[1].Contains(",d=")
            ? $"{DamageOf(hurt.Stack)}{(hurt.Broken != null ? " broke" : "")}"
            : DamageOf(hurt.Stack).ToString();
    }

    private string Attack(string[] input) {
        ItemStack stack = Stack(input[1]);
        if (stack.GetOrNull(DataComponent.Weapon) is not { } weapon) {
            return $"0 {DamageOf(stack)}";
        }

        _world.Random = new LegacyRandomSource(0);
        ItemDurability.Hurt hurt = ItemDurability.HurtAndBreak(stack, weapon.ItemDamagePerAttack, _world, _player);
        return $"1 {DamageOf(hurt.Stack)}";
    }

    private string Armour(string[] input) {
        ItemStack stack = Stack(input[1]);
        IDamageType type = _registry.DamageTypes[(Identifier)input[2]];
        float amount = BitConverter.Int32BitsToSingle(int.Parse(input[3]));

        EquipmentSlot slot = stack.Get(DataComponent.Equippable).Slot switch {
            EquippableComponent.Slot.Head => EquipmentSlot.Helmet,
            EquippableComponent.Slot.Chest => EquipmentSlot.Chestplate,
            EquippableComponent.Slot.Legs => EquipmentSlot.Leggings,
            EquippableComponent.Slot.Feet => EquipmentSlot.Boots,
            EquippableComponent.Slot.Body => EquipmentSlot.Body,
            EquippableComponent.Slot.Saddle => EquipmentSlot.Saddle,
            EquippableComponent.Slot.MainHand => EquipmentSlot.MainHand,
            _ => EquipmentSlot.OffHand
        };

        ClearEquipment();
        ItemDurability.SetItemBySlot(_player, slot, stack);
        _world.Random = new LegacyRandomSource(0);
        ArmourFeature.HurtArmour(_player, new DamageSource(type), amount);
        int damage = DamageOf(ItemDurability.GetItemBySlot(_player, slot));
        ClearEquipment();
        return damage.ToString();
    }

    private static readonly EquipmentSlot[] MendingSlots = [
        EquipmentSlot.MainHand, EquipmentSlot.OffHand, EquipmentSlot.Boots, EquipmentSlot.Leggings,
        EquipmentSlot.Chestplate, EquipmentSlot.Helmet
    ];

    private string Mending(string[] input) {
        int xp = int.Parse(input[1]);
        long seed = long.Parse(input[2]);

        ClearEquipment();
        for (int i = 0; i < MendingSlots.Length; i++) {
            ItemDurability.SetItemBySlot(_player, MendingSlots[i], input[3 + i] == "-" ? ItemStack.Air : Stack(input[3 + i]));
        }

        LegacyRandomSource random = new(seed);
        _player.Random = random;
        _world.Random = new LegacyRandomSource(seed + 100);
        int remaining = MendingFeature.RepairPlayerItems(_player, xp);

        string damages = string.Join(' ', MendingSlots.Select(slot => ItemDurability.GetItemBySlot(_player, slot))
            .Select(stack => stack.IsAir() ? "-" : DamageOf(stack).ToString()));
        ClearEquipment();
        return $"{remaining} {damages} {random.NextInt()}";
    }

    private string Repair(string[] input) {
        int layout = int.Parse(input[1]);
        ItemStack a = Stack(input[2]);
        ItemStack b = Stack(input[3]);
        ItemStack[] cells = layout switch {
            0 => [a, b, ItemStack.Air, ItemStack.Air],
            1 => [b, ItemStack.Air, ItemStack.Air, a],
            _ => [a, ItemStack.Air, b, ItemStack.Air]
        };

        RepairItemRecipe recipe = new("minecraft:repair_item", _registry);
        CraftingInput grid = CraftingInput.Of(2, 2, cells);
        return recipe.Matches(grid) ? $"1 {Describe(recipe.Assemble(grid))}" : "0";
    }

    private string RepairThree() {
        RepairItemRecipe recipe = new("minecraft:repair_item", _registry);
        CraftingInput grid = CraftingInput.Of(2, 2, [
            Stack("minecraft:wooden_pickaxe,d=10"), Stack("minecraft:wooden_pickaxe,d=20"),
            Stack("minecraft:wooden_pickaxe,d=30"), ItemStack.Air
        ]);
        return recipe.Matches(grid) ? "1" : "0";
    }

    private void ClearEquipment() {
        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>()) {
            ItemDurability.SetItemBySlot(_player, slot, ItemStack.Air);
        }
    }

    // ---------------------------------------------------------------- stacks

    /// <summary>The harness's <c>id[,d=][,m=][,u][,c=][,e=enchantment/level+...]</c>.</summary>
    private ItemStack Stack(string spec) {
        string[] parts = spec.Split(',');
        ItemStack stack = new(_registry.Items[(Identifier)parts[0]]);

        foreach (string part in parts.Skip(1)) {
            if (part == "u") {
                stack = stack.With(DataComponent.Unbreakable, new None());
            } else if (part.StartsWith("d=")) {
                stack = stack.WithPatched(DataComponent.Damage, int.Parse(part[2..]));
            } else if (part.StartsWith("m=")) {
                stack = stack.WithPatched(DataComponent.MaxDamage, int.Parse(part[2..]));
            } else if (part.StartsWith("c=")) {
                stack = stack.WithCount(int.Parse(part[2..]));
            } else if (part.StartsWith("e=")) {
                (IEnchantment, int)[] enchantments = part[2..].Split('+')
                    .Select(entry => entry.Split('/'))
                    .Select(pair => (_registry.Enchantments[(Identifier)pair[0]], int.Parse(pair[1])))
                    .ToArray();
                stack = stack.Type.Identifier == Item.EnchantedBook.Identifier
                    ? stack.With(DataComponent.StoredEnchantments, enchantments)
                    : stack.With(DataComponent.Enchantments, enchantments);
            } else {
                throw new InvalidDataException(spec);
            }
        }

        return stack;
    }

    private static int DamageOf(ItemStack stack) {
        return stack.IsAir() ? 0 : stack.GetOrDefault(DataComponent.Damage, 0);
    }

    /// <summary>The harness's <c>describe</c>: item, count, damage, maximum, enchantments, patch.</summary>
    private static string Describe(ItemStack stack) {
        SortedSet<string> enchantments = new(StringComparer.Ordinal);
        foreach ((IEnchantment enchantment, int level) in stack.GetOrDefault(DataComponent.Enchantments, [])
                     .Concat(stack.GetOrDefault(DataComponent.StoredEnchantments, []))) {
            enchantments.Add($"{enchantment.Identifier}/{level}");
        }

        SortedSet<string> patch = new(StringComparer.Ordinal);
        foreach (KeyValuePair<Minecraft.Data.Components.IDataComponent, object> component in stack.Components) {
            patch.Add(component.Key.Identifier.ToString());
        }

        foreach (Minecraft.Data.Components.IDataComponent removed in stack.RemoveComponents) {
            patch.Add("!" + removed.Identifier);
        }

        return $"{stack.Type.Identifier} {stack.Count} {DamageOf(stack)} {stack.GetMaxDamage()} "
               + $"{(enchantments.Count == 0 ? "-" : string.Join('+', enchantments))} "
               + $"{(patch.Count == 0 ? "-" : string.Join('+', patch))}";
    }
}
