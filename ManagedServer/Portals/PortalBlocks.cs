using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Features;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Portals;

/// <summary>
/// Which blocks are portals, and the per tick pass that finds the entities standing in them.
/// <p/>
/// Always present and, like <see cref="ManagedMinecraftServer.BlockPlacementRules"/>, <b>empty</b> until a
/// feature registers a portal block: with nothing registered the pass returns at once and no entity has
/// any portal state. Once something is registered, each tick runs vanilla's two steps for every entity,
/// in vanilla's order: <c>handlePortal</c> from the top of <c>baseTick</c>, acting on what the previous
/// tick found, then the inside block check from the end of the tick, which marks the entity as inside
/// for the next one.
/// </summary>
public sealed class PortalBlocks {
    private readonly ManagedMinecraftServer _server;
    private readonly List<Entry> _entries = [];
    private Dictionary<uint, Entry[]> _byState = [];

    private sealed record Entry(IPortalBlock Block, IFeatureScope? Scope);

    internal PortalBlocks(ManagedMinecraftServer server) {
        _server = server;
        server.Events.AddListener<ServerTickEvent>(_ => Tick());
    }

    public bool IsEmpty => _byState.Count == 0;

    /// <summary>
    /// Registers a portal block, for the whole server or for one world, and returns the action that takes
    /// it back off.
    /// </summary>
    public Action Add(IPortalBlock block, IFeatureScope? scope = null) {
        Entry entry = new(block, scope is ManagedMinecraftServer ? null : scope);
        lock (_entries) {
            _entries.Add(entry);
            Refresh();
        }

        return () => {
            lock (_entries) {
                if (_entries.Remove(entry)) {
                    Refresh();
                }
            }
        };
    }

    private void Refresh() {
        Dictionary<uint, List<Entry>> byState = [];
        foreach (Entry entry in _entries) {
            foreach ((uint stateId, IBlock state) in _server.Registry.Blocks.StatesByStateId) {
                if (state.Identifier != entry.Block.BlockId) {
                    continue;
                }

                if (!byState.TryGetValue(stateId, out List<Entry>? list)) {
                    byState[stateId] = list = [];
                }

                list.Add(entry);
            }
        }

        _byState = byState.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }

    private void Tick() {
        if (IsEmpty) {
            return;
        }

        // Taken up front so an entity carried into a world that is ticked later is not ticked twice.
        List<(World World, Entity Entity)> all = [];
        foreach (World world in _server.Worlds) {
            foreach (Entity entity in world.Entities.GetEntities()) {
                all.Add((world, entity));
            }
        }

        foreach ((World world, Entity entity) in all) {
            if (!ReferenceEquals(entity.World, world)) {
                continue;
            }

            EntityPortals.HandlePortal(world, entity);
            if (ReferenceEquals(entity.World, world)) {
                CheckInsideBlocks(world, entity);
            }
        }
    }

    /// <summary>
    /// <c>Entity.checkInsideBlocks</c> as far as a portal reads it: every cell the entity's box passes
    /// through between where it was last tick and where it is now, deflated by 1e-5 so a box resting
    /// against a cell does not count as inside it.
    /// <p/>
    /// The cells of a moving box are visited in the order of the box swept over the whole move, x fastest
    /// then y then z, where vanilla walks them from the trailing corner along the movement. For a box that
    /// did not move the two are the same walk. The order decides which cell becomes the entry position on
    /// the tick an entity first enters, and every cell of one rectangular portal measures the same
    /// rectangle, so it decides nothing a portal reads. A shaped cell is entered when the swept box meets
    /// the shape, where vanilla tests the box along the movement against it; they differ only for a move
    /// that clips the shape's corner diagonally.
    /// </summary>
    private void CheckInsideBlocks(World world, Entity entity) {
        Vec3<double> to = entity.Position;

        // Spectators have noPhysics, and isAffectedByBlocks is false for them.
        if (entity is Player { GameMode: GameMode.Spectator }) {
            return;
        }

        EntityPortalState state = EntityPortals.StateOf(entity);
        Vec3<double> from = state.LastPosition ?? to;
        state.LastPosition = to;

        Box target = new Box(entity.BoundingBox).Translate(to).Inflate(-1.0E-5);
        Box swept = target.MinMax(target.Translate(from - to));

        int minX = (int)Math.Floor(swept.MinX), maxX = (int)Math.Floor(swept.MaxX);
        int minY = Math.Max((int)Math.Floor(swept.MinY), world.MinY);
        int maxY = Math.Min((int)Math.Floor(swept.MaxY), world.MaxY - 1);
        int minZ = (int)Math.Floor(swept.MinZ), maxZ = (int)Math.Floor(swept.MaxZ);
        Dictionary<uint, Entry[]> byState = _byState;

        for (int z = minZ; z <= maxZ; z++) {
            for (int y = minY; y <= maxY; y++) {
                for (int x = minX; x <= maxX; x++) {
                    uint stateId = world.GetBlockStateIdOr(x, y, z, 0);
                    if (!byState.TryGetValue(stateId, out Entry[]? entries)) {
                        continue;
                    }

                    IPortalBlock? portal = InScope(entries, world);
                    if (portal is null) {
                        continue;
                    }

                    if (portal.InsideShape is { } shape && !swept.Intersects(shape.Translate(x, y, z))) {
                        continue;
                    }

                    if (!EntityPortals.CanUsePortal(entity) || !ReferenceEquals(entity.World, world)) {
                        return;
                    }

                    Vec3<int> pos = new(x, y, z);
                    portal.EntityInside(world, pos, world.GetBlock(pos), entity);
                }
            }
        }
    }

    /// <summary>The most recent registration in scope for this world, a world's own first.</summary>
    private static IPortalBlock? InScope(Entry[] entries, World world) {
        for (int i = entries.Length - 1; i >= 0; i--) {
            if (ReferenceEquals(entries[i].Scope, world)) {
                return entries[i].Block;
            }
        }

        for (int i = entries.Length - 1; i >= 0; i--) {
            if (entries[i].Scope is null) {
                return entries[i].Block;
            }
        }

        return null;
    }
}
