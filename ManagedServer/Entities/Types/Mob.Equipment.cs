using ManagedServer.Damage;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;

namespace ManagedServer.Entities.Types;

public partial class Mob {
    /// <summary><c>DropChances.DEFAULT_EQUIPMENT_DROP_CHANCE</c>.</summary>
    public const float DefaultEquipmentDropChance = 0.085f;

    /// <summary>
    /// A chance above this is a preserved item, vanilla's <c>PRESERVE_ITEM_DROP_CHANCE_THRESHOLD</c>: one
    /// the mob picked up, which it drops whole whoever killed it and which buys no experience.
    /// </summary>
    public const float PreserveItemDropChanceThreshold = 1.0f;

    private readonly Dictionary<EquipmentSlot, float> _dropChances = [];

    /// <summary><c>DropChances.byEquipment</c>: the chance an item in this slot drops on a player kill.</summary>
    public float DropChance(EquipmentSlot slot) {
        return _dropChances.GetValueOrDefault(slot, DefaultEquipmentDropChance);
    }

    /// <summary><c>setDropChance</c>. Zero never drops; above one is a preserved item.</summary>
    public void SetDropChance(EquipmentSlot slot, float chance) {
        if (chance < 0.0f) {
            throw new ArgumentOutOfRangeException(nameof(chance), chance, "A drop chance cannot be negative.");
        }

        _dropChances[slot] = chance;
    }

    /// <summary><c>setGuaranteedDrop</c>: two, which is what a picked up item gets.</summary>
    public void SetGuaranteedDrop(EquipmentSlot slot) => SetDropChance(slot, 2.0f);

    /// <summary><c>DropChances.isPreserved</c>.</summary>
    public bool IsPreserved(EquipmentSlot slot) => DropChance(slot) > PreserveItemDropChanceThreshold;

    /// <summary>The slots holding a chance other than the default, which is what a save keeps.</summary>
    public IReadOnlyDictionary<EquipmentSlot, float> NonDefaultDropChances =>
        _dropChances.Where(entry => entry.Value != DefaultEquipmentDropChance).ToDictionary();

    /// <summary>
    /// Whether the mob picks up items it walks over, vanilla's <c>canPickUpLoot</c>. Kept and saved here;
    /// the pickup itself is not ported, so setting it does nothing yet.
    /// </summary>
    public bool CanPickUpLoot { get; set; }

    /// <summary>
    /// What the mob is worth before its equipment, vanilla's <c>xpReward</c>. Each class sets its own: five
    /// for a <c>Monster</c>, nothing for a mob that does not say.
    /// </summary>
    public int XpReward { get; set; }

    /// <summary>
    /// <c>Mob.getBaseExperienceReward</c>: the reward, and one to three more for every item worn or held
    /// that the mob did not pick up. Draws from the mob's own random, one per counted item.
    /// </summary>
    public override int BaseExperienceReward() {
        if (XpReward <= 0) {
            return XpReward;
        }

        int result = XpReward;
        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>()) {
            if (slot == EquipmentSlot.Saddle) {
                continue;
            }

            if (!GetEquipmentItem(slot).IsAir() && DropChance(slot) <= PreserveItemDropChanceThreshold) {
                result += 1 + Random.NextInt(3);
            }
        }

        return result;
    }

    /// <summary>
    /// <c>Mob.dropCustomDeathLoot</c>: each slot with a chance rolls it, on a player kill or for a preserved
    /// item, and a dropped item that was not preserved comes out worn down by a nested draw. A slot that
    /// drops is emptied.
    /// </summary>
    /// <remarks>
    /// Looting's <c>equipment_drops</c> bonus is not applied, since that effect is not parsed; nor is
    /// <c>prevent_equipment_drop</c>, so an item cursed with vanishing drops.
    /// </remarks>
    public virtual void DropCustomDeathLoot(World world, DamageSource source, bool killedByPlayer) {
        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>()) {
            ItemStack item = GetEquipmentItem(slot);
            float chance = DropChance(slot);
            if (chance == 0.0f) {
                continue;
            }

            bool preserve = IsPreserved(slot);
            if (item.IsAir() || !(killedByPlayer || preserve) || !(Random.NextFloat() < chance)) {
                continue;
            }

            if (!preserve && item.IsDamageableItem()) {
                int maxDamage = item.GetMaxDamage();
                item = item.WithDamageValue(maxDamage - Random.NextInt(1 + Random.NextInt(Math.Max(maxDamage - 3, 1))));
            }

            EntityDrops.SpawnAtLocation(world, this, item);
            SetEquipmentItem(slot, ItemStack.Air);
        }
    }

    /// <summary><c>EQUIPMENT_POPULATION_ORDER</c>: armour from the head down.</summary>
    private static readonly EquipmentSlot[] EquipmentPopulationOrder =
        [EquipmentSlot.Helmet, EquipmentSlot.Chestplate, EquipmentSlot.Leggings, EquipmentSlot.Boots];

    /// <summary>
    /// <c>Mob.populateDefaultEquipmentSlots</c>: a chance the local difficulty scales of a set of armour,
    /// its material climbing with three more chances, worn from the head down until a draw says stop. A
    /// subclass adds its weapon. Vanilla calls it from <c>finalizeSpawn</c>, which is what a spawner does;
    /// nothing here calls it on its own.
    /// </summary>
    /// <param name="hard">Whether the world is on hard, which makes a full set likelier.</param>
    public virtual void PopulateDefaultEquipmentSlots(RandomSource random, float specialMultiplier, bool hard) {
        if (!(random.NextFloat() < 0.15f * specialMultiplier)) {
            return;
        }

        int armorType = random.NextInt(3);
        for (int i = 1; i <= 3.0f; i++) {
            if (random.NextFloat() < 0.1087f) {
                armorType++;
            }
        }

        float partialChance = hard ? 0.1f : 0.25f;
        bool first = true;
        foreach (EquipmentSlot slot in EquipmentPopulationOrder) {
            ItemStack current = GetEquipmentItem(slot);
            if (!first && random.NextFloat() < partialChance) {
                break;
            }

            first = false;
            if (current.IsAir() && EquipmentForSlot(slot, armorType) is { } item) {
                SetEquipmentItem(slot, new ItemStack(item));
            }
        }
    }

    /// <summary><c>Mob.getEquipmentForSlot</c>: leather, copper, gold, chain, iron, diamond.</summary>
    public static Minecraft.Data.Items.IItem? EquipmentForSlot(EquipmentSlot slot, int type) {
        Minecraft.Data.Items.IItem[]? set = slot switch {
            EquipmentSlot.Helmet => [Item.LeatherHelmet, Item.CopperHelmet, Item.GoldenHelmet, Item.ChainmailHelmet, Item.IronHelmet, Item.DiamondHelmet],
            EquipmentSlot.Chestplate => [Item.LeatherChestplate, Item.CopperChestplate, Item.GoldenChestplate, Item.ChainmailChestplate, Item.IronChestplate, Item.DiamondChestplate],
            EquipmentSlot.Leggings => [Item.LeatherLeggings, Item.CopperLeggings, Item.GoldenLeggings, Item.ChainmailLeggings, Item.IronLeggings, Item.DiamondLeggings],
            EquipmentSlot.Boots => [Item.LeatherBoots, Item.CopperBoots, Item.GoldenBoots, Item.ChainmailBoots, Item.IronBoots, Item.DiamondBoots],
            _ => null
        };
        return set != null && type >= 0 && type < set.Length ? set[type] : null;
    }
}
