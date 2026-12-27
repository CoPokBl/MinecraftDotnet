using ManagedServer.Entities.Types;
using ManagedServer.Events.Types;
using ManagedServer.Worlds;
using NBT;

namespace ManagedServer.Events;

/// <summary>
/// An entity is being written to storage. <see cref="Data"/> already holds the keys
/// <c>EntitySerialiser</c> writes for every entity; a feature modelling something of its own (an
/// animal's age, a sheep's colour) adds its keys here, under vanilla's names where vanilla has one, and
/// reads them back from <see cref="EntityLoadEvent"/>.
/// </summary>
/// <remarks>
/// Raised on whatever thread is saving, which is not the tick thread during an autosave, so a handler
/// reads the entity and writes nothing to it.
/// </remarks>
public class EntitySaveEvent : IEntityEvent {
    public required Entity Entity { get; init; }
    public required World World { get; init; }
    public required IDictionary<string, INbtTag> Data { get; init; }
}
