using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Inventories;
using ManagedServer.Worlds;
using Minecraft.Data.Enchantments;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Tags;
using EntityEvent = Minecraft.Packets.Play.ClientBound.ClientBoundEntityEventPacket.EntityEventType;

namespace ManagedServer.Items;

/// <summary>
/// Wearing an item down: vanilla's <c>ItemStack.hurtAndBreak</c>, <c>hurtWithoutBreaking</c> and the
/// <c>onEquippedItemBroken</c> a break ends in. Core and inert: nothing here runs until a feature asks,
/// so which uses wear an item is each feature's choice and a server with none keeps every tool whole.
/// <p/>
/// Stacks here are immutable, so the stack level methods return what the stack became, and the owner
/// level ones read the slot, wear it and write it back.
/// <p/>
/// <b>A break is announced before the slot empties.</b> The client's <c>breakItem</c> plays the
/// <c>break_sound</c> and the particles of whatever is in the slot <i>when the entity event arrives</i>,
/// and vanilla only syncs the slot at the end of the tick, so an event sent after the slot update finds
/// an empty hand and shows nothing.
/// <p/>
/// Not ported: the <c>item_durability_changed</c> advancement trigger and the <c>item_broken</c>
/// statistic, since neither exists here, and the location based enchantment effects
/// <c>stopLocationBasedEffects</c> ends. The attribute modifiers it takes off follow the slot through
/// <c>AttributeModifiersFeature</c>.
/// </summary>
public static class ItemDurability {
    /// <summary>What a stack became, and the stack as it was when it broke, if it did.</summary>
    public readonly record struct Hurt(ItemStack Stack, ItemStack? Broken);

    /// <summary>
    /// <c>ItemStack.hurtAndBreak(int, ServerLevel, ServerPlayer, Consumer)</c>. <paramref name="player"/>
    /// is the owner when it is a player, and only decides whether a creative one skips the wear.
    /// </summary>
    public static Hurt HurtAndBreak(ItemStack item, int amount, World world, Player? player) {
        int newAmount = ProcessDurabilityChange(item, amount, world, player);
        return newAmount == 0 ? new Hurt(item, null) : ApplyDamage(item, item.GetDamageValue() + newAmount);
    }

    /// <summary>
    /// <c>ItemStack.hurtWithoutBreaking</c>: the same wear, stopping one short of breaking. Only a player
    /// can do this to an item.
    /// </summary>
    public static ItemStack HurtWithoutBreaking(ItemStack item, int amount, World world, Player player) {
        int newAmount = ProcessDurabilityChange(item, amount, world, player);
        if (newAmount == 0) {
            return item;
        }

        int newDamage = Math.Min(item.GetDamageValue() + newAmount, item.GetMaxDamage() - 1);
        return ApplyDamage(item, newDamage).Stack;
    }

    /// <summary>
    /// <c>ItemStack.hurtAndBreak(int, LivingEntity, EquipmentSlot)</c>: wears whatever
    /// <paramref name="owner"/> has in <paramref name="slot"/>, and breaks it there if it runs out. True
    /// when it broke.
    /// </summary>
    public static bool HurtAndBreak(this LivingEntity owner, EquipmentSlot slot, int amount) {
        if (owner.World is not { } world) {
            return false;
        }

        ItemStack item = GetItemBySlot(owner, slot);
        Hurt hurt = HurtAndBreak(item, amount, world, owner as Player);
        if (ReferenceEquals(hurt.Stack, item)) {
            return false;
        }

        if (hurt.Broken is { } broken) {
            OnEquippedItemBroken(owner, broken, slot);
        }

        SetItemBySlot(owner, slot, hurt.Stack);
        return hurt.Broken != null;
    }

    /// <summary><c>ItemStack.hurtAndBreak(int, LivingEntity, InteractionHand)</c>.</summary>
    public static bool HurtAndBreak(this LivingEntity owner, Hand hand, int amount) {
        return owner.HurtAndBreak(hand == Hand.OffHand ? EquipmentSlot.OffHand : EquipmentSlot.MainHand, amount);
    }

    /// <summary><see cref="HurtWithoutBreaking(ItemStack, int, World, Player)"/> on what a player has in a slot.</summary>
    public static void HurtWithoutBreaking(this Player player, EquipmentSlot slot, int amount) {
        if (player.World is not { } world) {
            return;
        }

        ItemStack item = GetItemBySlot(player, slot);
        ItemStack hurt = HurtWithoutBreaking(item, amount, world, player);
        if (!ReferenceEquals(hurt, item)) {
            SetItemBySlot(player, slot, hurt);
        }
    }

