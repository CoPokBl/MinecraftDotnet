using ManagedServer.Entities.Types;
using ManagedServer.Events.Types;
using ManagedServer.Worlds;
using NBT.Tags;

namespace ManagedServer.Events;

/// <summary>
/// An entity has been read back from storage and is about to enter <see cref="World"/>: the keys
/// <c>EntitySerialiser</c> owns are already applied, and a feature applies its own from
/// <see cref="Data"/>, the entity's whole saved compound.
/// </summary>
/// <remarks>
/// Raised before the entity is spawned, so whatever a handler sets is in place by the time
/// <see cref="EntitySpawnEvent"/> runs and the entity is first sent to anyone.
/// </remarks>
public class EntityLoadEvent : IEntityEvent {
    public required Entity Entity { get; init; }
    public required World World { get; init; }
    public required CompoundTag Data { get; init; }
}
