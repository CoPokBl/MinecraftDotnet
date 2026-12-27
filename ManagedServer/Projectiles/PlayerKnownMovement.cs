using ManagedServer.Entities.Types;
using ManagedServer.Events;
using Minecraft;
using Minecraft.Implementations.Tags;
using Minecraft.Packets.Play.ServerBound;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Projectiles;

/// <summary>
/// <c>ServerPlayer.getKnownMovement</c>: how far the player's client said it moved in its last movement
/// packet, zeroed by a client tick that reported none. It is what a thrown projectile inherits from its
/// thrower, so it is the client's number rather than anything the server simulated.
/// </summary>
public static class PlayerKnownMovement {
    private static readonly Tag<Vec3<double>> MovementTag = new("managedserver:projectiles:known_movement");
    private static readonly Tag<bool> MovedThisTickTag = new("managedserver:projectiles:moved_this_tick");

    public static Vec3<double> Of(Player player) => player.GetTagOrDefault(MovementTag, Vec3<double>.Zero);

    /// <summary>The movement half, for a feature's <see cref="EntityMoveEvent"/> handler.</summary>
    public static void OnMove(EntityMoveEvent e) {
        if (e.Entity is not Player player) {
            return;
        }

        player.SetTag(MovementTag, e.NewPos - player.Position);
        player.SetTag(MovedThisTickTag, true);
    }

    /// <summary>The client tick half, for a feature's <see cref="PlayerPacketHandleEvent"/> handler.</summary>
    public static void OnPacket(PlayerPacketHandleEvent e) {
        if (e.Packet is not ServerBoundClientTickEndPacket) {
            return;
        }

        if (!e.Player.GetTagOrDefault(MovedThisTickTag, false)) {
            e.Player.SetTag(MovementTag, Vec3<double>.Zero);
        }

        e.Player.SetTag(MovedThisTickTag, false);
    }
}
