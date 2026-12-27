using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Items;
using Minecraft.Data.EnchantmentEffects.Types;
using Minecraft.Data.Enchantments;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;

namespace ManagedServer.Features.Impl;

/// <summary>
/// An absorbed experience orb repairs a damaged item before it adds to the player's experience,
/// <c>ExperienceOrb.repairPlayerItems</c>. Which items qualify and at what rate is the
/// <c>repair_with_xp</c> enchantment effect, Mending's two points of durability a point, read from the
/// enchantment registry.
/// <p/>
/// Does nothing without <see cref="ExperiencePickupFeature"/>, which is what absorbs orbs.
/// </summary>
public class MendingFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerPickupExperienceEvent>(e => {
            e.Amount = RepairPlayerItems(e.Player, e.Amount);
        });
    }

    /// <summary>
    /// <c>repairPlayerItems</c>: one item picked at random, repaired by what the experience is worth to
    /// it, and whatever the repair did not use spent the same way again. Returns what is left over.
    /// </summary>
    public static int RepairPlayerItems(Player player, int amount) {
        if (player.World is not { } world) {
            return amount;
        }

        if (RandomItemWithRepair(player) is not var (slot, item)) {
            return amount;
        }

        int toRepairFromXpAmount =
            EnchantmentHelper.ModifyDurabilityToRepairFromXp(item, amount, world.Random, world.Server.Registry);
        int repair = Math.Min(toRepairFromXpAmount, item.GetDamageValue());
        ItemDurability.SetItemBySlot(player, slot, item.WithDamageValue(item.GetDamageValue() - repair));

        if (repair > 0) {
            int remaining = amount - repair * amount / toRepairFromXpAmount;
            if (remaining > 0) {
                return RepairPlayerItems(player, remaining);
            }
        }

        return 0;
    }

    /// <summary>
    /// <c>EnchantmentHelper.getRandomItemWith(REPAIR_WITH_XP, player, ItemStack::isDamaged)</c>. A slot
    /// is a candidate once for every enchantment on it carrying the effect in a slot it works in, so the
    /// draw is over that list and not over items; slots go in <c>EquipmentSlot.VALUES</c> order, and the
    /// draw is the player's own random.
    /// </summary>
    private static (EquipmentSlot, ItemStack)? RandomItemWithRepair(Player player) {
        List<(EquipmentSlot, ItemStack)> items = [];

        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>()) {
            ItemStack item = ItemDurability.GetItemBySlot(player, slot);
            if (!item.IsDamaged()) {
                continue;
            }

            foreach ((IEnchantment enchantment, int _) in item.GetOrDefault(DataComponent.Enchantments, [])) {
                if (EnchantmentHelper.Has(enchantment, ConditionalValueEnchantmentEffect.RepairWithXp)
                    && enchantment.Slots.Any(group => group.ContainsSlot(slot))) {
                    items.Add((slot, item));
                }
            }
        }

        return items.Count == 0 ? null : items[player.Random.NextInt(items.Count)];
    }
}
