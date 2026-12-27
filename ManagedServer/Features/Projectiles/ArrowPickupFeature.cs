using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Projectiles;
using ManagedServer.Events;
using ManagedServer.Projectiles;
using ManagedServer.Worlds;
using Minecraft.Packets.Play.ClientBound;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace ManagedServer.Features.Projectiles;

/// <summary>
/// Walking over a stuck arrow picks it up, <c>Player.aiStep</c>'s <c>touch</c> and
/// <c>AbstractArrow.playerTouch</c>: every tick, any arrow in the player's box grown a block across and
/// half a block up and down that has stopped shaking and may be taken goes into the inventory, if it fits.
/// A trident only goes to whoever threw it, or to anyone when nobody did.
/// </summary>
public class ArrowPickupFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in e.Server.Worlds) {
                foreach (Player player in world.Players.Snapshot) {
                    Touch(world, player);
                }
            }
        });
    }

    private static void Touch(World world, Player player) {
        if (player.GameMode == GameMode.Spectator || !player.IsAlive) {
            return;
        }

        Box area = new Box(player.BoundingBox).Translate(player.Position).Inflate(1.0, 0.5, 1.0);
        foreach (Entity entity in world.Entities.GetEntitiesInBox(area)) {
            if (entity is not AbstractArrow arrow || arrow.IsRemoved) {
                continue;
            }

            if (arrow is ThrownTrident && arrow.Owner != null && arrow.Owner != player) {
                continue;
            }

            if (!arrow.CanBePickedUpBy(player)) {
                continue;
            }

            if (arrow.Pickup == AbstractArrow.PickupRule.Allowed) {
                ItemStack item = arrow.GetPickupItem();
                if (player.Inventory.AddItem(item, allOrNothing: true) != null) {
                    continue;
                }
            }

            player.SendToSelfAndViewers(new ClientBoundPickupItemPacket {
                CollectedEntityId = arrow.NetId,
                CollectorEntityId = player.NetId,
                PickupItemCount = 1
            });
            arrow.Discard();
        }
    }
}
