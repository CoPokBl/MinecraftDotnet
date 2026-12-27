using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ticking;

/// <summary>
/// A world's block ticks: the scheduled ones (<c>ServerLevel.blockTicks</c>) and the random ones
/// (<c>ServerLevel.tickChunk</c>), driven from the world's own tick in that order, as
/// <c>ServerLevel.tick</c> runs <c>blockTicks</c> before <c>chunkSource.tick</c>.
/// <p/>
/// Inert while <see cref="ManagedMinecraftServer.BlockTickRules"/> is empty: nothing is scheduled, no
/// chunk is walked and no random value is drawn. What a tick does is entirely the registered rule's, so
/// a server that wants crops and not leaf decay registers one and not the other. <see cref="Enabled"/>
/// turns the whole thing off for a world that has rules and wants its blocks left alone.
/// <p/>
/// Which chunks tick is vanilla's simulation distance: a chunk within <see cref="SimulationDistance"/>
/// chunks of a player in this world, on either axis, once it and the eight around it are loaded. Vanilla
/// asks the same of a ticking chunk's neighbours, and it is also what keeps a growth rule's light query
/// from relighting a chunk on the tick thread every time another neighbour arrives. Vanilla's forced
/// chunks have no counterpart here.
/// </summary>
public sealed class BlockTicking {
    /// <summary><c>ServerLevel.tick</c>'s literal cap on the scheduled ticks run in one game tick.</summary>
    public const int MaxScheduledTicksPerTick = 65536;

    private readonly World _world;

    /// <summary><c>Level.randValue</c>, the generator <c>getBlockRandomPos</c> steps.</summary>
    private int _randValue = Random.Shared.Next();

    /// <summary>Which states a random tick reaches, built from the rules at <see cref="_ticksVersion"/>.</summary>
    private sbyte[] _randomlyTicked = [];
    private int _ticksVersion = -1;

    private readonly HashSet<Vec2<int>> _tickingChunks = [];
    private readonly Func<Vec2<int>, bool> _isTicking;

    internal BlockTicking(World world) {
        _world = world;
        _isTicking = _tickingChunks.Contains;
    }

    /// <summary>The scheduled ticks waiting.</summary>
    public BlockTicks Scheduled { get; } = new();

    /// <summary>Whether this world runs block ticks at all.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// The <c>random_tick_speed</c> game rule: how many positions each ticking section is given a random
    /// tick at per game tick. Vanilla's default is 3; zero stops random ticks and leaves scheduled ones.
    /// </summary>
    public int RandomTickSpeed { get; set; } = 3;

    /// <summary>The <c>simulation-distance</c> server property, in chunks. Vanilla's default is 10.</summary>
    public int SimulationDistance { get; set; } = 10;

    private BlockClassRules<IBlockTickRule> Rules => _world.Server.BlockTickRules;

    /// <summary>
    /// <c>ScheduledTickAccess.scheduleTick</c>. Dropped when nothing could run it: no rule speaks for the
    /// block, or the world's ticks are off.
    /// </summary>
    public void Schedule(Vec3<int> pos, IBlock block, int delay, TickPriority priority = TickPriority.Normal) {
        if (!Enabled || Rules.IsEmpty || Rules.For(block, _world) is null) {
            return;
        }

        Scheduled.Schedule(pos, block.Identifier, GameTime, delay, priority);
    }

    /// <summary><c>hasScheduledTick</c>.</summary>
    public bool HasScheduledTick(Vec3<int> pos, IBlock block) => Scheduled.HasScheduledTick(pos, block.Identifier);

    private long GameTime => (long)_world.Server.CurrentTick;

    internal void Tick() {
        if (!Enabled || Rules.IsEmpty) {
            return;
        }

        CollectTickingChunks();
        Scheduled.Tick(GameTime, MaxScheduledTicksPerTick, _isTicking, RunScheduled);

        int speed = RandomTickSpeed;
        if (speed <= 0) {
            return;
        }

        foreach (Vec2<int> chunk in _tickingChunks) {
            TickChunk(chunk, speed);
        }
    }

