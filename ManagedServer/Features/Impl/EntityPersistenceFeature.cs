using System.Collections.Concurrent;
using ManagedServer.Entities.Persistence;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Worlds;
using ManagedServer.Worlds.Saving;
using Minecraft.Implementations.Storage;
using Minecraft.Schemas.Vec;
using NBT.Tags;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Keeps a world's entities in an <see cref="EntityChunkStore"/>: each chunk's are loaded when the chunk
/// loads, and every entity the <see cref="EntitySerialiser"/> saves is written under the chunk it stands
/// in whenever the world saves.
/// </summary>
/// <remarks>
/// World scoped, and saving rides on the world's own save, so whatever policy saves the world
/// (<see cref="AutosaveFeature"/>, <see cref="SaveOnShutdownFeature"/>) saves its entities in the same
/// pass. Only a save to the world's <see cref="World.Sink"/> writes them.
/// <p/>
/// <b>An entity is loaded once.</b> A chunk is never unloaded by the server, so its stored entities are
/// read the one time it loads and are in the world from then on; what a save writes for a chunk replaces
/// what was stored for it. A chunk whose stored entities have not been taken in yet is left as it is on
/// disk, and so is anything stored for a chunk that is not loaded, with whatever has wandered into it
/// added alongside.
/// <p/>
/// An entity that cannot be loaded, a type the <see cref="EntitySerialiser"/> cannot build or one whose
/// load throws, is kept as its stored compound and written back with its chunk on every save. Vanilla
/// discards it instead, which turns a type this build lacks into data lost from the save.
/// <p/>
/// Entities are read off the tick thread during an autosave, so a save is consistent per entity rather
/// than across the world, the same bargain the chunk save makes.
/// </remarks>
public class EntityPersistenceFeature(EntityChunkStore store, EntitySerialiser? serialiser = null) : ScopedFeature {
    private readonly ConcurrentQueue<(Vec2<int> Chunk, IReadOnlyList<CompoundTag> Entities)> _arrived = new();
    private readonly Lock _lock = new();

    /// <summary>Chunks whose stored entities are in the world, or which had none.</summary>
    private readonly HashSet<Vec2<int>> _taken = [];

    /// <summary>Chunks something is stored for, so a chunk that empties is deleted rather than left.</summary>
    private readonly HashSet<Vec2<int>> _stored = [];

    /// <summary>
    /// What was stored for a chunk that is not loaded before anything of this run was written over it,
    /// kept so a second save does not read back the first one's entities as stored ones.
    /// </summary>
    private readonly Dictionary<Vec2<int>, IReadOnlyList<CompoundTag>> _baseline = [];

    /// <summary>Stored compounds of a taken chunk that did not load, carried through every save as they are.</summary>
    private readonly Dictionary<Vec2<int>, List<CompoundTag>> _unloadable = [];

    private Action<Vec2<int>>? _onLoaded;
    private World? _world;

    public EntityChunkStore Store => store;

    public EntitySerialiser Serialiser => field ??= serialiser ?? new EntitySerialiser(Scope.Server.Registry);

    public override void Register() {
        World world = Scope as World ?? throw new InvalidOperationException(
            $"{nameof(EntityPersistenceFeature)} is world scoped: register it on a World, not on the server.");
        _world = world;

        _onLoaded = Read;
        world.ChunkLoaded += _onLoaded;
        foreach (Vec2<int> loaded in world.LoadedChunks()) {
            Read(loaded);
        }

        AddEventHandler<ServerTickEvent>(_ => TakeArrived(world));
        AddEventHandler<WorldSaveEvent>(Save);
    }

    public override void Unregister() {
        base.Unregister();

        if (_onLoaded != null && _world != null) {
            _world.ChunkLoaded -= _onLoaded;
            _onLoaded = null;
        }
    }

    /// <summary>
    /// Off the tick, on the thread that loaded the chunk: the read happens here and the entities are put
    /// into the world on the next tick.
    /// </summary>
    private void Read(Vec2<int> chunk) {
        lock (_lock) {
            if (_taken.Contains(chunk)) {
                return;
            }
        }

        IReadOnlyList<CompoundTag> entities;
        try {
            if (!store.TryRead(chunk, out entities)) {
                lock (_lock) {
                    _taken.Add(chunk);
                }

                return;
            }
        } catch (Exception e) when (e is IOException or InvalidDataException) {
            _world?.Server.HandleError(new InvalidDataException(
                $"The entities stored for chunk {chunk.X}, {chunk.Y} could not be read and are left where they are.", e));
            return;
        }

        lock (_lock) {
            _stored.Add(chunk);
        }

        _arrived.Enqueue((chunk, entities));
    }

