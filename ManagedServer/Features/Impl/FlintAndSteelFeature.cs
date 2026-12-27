using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Interaction;
using ManagedServer.Interaction.Rules;
using ManagedServer.Items;
using ManagedServer.Inventories;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Placement;
using Minecraft.Placement.Helpers;
using Minecraft.Placement.Rules;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Flint and steel, <c>FlintAndSteelItem.useOn</c>: lights an unlit campfire, candle or candle cake, or
/// puts fire in the air across the clicked face. Whether a nether portal opens is not this feature's to
/// say: that is the fire's own <c>onPlace</c>, which <see cref="NetherPortalFeature"/> supplies.
/// <p/>
/// The <c>block_place</c> and <c>block_change</c> game events vanilla emits are not sent, since nothing
/// here listens for game events, and the <c>placed_block</c> advancement trigger has no advancements to
/// feed.
/// </summary>
public class FlintAndSteelFeature : ScopedFeature {
    /// <summary><c>FlintAndSteelItem.useOn</c> and <c>BlockItem.placeBlock</c>'s flags, vanilla's literal 11.</summary>
    private const int Flags = BlockUpdateFlags.NeighborUpdates | BlockUpdateFlags.Clients | BlockUpdateFlags.Immediate;

    public override void Register() {
        AddEventHandler<PlayerUseItemOnBlockEvent>(e => {
            if (e.Result.ConsumesAction || e.Item.Type.Identifier != Item.FlintAndSteel.Identifier) {
                return;
            }

            e.Result = UseOn(e);
        });
    }

    private static InteractionResult UseOn(PlayerUseItemOnBlockEvent e) {
        Player player = e.Player;
        World world = e.World;
        Vec3<int> pos = e.Position;
        IBlock state = world.GetBlock(pos);
        float pitch = world.Random.NextFloat() * 0.4F + 0.8F;

        if (!Ignition.CanLight(world, state)) {
            Vec3<int> relativePos = pos.GetBlockTowards(e.Face);
            if (!world.IsInBounds(relativePos)
                || !BaseFirePlacementRule.CanBePlacedAt(world, relativePos, Directions.FromYRot(player.Yaw.DegreesF))) {
                return InteractionResult.Fail;
            }

            OpenableInteractions.PlaySoundToOthers(world, player, relativePos, SoundType.FlintandsteelUse, 1.0F, pitch);
            IBlock fireState = BaseFirePlacementRule.GetState(world, relativePos);
            world.SetBlock(relativePos, fireState, flags: Flags);
            player.HurtAndBreak(e.Hand, 1);
            return InteractionResult.Success;
        }

        OpenableInteractions.PlaySoundToOthers(world, player, pos, SoundType.FlintandsteelUse, 1.0F, pitch);
        world.SetBlock(pos, ((ILit)state).WithLit(true), flags: Flags);
        player.HurtAndBreak(e.Hand, 1);
        return InteractionResult.Success;
    }
}

/// <summary>
/// Fire charge, <c>FireChargeItem.useOn</c>: the same two uses as flint and steel, used up rather than
/// worn down. Its sound goes to everyone, the user included, since vanilla passes no player to exclude.
/// Thrown from a dispenser it is a projectile, and there are no dispensers.
/// </summary>
public class FireChargeFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<PlayerUseItemOnBlockEvent>(e => {
            if (e.Result.ConsumesAction || e.Item.Type.Identifier != Item.FireCharge.Identifier) {
                return;
            }

            e.Result = UseOn(e);
        });
    }

    private static InteractionResult UseOn(PlayerUseItemOnBlockEvent e) {
        Player player = e.Player;
        World world = e.World;
        Vec3<int> pos = e.Position;
        IBlock blockState = world.GetBlock(pos);
        bool used = false;

        if (!Ignition.CanLight(world, blockState)) {
            pos = pos.GetBlockTowards(e.Face);
            if (world.IsInBounds(pos)
                && BaseFirePlacementRule.CanBePlacedAt(world, pos, Directions.FromYRot(player.Yaw.DegreesF))) {
                PlaySound(world, pos);
                world.SetBlock(pos, BaseFirePlacementRule.GetState(world, pos));
                used = true;
            }
        } else {
            PlaySound(world, pos);
            world.SetBlock(pos, ((ILit)blockState).WithLit(true));
            used = true;
        }

        if (!used) {
            return InteractionResult.Fail;
        }

        // ServerPlayerGameMode.useItemOn puts the count back for a player with infinite materials.
        if (player.GameMode != GameMode.Creative) {
            player.SetItemInHand(e.Hand, e.Item.SubtractCount(1));
        }

        return InteractionResult.Success;
    }

    private static void PlaySound(World world, Vec3<int> pos) {
        RandomSource random = world.Random;
        float pitch = (random.NextFloat() - random.NextFloat()) * 0.2F + 1.0F;
        world.GetAudienceOf(pos).PlaySound(SoundType.FirechargeUse,
            new Vec3<double>(pos.X + 0.5, pos.Y + 0.5, pos.Z + 0.5), SoundCategory.Blocks, 1.0F, pitch);
    }
}

/// <summary>What both lighters share.</summary>
internal static class Ignition {
    private static readonly Identifier Campfires = "minecraft:campfires";
    private static readonly Identifier Candles = "minecraft:candles";
    private static readonly Identifier CandleCakes = "minecraft:candle_cakes";

    /// <summary>
    /// <c>CampfireBlock.canLight</c>, <c>CandleBlock.canLight</c> and <c>CandleCakeBlock.canLight</c>, the
    /// three a lighter tries before it looks for somewhere to put fire. A waterlogged campfire or candle
    /// cannot be lit; a candle cake cannot be waterlogged.
    /// </summary>
    public static bool CanLight(World world, IBlock state) {
        if (state is not ILit { Lit: false }) {
            return false;
        }

        bool waterlogged = state is IWaterlogged { Waterlogged: true };
        Identifier id = state.Identifier;
        return (InTag(world, Campfires, id) && state is IWaterlogged && !waterlogged)
               || (InTag(world, Candles, id) && state is IWaterlogged && !waterlogged)
               || InTag(world, CandleCakes, id);
    }

    private static bool InTag(World world, Identifier tag, Identifier block) {
        return PlacementHelpers.InTag(world.Server.Registry, tag, block);
    }
}
