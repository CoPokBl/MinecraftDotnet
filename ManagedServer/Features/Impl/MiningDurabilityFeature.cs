using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Inventories;
using ManagedServer.Items;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Registry;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Items;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Breaking a block wears the tool that broke it, <c>ItemStack.mineBlock</c>: the <c>tool</c> component's
/// <c>damage_per_block</c>, for any block that is not broken instantly by its nature (a destroy speed of
/// zero, such as a torch or short grass). Shears are their own class upstream and wear on everything but
/// fire instead, which is what lets them lose durability on grass and flowers.
/// <p/>
/// Nothing wears in creative, where <c>ServerPlayerGameMode.destroyBlock</c> returns before
/// <c>mineBlock</c>. The wear lands the tick after the break, when no listener can still cancel it, the
/// same wait <see cref="BlockDropsFeature"/> makes; the drops have already read the tool as it was, which
/// is vanilla's <c>destroyedWith</c> copy, so the last block a tool breaks still drops.
/// </summary>
public class MiningDurabilityFeature : ScopedFeature {
    private static readonly Identifier FireTag = "minecraft:fire";

    public override void Register() {
        AddEventHandler<PlayerBreakBlockEvent>(e => {
            Player player = e.Player;

            // BlockBreakingFeature breaks on a finish packet whatever is there, so a client finishing a
            // block it had already broken instantly arrives as a break of air, which vanilla never
            // reaches and which shears would otherwise wear on.
            if (e.Block.Air || player.GameMode == GameMode.Creative) {
                return;
            }

            int damage = DamagePerBlock(player.HeldItem, e.Block, player.Server.Registry);
            if (damage <= 0) {
                return;
            }

            int hotbarSlot = player.ActiveHotbarSlot;
            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (e.Cancelled) {
                    return;
                }

                if (player.ActiveHotbarSlot == hotbarSlot) {
                    player.HurtAndBreak(EquipmentSlot.MainHand, damage);
                    return;
                }

                // The player changed slot between the break and now. The tool still wears, but a break
                // is not announced, since the client would play it for whatever is in the hand instead.
                if (player.World is not { } world) {
                    return;
                }

                int index = PlayerInventory.HotbarSlot1 + hotbarSlot;
                ItemDurability.Hurt hurt = ItemDurability.HurtAndBreak(player.Inventory[index], damage, world, player);
                player.Inventory[index] = hurt.Stack;
            });
        });
    }

    /// <summary>
    /// <c>Item.mineBlock</c> and <c>ShearsItem.mineBlock</c>: how much breaking <paramref name="block"/>
    /// costs <paramref name="tool"/>, zero for anything without a <c>tool</c> component.
    /// </summary>
    public static int DamagePerBlock(ItemStack tool, IBlock block, MinecraftRegistry registry) {
        if (tool.GetOrNull(DataComponent.Tool) is not { } component || component.DamagePerBlock <= 0) {
            return 0;
        }

        bool wears = tool.Type.Identifier == Item.Shears.Identifier
            ? !registry.Blocks.Tags.Contains(registry, FireTag, block.Identifier)
            : block.Hardness != 0f;
        return wears ? component.DamagePerBlock : 0;
    }
}
