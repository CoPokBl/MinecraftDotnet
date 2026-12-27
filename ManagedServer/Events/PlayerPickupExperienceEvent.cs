using ManagedServer.Entities.Types;
using ManagedServer.Events.Types;
using ManagedServer.Worlds;

namespace ManagedServer.Events;

/// <summary>
/// An experience orb is being absorbed by a player, before its points are added. What a listener leaves
/// in <see cref="Amount"/> is what the player gets, which is where Mending spends the orb on repairs.
/// Fired by <c>ExperiencePickupFeature</c>; without it nothing absorbs an orb, and a listener here is
/// simply never called.
/// </summary>
public class PlayerPickupExperienceEvent : IPlayerEvent {
    public required World World { get; init; }
    public required Player Player { get; init; }

    /// <summary>The orb, which is despawned once every listener has run.</summary>
    public required Entity Orb { get; init; }

    public required int Amount { get; set; }

    public Entity Entity {
        get => Player;
        init { }
    }
}
