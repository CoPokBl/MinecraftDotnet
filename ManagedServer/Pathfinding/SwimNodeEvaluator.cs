using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace ManagedServer.Pathfinding;

/// <summary>
/// How a mob that only swims sees the world, vanilla's <c>SwimNodeEvaluator</c>. Every node is water
/// or, for a breaching mob, the air directly above water; nothing else is a node at all.
/// <p/>
/// The neighbour order is part of the result: the six of <c>Direction.values()</c> (down, up, north,
/// south, west, east) first, then a diagonal for each of <c>Plane.HORIZONTAL</c> (north, east, south,
/// west) with its clockwise neighbour, and only where both halves have a malus. A diagonal never moves
/// vertically.
/// </summary>
public class SwimNodeEvaluator(bool allowBreaching) : NodeEvaluator {
    private readonly Dictionary<long, PathType> _pathTypesByPos = [];

    /// <summary>Down, up, north, south, west, east: <c>Direction.values()</c>.</summary>
    private static readonly (int X, int Y, int Z)[] Directions = [(0, -1, 0), (0, 1, 0), (0, 0, -1), (0, 0, 1), (-1, 0, 0), (1, 0, 0)];

    /// <summary>
    /// <c>Plane.HORIZONTAL</c> as indices into <see cref="Directions"/>, each paired with its
    /// <c>getClockWise</c>: north with east, east with south, south with west, west with north.
    /// </summary>
    private static readonly (int Direction, int Clockwise)[] HorizontalPairs = [(2, 5), (5, 3), (3, 4), (4, 2)];

    private readonly Node?[] _byDirection = new Node?[6];

    public bool AllowBreaching => allowBreaching;

    public override void Prepare(World world, Mob mob) {
        base.Prepare(world, mob);
        _pathTypesByPos.Clear();
    }

    public override void Done() {
        base.Done();
        _pathTypesByPos.Clear();
    }

    /// <summary>The block holding the corner of the box, half a block up, with no type assigned.</summary>
    public override Node? GetStart() {
        double minX = Mob.Position.X + Mob.BoundingBox.Position.X;
        double minY = Mob.Position.Y + Mob.BoundingBox.Position.Y;
        double minZ = Mob.Position.Z + Mob.BoundingBox.Position.Z;
        return GetNode(Mth.Floor(minX), Mth.Floor(minY + 0.5), Mth.Floor(minZ));
    }

    public override PathTarget GetTarget(double x, double y, double z) {
        return GetTargetNodeAt(x, y, z);
    }

    public override int GetNeighbors(Node[] neighbors, Node from) {
        int count = 0;

        for (int i = 0; i < Directions.Length; i++) {
            (int dx, int dy, int dz) = Directions[i];
            Node? node = FindAcceptedNode(from.X + dx, from.Y + dy, from.Z + dz);
            _byDirection[i] = node;
            if (IsNodeValid(node)) {
                neighbors[count++] = node!;
            }
        }

        foreach ((int direction, int clockwise) in HorizontalPairs) {
            if (!HasMalus(_byDirection[direction]) || !HasMalus(_byDirection[clockwise])) {
                continue;
            }

            (int ax, _, int az) = Directions[direction];
            (int bx, _, int bz) = Directions[clockwise];
            Node? diagonal = FindAcceptedNode(from.X + ax + bx, from.Y, from.Z + az + bz);
            if (IsNodeValid(diagonal)) {
                neighbors[count++] = diagonal!;
            }
        }

        return count;
    }

    protected virtual bool IsNodeValid(Node? node) {
        return node != null && !node.Closed;
    }

    private static bool HasMalus(Node? node) {
        return node != null && node.CostMalus >= 0.0f;
    }

    /// <summary>
    /// <c>findAcceptedNode</c>. A breach node out of water costs eight more than its malus, so a dolphin
    /// leaves the water only when it has to.
    /// </summary>
    protected virtual Node? FindAcceptedNode(int x, int y, int z) {
        PathType type = GetCachedBlockType(x, y, z);
        if (!((allowBreaching && type == PathType.Breach) || type == PathType.Water)) {
            return null;
        }

        float cost = Mob.GetPathfindingMalus(type);
        if (cost < 0.0f) {
            return null;
        }

        Node best = GetNode(x, y, z);
        best.Type = type;
        best.CostMalus = Math.Max(best.CostMalus, cost);
        if (Context.GetBlock(x, y, z).Fluid is null) {
            best.CostMalus += 8.0f;
        }

        return best;
    }

    protected PathType GetCachedBlockType(int x, int y, int z) {
        long key = ((long)x & 0x3FFFFFF) << 38 | ((long)z & 0x3FFFFFF) << 12 | ((long)y & 0xFFF);
        if (_pathTypesByPos.TryGetValue(key, out PathType cached)) {
            return cached;
        }

        PathType computed = GetPathType(Context, x, y, z);
        _pathTypesByPos[key] = computed;
        return computed;
    }

    public override PathType GetPathType(PathfindingContext context, int x, int y, int z) {
        return GetPathTypeOfMob(context, x, y, z, Mob);
    }

    /// <summary>
    /// <c>getPathTypeOfMob</c>. Every block the mob would fill has to be water, and the first one that
    /// is air over something a swimmer could path through makes the whole position a breach. The final
    /// test reads the <b>last</b> block of the loop, the far top corner, not the one asked about: the
    /// mutable position is left there when the loop ends.
    /// </summary>
    public override PathType GetPathTypeOfMob(PathfindingContext context, int x, int y, int z, Mob mob) {
        int lastX = x, lastY = y, lastZ = z;
        for (int xx = x; xx < x + EntityWidth; xx++) {
            for (int yy = y; yy < y + EntityHeight; yy++) {
                for (int zz = z; zz < z + EntityDepth; zz++) {
                    lastX = xx;
                    lastY = yy;
                    lastZ = zz;
                    IBlock block = context.GetBlock(xx, yy, zz);
                    Identifier? fluid = block.Fluid;
                    if (fluid is null && context.GetBlock(xx, yy - 1, zz).PathfindableWater && block.Air) {
                        return PathType.Breach;
                    }

                    if (!IsWater(fluid)) {
                        return PathType.Blocked;
                    }
                }
            }
        }

        return context.GetBlock(lastX, lastY, lastZ).PathfindableWater ? PathType.Water : PathType.Blocked;
    }

    /// <summary><c>FluidTags.WATER</c>: the source and the flowing form.</summary>
    private static bool IsWater(Identifier? fluid) {
        return fluid is { } id && (id.Equals("minecraft:water") || id.Equals("minecraft:flowing_water"));
    }
}
