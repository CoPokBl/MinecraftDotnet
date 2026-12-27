using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Projectiles;
using Minecraft.Data.Generated;
using Minecraft.Packets.Play.ServerBound;
using Minecraft.Schemas;
using Minecraft.Schemas.Items;

namespace ManagedServer.Features.Projectiles;

/// <summary>
/// A player's bow, <c>BowItem.use</c> and <c>releaseUsing</c>: a right click with arrows to hand (or in
/// creative) starts the draw, letting go fires with the power of however long it was held. The arrows
/// fly once <see cref="ProjectilesFeature"/> is registered too.
/// </summary>
public class BowFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityMoveEvent>(PlayerKnownMovement.OnMove);

        AddEventHandler<PlayerPacketHandleEvent>(e => {
            PlayerKnownMovement.OnPacket(e);
            Player player = e.Player;
            if (player.GameMode == GameMode.Spectator) {
                return;
            }

            switch (e.Packet) {
                case ServerBoundUseItemPacket use when IsBow(player.GetItemInHand(use.UsedHand)): {
                    bool hasAmmo = !ProjectileWeapons.FindPlayerAmmo(player).Stack.IsAir();
                    if (hasAmmo) {
                        player.StartUsingItem(use.UsedHand);
                    }

                    break;
                }

                case ServerBoundPlayerActionPacket { ActionStatus: ServerBoundPlayerActionPacket.Status.UpdateHeldItem }
                    when player.IsUsingItem && IsBow(player.UseItem): {
                    Hand hand = player.UsedItemHand;
                    int held = player.TicksUsingItem;
                    player.StopUsingItem();
                    ProjectileWeapons.ReleaseBow(player, hand, held);
                    break;
                }
            }
        });
    }

    private static bool IsBow(ItemStack stack) => stack.Type.Identifier == Item.Bow.Identifier;
}