    /// <summary><c>ServerLevel.tickBlock</c>: only if the block is still the one the tick was for.</summary>
    private void RunScheduled(Vec3<int> pos, Identifier type) {
        if (!_world.IsInBounds(pos) || !_world.IsBlockLoaded(pos)) {
            return;
        }

        IBlock state = _world.GetBlock(pos);
        if (state.Identifier != type) {
            return;
        }

        Rules.For(state, _world)?.Tick(state, _world, pos, _world.Random);
    }

    private void CollectTickingChunks() {
        _tickingChunks.Clear();
        int distance = SimulationDistance;
        foreach (Player player in _world.Players.Snapshot) {
            Vec2<int> centre = World.GetChunkPos(player.Position);
            for (int dx = -distance; dx <= distance; dx++) {
                for (int dz = -distance; dz <= distance; dz++) {
                    Vec2<int> chunk = new(centre.X + dx, centre.Y + dz);
                    if (_world.NeighbourhoodLoaded(chunk)) {
                        _tickingChunks.Add(chunk);
                    }
                }
            }
        }
    }

    /// <summary>
    /// The random tick half of <c>ServerLevel.tickChunk</c>.
    /// </summary>
    /// <remarks>
    /// The ice and snow half before it is not here, and neither is the fluid random tick inside the
    /// loop: both are behaviours of their own (freezing and lava lighting fires) rather than block ticks.
    /// The ice and snow half draws <c>random.nextInt(48)</c> per speed per chunk from the level's random,
    /// so leaving it out changes which numbers the rules draw and not how they are distributed.
    /// <p/>
    /// A section is skipped when it holds one state and nothing ticks that state, which is the case
    /// vanilla's <c>isRandomlyTicking</c> section count exists to skip. A mixed section with nothing
    /// ticking in it still has its positions drawn here; that steps the position generator further than
    /// vanilla would and lands nowhere, so it costs time rather than changing any outcome.
    /// </remarks>
    private void TickChunk(Vec2<int> chunkPos, int speed) {
        ChunkData? chunk = _world.LoadedChunk(chunkPos);
        if (chunk == null) {
            return;
        }

        int minX = chunkPos.X * 16;
        int minZ = chunkPos.Y * 16;
        ChunkSection[] sections = chunk.Sections;

        for (int index = 0; index < sections.Length; index++) {
            ChunkSection section = sections[index];
            if (section.UniformState is { } uniform && !IsRandomlyTicked(uniform)) {
                continue;
            }

            int minY = _world.MinY + index * 16;
            for (int i = 0; i < speed; i++) {
                Vec3<int> pos = GetBlockRandomPos(minX, minY, minZ, 15);
                uint stateId = section.GetBlock(pos.X - minX, pos.Y - minY, pos.Z - minZ);
                if (!IsRandomlyTicked(stateId)) {
                    continue;
                }

                IBlock state = _world.Server.Registry.Blocks.GetByStateId(stateId);
                Rules.For(state, _world)?.RandomTick(state, _world, pos, _world.Random);
            }
        }
    }

    /// <summary><c>Level.getBlockRandomPos</c>, a linear congruential step rather than a draw from a random.</summary>
    private Vec3<int> GetBlockRandomPos(int x, int y, int z, int yMask) {
        _randValue = _randValue * 3 + 1013904223;
        int value = _randValue >> 2;
        return new Vec3<int>(x + (value & 15), y + ((value >> 16) & yMask), z + ((value >> 8) & 15));
    }

    /// <summary>
    /// <c>BlockState.isRandomlyTicking</c>, which the generated data carries per state, and a rule to
    /// run it.
    /// </summary>
    private bool IsRandomlyTicked(uint stateId) {
        if (_ticksVersion != Rules.Version) {
            _randomlyTicked = new sbyte[_world.Server.Registry.Blocks.StatesCount];
            _ticksVersion = Rules.Version;
        }

        if (stateId >= _randomlyTicked.Length) {
            return false;
        }

        sbyte known = _randomlyTicked[stateId];
        if (known != 0) {
            return known > 0;
        }

        IBlock state = _world.Server.Registry.Blocks.GetByStateId(stateId);
        bool ticked = state.RandomlyTicking && Rules.For(state, _world) is not null;
        _randomlyTicked[stateId] = ticked ? (sbyte)1 : (sbyte)-1;
        return ticked;
    }
}
