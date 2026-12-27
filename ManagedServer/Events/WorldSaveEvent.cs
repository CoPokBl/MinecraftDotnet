using System.Collections.Concurrent;
using ManagedServer.Events.Types;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Saving;

namespace ManagedServer.Events;

/// <summary>
/// A world is saving to its own sink, after its chunks are written and before the sink is flushed.
/// What has a store of its own besides the terrain, the world's entities, saves from here, so it is
/// saved by every policy that saves the world.
/// </summary>
/// <remarks>
/// Raised synchronously on the saving thread, inside the world's save lock. A failure is added to
/// <see cref="Failures"/> rather than thrown, and lands in the save's report.
/// </remarks>
public class WorldSaveEvent : IWorldEvent {
    public required World World { get; init; }
    public required SaveOptions Options { get; init; }
    public required ConcurrentBag<ChunkSaveFailure> Failures { get; init; }
}
