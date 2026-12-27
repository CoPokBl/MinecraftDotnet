using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Fluids;
using Minecraft.Data.Components;
using Minecraft.Data.Enchantments;
using Minecraft.Data.Loot;
using Minecraft.Fluids;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;

namespace ManagedServer.Loot;

/// <summary>An entity as a loot table sees it.</summary>
public sealed class LootEntityView(Entity entity, MinecraftRegistry registry) : ILootEntity {
    public Entity Entity { get; } = entity;

    public Identifier Type => Entity.Type.Identifier;
    public bool IsLiving => Entity is LivingEntity;
    public bool IsOnGround => Entity.OnGround;

    /// <summary><c>Entity.isOnFire</c> on the server: not fire immune, with fire ticks left.</summary>
    public bool IsOnFire => !Entity.Type.FireImmune && EntityFluids.FireTicks(Entity) > 0;

    public bool IsCrouching => Entity.Crouching;
    public bool IsSprinting => Entity.Sprinting;
    public bool IsSwimming => HasStatus(EntityStatus.Swimming);
    public bool IsInWater => Entity.World is { } world && EntityFluids.IsIn(world, Entity, FluidKind.Water);
    public bool IsFallFlying => HasStatus(EntityStatus.ElytraFlying);

    /// <summary>A player's creative flight is not tracked here, so only gliding counts.</summary>
    public bool IsFlying => IsFallFlying;

    public bool IsBaby => Entity is AgeableMob { IsBaby: true };

    public ItemStack GetItemBySlot(EquipmentSlot slot) {
        if (Entity is not LivingEntity living) {
            return ItemStack.Air;
        }

        return slot switch {
            EquipmentSlot.MainHand => living.GetItemInHand(Hand.MainHand),
            EquipmentSlot.OffHand => living.GetItemInHand(Hand.OffHand),
            _ => living.GetEquipmentItem(slot)
        };
    }

    /// <summary>Nothing rides anything here.</summary>
    public ILootEntity? Vehicle => null;

    public object? GetComponent(IDataComponent component) {
        return Entity is AgeableMob mob ? mob.GetComponent(component) : null;
    }

    public bool? Sheared => Entity is Sheep sheep ? sheep.Sheared : null;

    public int? CubeMobSize => Entity is Entities.Types.Monsters.AbstractCubeMob cube ? cube.Size : null;

    public int EnchantmentLevel(Identifier enchantment) {
        return IsLiving ? Level(GetItemBySlot, enchantment, registry) : 0;
    }

    /// <summary>
    /// <c>EnchantmentHelper.getEnchantmentLevel(Holder, LivingEntity)</c>: the best level among the slots
    /// the enchantment's <c>slots</c> name, given what is in each slot.
    /// </summary>
    public static int Level(Func<EquipmentSlot, ItemStack> items, Identifier enchantment, MinecraftRegistry registry) {
        if (!registry.Enchantments.Contains(enchantment)) {
            return 0;
        }

        IEnchantment definition = registry.Enchantments[enchantment];
        int best = 0;

        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>()) {
            if (definition.Slots.Any(group => group.Slots.Contains(slot))) {
                best = Math.Max(best, items(slot).GetEnchantmentLevel(enchantment));
            }
        }

        return best;
    }

    private bool HasStatus(EntityStatus status) {
        return ((Entity.Meta.Status ?? EntityStatus.None) & status) != 0;
    }
}
