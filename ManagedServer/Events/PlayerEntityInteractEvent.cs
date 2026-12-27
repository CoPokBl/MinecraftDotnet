using ManagedServer.Entities.Types;
using ManagedServer.Events.Types;
using ManagedServer.Interaction;
using ManagedServer.Worlds;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Events;

/// <summary>
/// A right click on an entity, vanilla's <c>Player.interactOn</c>. Every interaction an entity answers
/// (feeding, milking, shearing) is a listener here, and vanilla runs at most one, so a listener should
/// start with <c>if (e.Result.ConsumesAction) return;</c> as <see cref="PlayerUseItemOnBlockEvent"/>'s do.
/// </summary>
public class PlayerEntityInteractEvent : IPlayerEvent {
    public required Entity Target;
    public required Player Player { get; init; }
    public required World World { get; init; }
    public required Vec3<double> TargetLocation;
    public required Hand UsedHand;
    public required bool SneakPressed;

    /// <summary>
    /// Starts at <c>Pass</c>. A <c>SuccessServer</c> answer swings the player's arm for everyone,
    /// themselves included, as <c>handleInteract</c> does; the other successes were predicted.
    /// </summary>
    public InteractionResult Result { get; set; } = InteractionResult.Pass;

    public Entity Entity {
        get => Player;
        init { }
    }
}
