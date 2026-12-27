using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Interaction;
using ManagedServer.Ticking;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Bone meal, <c>BoneMealItem.useOn</c>: grows the clicked block when a bone meal rule says it can, and
/// is used up whether or not the growth roll comes off. What it does to each block is
/// <see cref="ManagedMinecraftServer.BonemealRules"/>, so with none registered bone meal does nothing.
/// </summary>
/// <remarks>
/// The second half of <c>useOn</c>, <c>growWaterPlant</c>, is not here: seagrass and coral from bone
/// meal on a sturdy face under water.
/// </remarks>
public class BoneMealFeature : ScopedFeature {
    /// <summary>The level event that draws the growth particles, <c>LevelEvent.PARTICLES_AND_SOUND_PLANT_GROWTH</c>.</summary>
    private const int PlantGrowthEvent = 1505;

    public override void Register() {
        AddEventHandler<PlayerUseItemOnBlockEvent>(e => {
            if (e.Result.ConsumesAction || e.Item.Type.Identifier != Item.BoneMeal.Identifier) {
                return;
            }

            if (GrowCrop(e.World, e.Position, e.Player, e.Hand)) {
                e.World.GetAudienceOf(e.Position).SendPacket(new ClientBoundWorldEventPacket {
                    Event = PlantGrowthEvent, Location = e.Position, Data = 15, DisableRelativeVolume = false
                });
                e.Result = InteractionResult.SuccessServer;
            }
        });
    }

    /// <summary>
    /// <c>BoneMealItem.growCrop</c>: a valid target always takes one bone meal, and the level's random
    /// decides whether it grows. A creative player keeps the item, as
    /// <c>ServerPlayerGameMode.useItemOn</c> puts the count back for them.
    /// </summary>
    public static bool GrowCrop(World world, Vec3<int> pos, Player? player, Hand hand) {
        IBlock state = world.GetBlock(pos);
        if (world.Server.BonemealRules.For(state, world) is not { } rule || !rule.IsValidBonemealTarget(state, world, pos)) {
            return false;
        }

        if (rule.IsBonemealSuccess(state, world, pos, world.Random)) {
            rule.PerformBonemeal(state, world, pos, world.Random);
        }

        if (player != null && player.GameMode != GameMode.Creative) {
            player.SetItemInHand(hand, player.GetItemInHand(hand).SubtractCount(1));
        }

        return true;
    }
}
