using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking;

/// <summary>
/// <c>LevelTicks&lt;Block&gt;</c> with its per chunk <c>LevelChunkTicks</c>: the block ticks a world has
/// scheduled, and the order they run in.
/// </summary>
/// <remarks>
/// A tick is keyed by position and <b>block</b>, not state, as <c>ScheduledTick.UNIQUE_TICK_HASH</c> is, so
/// scheduling the same block at the same position twice keeps the first and its delay. Due ticks run by
/// priority and then by the order they were scheduled in (<c>INTRA_TICK_DRAIN_ORDER</c>), merged across
/// chunks the way <c>drainContainers</c> merges them; a tick left over from an earlier game tick, because
/// its chunk was not ticking or the cap was reached, sorts by its own trigger tick inside its chunk.
/// <p/>
/// Vanilla keeps a container only for a loaded chunk and drops a tick scheduled anywhere else. Here a
/// container is made on demand and outlives its chunk being unloaded, so a tick waits rather than being
/// lost; it runs once its chunk ticks again. Ticks are not written to a saved chunk.
/// </remarks>
public sealed class BlockTicks {
    /// <summary><c>ScheduledTick</c>. <see cref="Type"/> is the block's identifier, which is what a tick is for.</summary>
    public readonly record struct ScheduledTick(Identifier Type, Vec3<int> Pos, long TriggerTick,
        TickPriority Priority, long SubTickOrder);

    /// <summary><c>ScheduledTick.DRAIN_ORDER</c>, a chunk's own queue.</summary>
    private static readonly Comparer<ScheduledTick> DrainOrder = Comparer<ScheduledTick>.Create((a, b) => {
        int compare = a.TriggerTick.CompareTo(b.TriggerTick);
        if (compare != 0) {
            return compare;
        }

        compare = ((int)a.Priority).CompareTo((int)b.Priority);
        return compare != 0 ? compare : a.SubTickOrder.CompareTo(b.SubTickOrder);
    });

    /// <summary><c>ScheduledTick.INTRA_TICK_DRAIN_ORDER</c>, between chunks.</summary>
    private static readonly Comparer<ScheduledTick> IntraTickDrainOrder = Comparer<ScheduledTick>.Create((a, b) => {
        int compare = ((int)a.Priority).CompareTo((int)b.Priority);
        return compare != 0 ? compare : a.SubTickOrder.CompareTo(b.SubTickOrder);
    });

    private sealed class ChunkTicks {
        public readonly PriorityQueue<ScheduledTick, ScheduledTick> Queue = new(DrainOrder);
        public readonly HashSet<(Vec3<int> Pos, Identifier Type)> PerPosition = [];

        public ScheduledTick? Peek() => Queue.TryPeek(out ScheduledTick tick, out _) ? tick : null;

        public ScheduledTick Poll() {
            ScheduledTick tick = Queue.Dequeue();
            PerPosition.Remove((tick.Pos, tick.Type));
            return tick;
        }
    }

    private readonly Dictionary<Vec2<int>, ChunkTicks> _containers = [];
    private readonly Dictionary<Vec2<int>, long> _nextTickForContainer = [];
    private readonly List<ScheduledTick> _toRunThisTick = [];
    private readonly Lock _lock = new();
    private long _subTickCount;

    /// <summary>Every tick waiting, in every chunk.</summary>
    public int Count {
        get {
            lock (_lock) {
                return _containers.Values.Sum(container => container.Queue.Count);
            }
        }
    }

    /// <summary>
    /// <c>LevelAccessor.createTick</c> then <c>schedule</c>: due <paramref name="delay"/> ticks after
    /// <paramref name="gameTime"/>. A second tick for the same block at the same position is ignored
    /// while the first is waiting.
    /// </summary>
    public void Schedule(Vec3<int> pos, Identifier type, long gameTime, int delay, TickPriority priority) {
        lock (_lock) {
            ScheduledTick tick = new(type, pos, gameTime + delay, priority, _subTickCount++);
            Vec2<int> chunk = ChunkOf(pos);
            if (!_containers.TryGetValue(chunk, out ChunkTicks? container)) {
                container = new ChunkTicks();
                _containers[chunk] = container;
            }

            if (!container.PerPosition.Add((pos, type))) {
                return;
            }

            container.Queue.Enqueue(tick, tick);

            // LevelTicks.chunkScheduleUpdater: only a new head moves the chunk's next trigger.
            if (container.Peek() is { } head && head == tick) {
                _nextTickForContainer[chunk] = tick.TriggerTick;
            }
        }
    }

