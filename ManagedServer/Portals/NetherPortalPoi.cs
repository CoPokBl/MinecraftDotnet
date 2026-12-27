using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Portals;

/// <summary>
/// Where a world's nether portal blocks are, the part of vanilla's <c>PoiManager</c> that
/// <c>PortalForcer.findClosestPortalPosition</c> reads.
/// <p/>
/// Kept from the writes that make and break portal blocks and from a scan of each chunk as it loads,
/// which together is <c>updatePOIOnBlockStateChange</c> and the consistency check a POI section runs
/// against its chunk. <b>It is not saved</b>, where vanilla's is: a portal in a chunk nobody has loaded
/// since the server started is not known until something loads that chunk, and a trip that would have
/// found it builds a second portal instead. A position here is only a candidate, as it is upstream,
/// and is checked against the block before it is used.
/// </summary>
public sealed class NetherPortalPoi {
    private readonly Dictionary<Vec2<int>, HashSet<Vec3<int>>> _byChunk = [];
    private readonly Lock _lock = new();
    private readonly HashSet<uint> _portalStates;

    public NetherPortalPoi(World world) {
        _portalStates = world.Server.Registry.Blocks.StatesByStateId
            .Where(pair => pair.Value.Identifier == Block.NetherPortal.Identifier)
            .Select(pair => pair.Key)
            .ToHashSet();
    }

    public bool IsPortal(IBlock block) => _portalStates.Contains(block.StateId);

    /// <summary>Replaces what is known about one chunk with what it holds now.</summary>
    public void ScanChunk(World world, Vec2<int> chunk) {
        List<Vec3<int>> found = world.FindStatesInChunk(chunk, _portalStates);
        lock (_lock) {
            if (found.Count == 0) {
                _byChunk.Remove(chunk);
            } else {
                _byChunk[chunk] = [..found];
            }
        }
    }

    public void BlockChanged(Vec3<int> pos, IBlock oldState, IBlock newState) {
        bool was = IsPortal(oldState), now = IsPortal(newState);
        if (was == now) {
            return;
        }

        Vec2<int> chunk = new(pos.X >> 4, pos.Z >> 4);
        lock (_lock) {
            if (now) {
                if (!_byChunk.TryGetValue(chunk, out HashSet<Vec3<int>>? set)) {
                    _byChunk[chunk] = set = [];
                }

                set.Add(pos);
            } else if (_byChunk.TryGetValue(chunk, out HashSet<Vec3<int>>? set)) {
                set.Remove(pos);
                if (set.Count == 0) {
                    _byChunk.Remove(chunk);
                }
            }
        }
    }

    /// <summary>
    /// <c>PoiManager.getInSquare</c>: every known portal block within <paramref name="radius"/> on both
    /// horizontal axes, any height. In vanilla's stream order as far as it is defined: the chunks of
    /// <c>ChunkPos.rangeClosed</c> x fastest then z, and inside a chunk by height, since vanilla's
    /// sections come out bottom first. Within one section vanilla's order is a hash set's, of records
    /// hashed by identity, so it has no order to copy and this one goes by y, z, x.
    /// </summary>
    public List<Vec3<int>> InSquare(Vec3<int> center, int radius) {
        int chunkRadius = (int)Math.Floor(radius / 16.0) + 1;
        int centerX = center.X >> 4, centerZ = center.Z >> 4;
        List<Vec3<int>> found = [];

        lock (_lock) {
            for (int cz = centerZ - chunkRadius; cz <= centerZ + chunkRadius; cz++) {
                for (int cx = centerX - chunkRadius; cx <= centerX + chunkRadius; cx++) {
                    if (!_byChunk.TryGetValue(new Vec2<int>(cx, cz), out HashSet<Vec3<int>>? set)) {
                        continue;
                    }

                    foreach (Vec3<int> pos in set.OrderBy(p => p.Y).ThenBy(p => p.Z).ThenBy(p => p.X)) {
                        if (Math.Abs(pos.X - center.X) <= radius && Math.Abs(pos.Z - center.Z) <= radius) {
                            found.Add(pos);
                        }
                    }
                }
            }
        }

        return found;
    }
}
