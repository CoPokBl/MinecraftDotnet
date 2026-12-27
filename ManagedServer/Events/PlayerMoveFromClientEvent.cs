using ManagedServer.Entities.Types;
using ManagedServer.Events.Attributes;
using ManagedServer.Events.Types;
using ManagedServer.Worlds;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Events;

/// <summary>
/// Called after a movement the player's own client reported has been applied, which is the tail of
/// vanilla's <c>ServerGamePacketListenerImpl.handlePlayerPositionChange</c> and where it awards the
/// movement statistics. A teleport the server makes, or the move that acknowledges one, is not reported.
/// </summary>
[BuiltinEvent]
public class PlayerMoveFromClientEvent : IPlayerEvent {
    public required Player Player { get; init; }

    public required Vec3<double> From { get; init; }

    public required Vec3<double> To { get; init; }

    /// <summary>
    /// Whether the server had the player on the ground before this packet. Vanilla's jump test is this
    /// being true while the packet says otherwise and the player rose.
    /// </summary>
    public required bool WasOnGround { get; init; }

    /// <summary>What the packet said, which <see cref="Entity.OnGround"/> now holds.</summary>
    public required bool OnGround { get; init; }

    public required World World { get; init; }

    public Entity Entity {
        get => Player;
        init { }
    }
}