    /// <summary><c>hasScheduledTick</c>.</summary>
    public bool HasScheduledTick(Vec3<int> pos, Identifier type) {
        lock (_lock) {
            return _containers.TryGetValue(ChunkOf(pos), out ChunkTicks? container)
                   && container.PerPosition.Contains((pos, type));
        }
    }

    /// <summary>
    /// <c>LevelTicks.tick</c>: collects up to <paramref name="maxTicks"/> due ticks from the chunks
    /// <paramref name="isTicking"/> admits and hands each to <paramref name="run"/>, in order. The ticks
    /// run outside the lock, so one may schedule another; a tick scheduled while they run waits for the
    /// next call even if it is already due.
    /// </summary>
    public void Tick(long currentTick, int maxTicks, Func<Vec2<int>, bool> isTicking,
        Action<Vec3<int>, Identifier> run) {
        ScheduledTick[] collected;
        lock (_lock) {
            PriorityQueue<ChunkTicks, ScheduledTick> containersToTick = new(IntraTickDrainOrder);
            SortContainersToTick(currentTick, isTicking, containersToTick);
            DrainContainers(currentTick, maxTicks, containersToTick);

            // rescheduleLeftoverContainers
            while (containersToTick.TryDequeue(out ChunkTicks? leftover, out _)) {
                if (leftover.Peek() is { } next) {
                    _nextTickForContainer[ChunkOf(next.Pos)] = next.TriggerTick;
                }
            }

            collected = _toRunThisTick.ToArray();
            _toRunThisTick.Clear();
        }

        foreach (ScheduledTick tick in collected) {
            run(tick.Pos, tick.Type);
        }
    }

    private void SortContainersToTick(long currentTick, Func<Vec2<int>, bool> isTicking,
        PriorityQueue<ChunkTicks, ScheduledTick> containersToTick) {
        List<Vec2<int>>? remove = null;
        List<(Vec2<int>, long)>? update = null;

        foreach ((Vec2<int> chunk, long nextTick) in _nextTickForContainer) {
            if (nextTick > currentTick) {
                continue;
            }

            if (!_containers.TryGetValue(chunk, out ChunkTicks? container) || container.Peek() is not { } head) {
                (remove ??= []).Add(chunk);
            } else if (head.TriggerTick > currentTick) {
                (update ??= []).Add((chunk, head.TriggerTick));
            } else if (isTicking(chunk)) {
                (remove ??= []).Add(chunk);
                containersToTick.Enqueue(container, head);
            }
        }

        if (remove != null) {
            foreach (Vec2<int> chunk in remove) {
                _nextTickForContainer.Remove(chunk);
            }
        }

        if (update != null) {
            foreach ((Vec2<int> chunk, long next) in update) {
                _nextTickForContainer[chunk] = next;
            }
        }
    }

    private void DrainContainers(long currentTick, int maxTicks,
        PriorityQueue<ChunkTicks, ScheduledTick> containersToTick) {
        while (_toRunThisTick.Count < maxTicks && containersToTick.TryDequeue(out ChunkTicks? top, out _)) {
            _toRunThisTick.Add(top.Poll());
            DrainFromCurrentContainer(containersToTick, top, currentTick, maxTicks);

            if (top.Peek() is { } next) {
                if (next.TriggerTick <= currentTick && _toRunThisTick.Count < maxTicks) {
                    containersToTick.Enqueue(top, next);
                } else {
                    _nextTickForContainer[ChunkOf(next.Pos)] = next.TriggerTick;
                }
            }
        }
    }

    private void DrainFromCurrentContainer(PriorityQueue<ChunkTicks, ScheduledTick> containersToTick,
        ChunkTicks current, long currentTick, int maxTicks) {
        ScheduledTick? fromNext = containersToTick.TryPeek(out ChunkTicks? nextBest, out _)
            ? nextBest.Peek()
            : null;

        while (_toRunThisTick.Count < maxTicks) {
            if (current.Peek() is not { } fromCurrent || fromCurrent.TriggerTick > currentTick
                || (fromNext is { } other && IntraTickDrainOrder.Compare(fromCurrent, other) > 0)) {
                break;
            }

            _toRunThisTick.Add(current.Poll());
        }
    }

    private static Vec2<int> ChunkOf(Vec3<int> pos) => new(pos.X >> 4, pos.Z >> 4);
}
