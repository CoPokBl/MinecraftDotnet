using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events.Types;
using ManagedServer.Worlds;

namespace ManagedServer.Events;

/// <summary>
/// <see cref="Enderman.Damage"/>'s two halves of vanilla's <c>Enderman.hurtServer</c>: raised once
/// before the hit is judged, whether or not it will get past the invulnerable window, and once after.
/// <c>EndermanTeleportFeature</c> dodges a projectile in the first and rolls its teleport in the second.
/// </summary>
public class EndermanHurtEvent : IEntityEvent {
    public enum Phase {
        Before,
        After
    }

    public required Enderman Enderman { get; init; }
    public required World World { get; init; }
    public required DamageSource Source { get; init; }
    public required Phase Stage { get; init; }

    /// <summary>Set in <see cref="Phase.Before"/> to throw the hit away, as a teleport out of its way does.</summary>
    public bool Dodged { get; set; }

    public Entity Entity {
        get => Enderman;
        init { }
    }
}
