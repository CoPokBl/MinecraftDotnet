using ManagedServer.Entities.Types;
using ManagedServer.Features.Impl;
using ManagedServer.Viewables;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Blocks.Properties;
using Minecraft.Data.Generated;
using Minecraft.Data.Loot;
using Minecraft.Data.Sounds;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;
using Minecraft.Schemas.Sound;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Interaction.Rules;

/// <summary>What the two berry pickers share: <c>Block.dropFromBlockInteractLootTable</c> and the pick sound.</summary>
internal static class Harvest {
    /// <summary>
    /// <c>dropFromBlockInteractLootTable</c> with no tool, each stack popped as a broken block's are.
    /// </summary>
    public static void Drop(World world, Vec3<int> pos, IBlock state, Player player, LootTable? table) {
        if (table == null) {
            return;
        }

        LootContext context = new(state, pos, world.Random, world.Server.Registry) {
            Tool = null,
            HasBreaker = true,
            BlockAt = at => world.GetBlockOr(at, Block.Air)
        };

        foreach (ItemStack stack in table.GetRandomItems(context)) {
            BlockDropsFeature.PopResource(world, pos, stack);
        }
    }

    /// <summary>Played with no player to leave out, so the picker hears it too.</summary>
    public static void PlayPickSound(World world, Vec3<int> pos, ISoundType sound, float pitch) {
        world.GetAudienceOf(pos).PlaySound(sound, new Vec3<double>(pos.X + 0.5, pos.Y + 0.5, pos.Z + 0.5),
            SoundCategory.Blocks, 1.0F, pitch);
    }
}

/// <summary>
/// <c>SweetBerryBushBlock</c>'s two hooks. Clicking a bush past its second stage picks it back to the
/// second, rolling <c>harvest/sweet_berry_bush</c>; bone meal on one that is not fully grown passes
/// straight to the item, so it is grown rather than picked.
/// </summary>
public sealed class SweetBerryBushInteractionRule(LootTable? harvest) : IBlockInteractionRule {
    public BlockClass VanillaClass => BlockClass.SweetBerryBushBlock;

    public InteractionResult UseItemOn(IBlock block, World world, Vec3<int> pos, Player player,
        Hand hand, ItemStack stack, BlockHit hit) {
        bool isMaxAge = block is IAged { Age: 3 };
        return !isMaxAge && !stack.IsAir() && stack.Type.Identifier == Item.BoneMeal.Identifier
            ? InteractionResult.Pass
            : InteractionResult.TryWithEmptyHand;
    }

    public InteractionResult UseWithoutItem(IBlock block, World world, Vec3<int> pos, Player player, BlockHit hit) {
        if (block is not IAged { Age: > 1 } bush) {
            return InteractionResult.Pass;
        }

        Harvest.Drop(world, pos, block, player, harvest);
        Harvest.PlayPickSound(world, pos, SoundType.SweetBerryBushPickBerries, 0.8F + world.Random.NextFloat() * 0.4F);
        world.SetBlock(pos, bush.WithAge(1), flags: BlockUpdateFlags.Clients);
        return InteractionResult.Success;
    }
}

/// <summary>
/// <c>CaveVinesBlock</c> and <c>CaveVinesPlantBlock</c>, both <c>CaveVines.use</c>: a vine with glow
/// berries drops <c>harvest/cave_vine</c> and loses them.
/// </summary>
public sealed class CaveVinesInteractionRule(BlockClass vanillaClass, LootTable? harvest) : IBlockInteractionRule {
    public BlockClass VanillaClass => vanillaClass;

    public InteractionResult UseWithoutItem(IBlock block, World world, Vec3<int> pos, Player player, BlockHit hit) {
        if (block is not IBerried { Berries: true } vine) {
            return InteractionResult.Pass;
        }

        Harvest.Drop(world, pos, block, player, harvest);
        Harvest.PlayPickSound(world, pos, SoundType.CaveVinesPickBerries, Mth.RandomBetween(world.Random, 0.8F, 1.2F));
        world.SetBlock(pos, vine.WithBerries(false), flags: BlockUpdateFlags.Clients);
        return InteractionResult.Success;
    }
}
