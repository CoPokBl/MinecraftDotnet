using Minecraft.Data.Generated;

namespace Minecraft.Schemas.Items;

/// <summary>
/// The durability accessors on vanilla's <c>ItemStack</c>. Wearing an item down, which needs a world
/// and an owner, is <c>ManagedServer.Items.ItemDurability</c>.
/// </summary>
public static class ItemStackDurability {
    /// <summary>
    /// <c>isDamageableItem</c>: all three components, so an item given <c>max_damage</c> without a
    /// <c>damage</c> never wears, and an <c>unbreakable</c> one never does whatever else it has.
    /// </summary>
    public static bool IsDamageableItem(this ItemStack item) {
        return item.Has(DataComponent.MaxDamage) && !item.Has(DataComponent.Unbreakable) && item.Has(DataComponent.Damage);
    }

    public static bool IsDamaged(this ItemStack item) {
        return item.IsDamageableItem() && item.GetDamageValue() > 0;
    }

    /// <summary><c>getDamageValue</c>, clamped into the item's own range whatever the component says.</summary>
    public static int GetDamageValue(this ItemStack item) {
        return Mth.Clamp(item.GetOrDefault(DataComponent.Damage, 0), 0, item.GetMaxDamage());
    }

    public static int GetMaxDamage(this ItemStack item) {
        return item.GetOrDefault(DataComponent.MaxDamage, 0);
    }

    /// <summary><c>setDamageValue</c>, which clamps the same way.</summary>
    public static ItemStack WithDamageValue(this ItemStack item, int value) {
        return item.WithPatched(DataComponent.Damage, Mth.Clamp(value, 0, item.GetMaxDamage()));
    }

    public static bool IsBroken(this ItemStack item) {
        return item.IsDamageableItem() && item.GetDamageValue() >= item.GetMaxDamage();
    }

    public static bool NextDamageWillBreak(this ItemStack item) {
        return item.IsDamageableItem() && item.GetDamageValue() >= item.GetMaxDamage() - 1;
    }
}