    /// <summary>
    /// <c>LivingEntity.onEquippedItemBroken</c>: the entity event that makes every client watching,
    /// the owner's own included, play the break. Sent by <see cref="HurtAndBreak(LivingEntity, EquipmentSlot, int)"/>
    /// before it empties the slot.
    /// </summary>
    public static void OnEquippedItemBroken(LivingEntity owner, ItemStack broken, EquipmentSlot slot) {
        owner.SendToSelfAndViewers(new ClientBoundEntityEventPacket {
            EntityId = owner.NetId,
            Status = BreakEvent(slot)
        });
    }

    /// <summary>
    /// <c>ItemStack.canBeHurtBy</c>: false when the item's <c>damage_resistant</c> covers the hit, which
    /// is what keeps netherite armour from wearing in lava.
    /// </summary>
    public static bool CanBeHurtBy(this ItemStack item, DamageSource source, MinecraftRegistry registry) {
        if (item.GetOrNull(DataComponent.DamageResistant) is not { } resistant) {
            return true;
        }

        return !(resistant switch {
            IdSet.Tag tag => source.IsIn(registry, tag.TagName),
            IdSet.Ids ids => ids.Values.Contains(registry.DamageTypes.GetProtocolId(source.Type)),
            _ => false
        });
    }

    /// <summary>
    /// <c>getItemBySlot</c>. A player's hands and armour are their inventory rather than the equipment
    /// set on them, which is what <see cref="LivingEntity.GetEquipmentItem"/> alone would read.
    /// </summary>
    public static ItemStack GetItemBySlot(LivingEntity entity, EquipmentSlot slot) {
        if (entity is not Player player || InventorySlot(player, slot) is not { } index) {
            return entity.GetEquipmentItem(slot);
        }

        return player.Inventory[index];
    }

    public static void SetItemBySlot(LivingEntity entity, EquipmentSlot slot, ItemStack item) {
        if (entity is not Player player || InventorySlot(player, slot) is not { } index) {
            entity.SetEquipmentItem(slot, item);
            return;
        }

        player.Inventory[index] = item;
    }

    private static int? InventorySlot(Player player, EquipmentSlot slot) {
        return slot switch {
            EquipmentSlot.MainHand => PlayerInventory.HotbarSlot1 + player.ActiveHotbarSlot,
            EquipmentSlot.OffHand => PlayerInventory.OffhandSlot,
            EquipmentSlot.Helmet => PlayerInventory.HelmetSlot,
            EquipmentSlot.Chestplate => PlayerInventory.ChestplateSlot,
            EquipmentSlot.Leggings => PlayerInventory.LeggingsSlot,
            EquipmentSlot.Boots => PlayerInventory.BootsSlot,
            _ => null
        };
    }

    /// <summary><c>processDurabilityChange</c>: none for an item that cannot wear or a creative owner.</summary>
    private static int ProcessDurabilityChange(ItemStack item, int amount, World world, Player? player) {
        if (!item.IsDamageableItem()) {
            return 0;
        }

        if (player is { GameMode: GameMode.Creative }) {
            return 0;
        }

        return amount > 0
            ? EnchantmentHelper.ProcessDurabilityChange(item, amount, world.Random, world.Server.Registry)
            : amount;
    }

    /// <summary>
    /// <c>applyDamage</c>. The broken copy keeps the whole count and the full damage, and the stack left
    /// behind is one smaller, which for anything that wears is empty.
    /// </summary>
    private static Hurt ApplyDamage(ItemStack item, int newDamage) {
        ItemStack damaged = item.WithDamageValue(newDamage);
        return damaged.IsBroken() ? new Hurt(damaged.SubtractCount(1), damaged) : new Hurt(damaged, null);
    }

    /// <summary><c>LivingEntity.entityEventForEquipmentBreak</c>.</summary>
    private static EntityEvent BreakEvent(EquipmentSlot slot) {
        return slot switch {
            EquipmentSlot.MainHand => EntityEvent.LivingEntityMainHandBreak,
            EquipmentSlot.OffHand => EntityEvent.LivingEntityOffHandBreak,
            EquipmentSlot.Helmet => EntityEvent.LivingEntityHeadSlotBreak,
            EquipmentSlot.Chestplate => EntityEvent.LivingEntityChestSlotBreak,
            EquipmentSlot.Leggings => EntityEvent.LivingEntityLegsSlotBreak,
            EquipmentSlot.Boots => EntityEvent.LivingEntityFeetSlotBreak,
            EquipmentSlot.Body => EntityEvent.LivingEntityBodySlotBreak,
            EquipmentSlot.Saddle => EntityEvent.LivingEntitySaddleSlotBreak,
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, null)
        };
    }
}