    /// <summary>
    /// Puts arrived entities into the world, skipping any whose UUID is already in it: an entity that
    /// walked into a chunk before the chunk loaded was saved there and is still alive, and loading it again
    /// would be a second copy.
    /// </summary>
    private void TakeArrived(World world) {
        HashSet<Guid>? present = null;
        while (_arrived.TryDequeue(out (Vec2<int> Chunk, IReadOnlyList<CompoundTag> Entities) arrived)) {
            lock (_lock) {
                if (!_taken.Add(arrived.Chunk)) {
                    continue;
                }

                _baseline.Remove(arrived.Chunk);
            }

            present ??= [..world.Entities.GetEntities().Select(entity => entity.Uuid)];
            foreach (CompoundTag tag in arrived.Entities) {
                Entity? entity;
                try {
                    entity = Serialiser.Load(tag, world);
                } catch (Exception e) {
                    world.Server.HandleError(e);
                    entity = null;
                }

                if (entity == null) {
                    lock (_lock) {
                        (_unloadable.TryGetValue(arrived.Chunk, out List<CompoundTag>? kept) ? kept : _unloadable[arrived.Chunk] = []).Add(tag);
                    }

                    continue;
                }

                if (present.Add(entity.Uuid)) {
                    world.Spawn(entity);
                }
            }
        }
    }

    private void Save(WorldSaveEvent e) {
        World world = e.World;
        Dictionary<Vec2<int>, List<CompoundTag>> byChunk = [];

        foreach (Entity entity in world.Entities.GetEntities()) {
            if (!Serialiser.Saves(entity)) {
                continue;
            }

            Vec2<int> chunk = new((int)Math.Floor(entity.Position.X) >> 4, (int)Math.Floor(entity.Position.Z) >> 4);
            CompoundTag? tag;
            try {
                tag = Serialiser.Save(entity, world);
            } catch (Exception error) {
                e.Failures.Add(new ChunkSaveFailure(chunk, error));
                continue;
            }

            if (tag != null) {
                (byChunk.TryGetValue(chunk, out List<CompoundTag>? list) ? list : byChunk[chunk] = []).Add(tag);
            }
        }

        HashSet<Vec2<int>> write;
        lock (_lock) {
            write = [.._stored, ..byChunk.Keys, .._unloadable.Keys];
        }

        foreach (Vec2<int> chunk in write) {
            try {
                bool taken;
                lock (_lock) {
                    taken = _taken.Contains(chunk);
                }

                List<CompoundTag> entities = byChunk.GetValueOrDefault(chunk) ?? [];
                lock (_lock) {
                    if (_unloadable.TryGetValue(chunk, out List<CompoundTag>? kept)) {
                        entities.AddRange(kept);
                    }
                }

                if (!taken) {
                    // Loaded but not yet taken in: its stored entities are on their way to the world, and
                    // the file is what they are read from.
                    if (world.IsChunkLoaded(chunk)) {
                        continue;
                    }

                    entities.InsertRange(0, Baseline(chunk));
                }

                store.Write(chunk, entities);
                lock (_lock) {
                    if (entities.Count > 0) {
                        _stored.Add(chunk);
                    } else {
                        _stored.Remove(chunk);
                    }
                }
            } catch (Exception error) {
                e.Failures.Add(new ChunkSaveFailure(chunk, error));
            }
        }

        if (e.Options.Flush) {
            try {
                store.Flush();
            } catch (Exception error) {
                e.Failures.Add(new ChunkSaveFailure(null, error));
            }
        }
    }

    private IReadOnlyList<CompoundTag> Baseline(Vec2<int> chunk) {
        lock (_lock) {
            if (_baseline.TryGetValue(chunk, out IReadOnlyList<CompoundTag>? known)) {
                return known;
            }
        }

        IReadOnlyList<CompoundTag> stored = store.TryRead(chunk, out IReadOnlyList<CompoundTag> read) ? read : [];
        lock (_lock) {
            _baseline[chunk] = stored;
        }

        return stored;
    }
}
