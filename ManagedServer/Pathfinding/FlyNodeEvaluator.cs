using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Physics;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Pathfinding;

/// <summary>
/// How a flying mob sees the world, vanilla's <c>FlyNodeEvaluator</c>. Open air is a node, so the graph
/// is the full 26 neighbourhood, each diagonal admitted only where every cardinal and edge node it cuts
/// past has a malus.
/// <p/>
/// It is a <see cref="WalkNodeEvaluator"/> for the mob sized classification (<c>getPathTypeOfMob</c> and
/// the box scan are inherited) with its own per block rule: air over solid ground is walkable, air over
/// air is open, and a fence below counts only when the mob is not standing on it.
/// </summary>
public class FlyNodeEvaluator : WalkNodeEvaluator {
    private const float SmallMobSize = 1.0f;
    private const float SmallMobInflatedStartNodeBoundingBox = 1.1f;
    private const int MaxStartNodeCandidates = 10;

    /// <summary>Vanilla calls <c>onPathfindingStart</c> here as well as in the walk evaluator it extends.</summary>
    public override void Prepare(World world, Mob mob) {
        base.Prepare(world, mob);
        mob.OnPathfindingStart();
    }

    public override void Done() {
        Mob.OnPathfindingDone();
        base.Done();
    }

    public override Node? GetStart() {
        int startY;
        if (CanFloat && Mob.IsInWater) {
            startY = Mth.Floor(Mob.Position.Y);
            int bx = Mth.Floor(Mob.Position.X), bz = Mth.Floor(Mob.Position.Z);
            while (Context.GetBlock(bx, startY, bz).Identifier.Equals("minecraft:water")) {
                startY++;
            }
        }
        else {
            startY = Mth.Floor(Mob.Position.Y + 0.5);
        }

        int startX = Mth.Floor(Mob.Position.X), startZ = Mth.Floor(Mob.Position.Z);
        if (!CanStartAt(startX, startY, startZ)) {
            foreach (Vec3<int> candidate in StartNodeCandidates()) {
                if (CanStartAt(candidate.X, candidate.Y, candidate.Z)) {
                    return GetStartNode(candidate.X, candidate.Y, candidate.Z);
                }
            }
        }

        return GetStartNode(startX, startY, startZ);
    }

    /// <summary>Unlike walking, open air is a fine place to start.</summary>
    protected override bool CanStartAt(int x, int y, int z) {
        return Mob.GetPathfindingMalus(GetCachedPathType(x, y, z)) >= 0.0f;
    }

    /// <summary>
    /// <c>iteratePathfindingStartNodeCandidatePositions</c>. A mob whose box averages a block or more
    /// tries its four corners at its block y, not at the start y; a smaller one tries up to ten random
    /// blocks of its box grown to 1.1, drawn lazily, so the draws stop at the first that works.
    /// </summary>
    private IEnumerable<Vec3<int>> StartNodeCandidates() {
        Box box = new Box(Mob.BoundingBox).Translate(Mob.Position);
        double xs = box.MaxX - box.MinX, ys = box.MaxY - box.MinY, zs = box.MaxZ - box.MinZ;
        int blockY = Mth.Floor(Mob.Position.Y);

        if ((xs + ys + zs) / 3.0 >= SmallMobSize) {
            yield return new Vec3<int>(Mth.Floor(box.MinX), blockY, Mth.Floor(box.MinZ));
            yield return new Vec3<int>(Mth.Floor(box.MinX), blockY, Mth.Floor(box.MaxZ));
            yield return new Vec3<int>(Mth.Floor(box.MaxX), blockY, Mth.Floor(box.MinZ));
            yield return new Vec3<int>(Mth.Floor(box.MaxX), blockY, Mth.Floor(box.MaxZ));
            yield break;
        }

        double zPadding = Math.Max(0.0, SmallMobInflatedStartNodeBoundingBox - zs);
        double xPadding = Math.Max(0.0, SmallMobInflatedStartNodeBoundingBox - xs);
        double yPadding = Math.Max(0.0, SmallMobInflatedStartNodeBoundingBox - ys);
        int minX = Mth.Floor(box.MinX - xPadding), minY = Mth.Floor(box.MinY - yPadding), minZ = Mth.Floor(box.MinZ - zPadding);
        int maxX = Mth.Floor(box.MaxX + xPadding), maxY = Mth.Floor(box.MaxY + yPadding), maxZ = Mth.Floor(box.MaxZ + zPadding);
        int width = maxX - minX + 1, height = maxY - minY + 1, depth = maxZ - minZ + 1;

        // BlockPos.randomBetweenClosed: three draws per candidate, x, y, z.
        for (int i = 0; i < MaxStartNodeCandidates; i++) {
            int x = minX + Mob.Random.NextInt(width);
            int y = minY + Mob.Random.NextInt(height);
            int z = minZ + Mob.Random.NextInt(depth);
            yield return new Vec3<int>(x, y, z);
        }
    }

    public override PathTarget GetTarget(double x, double y, double z) {
        return GetTargetNodeAt(x, y, z);
    }

    public override int GetNeighbors(Node[] neighbors, Node pos) {
        int count = 0;
        int x = pos.X, y = pos.Y, z = pos.Z;

        Node? south = FindAcceptedNode(x, y, z + 1);
        if (IsOpen(south)) neighbors[count++] = south!;
        Node? west = FindAcceptedNode(x - 1, y, z);
        if (IsOpen(west)) neighbors[count++] = west!;
        Node? east = FindAcceptedNode(x + 1, y, z);
        if (IsOpen(east)) neighbors[count++] = east!;
        Node? north = FindAcceptedNode(x, y, z - 1);
        if (IsOpen(north)) neighbors[count++] = north!;
        Node? up = FindAcceptedNode(x, y + 1, z);
        if (IsOpen(up)) neighbors[count++] = up!;
        Node? down = FindAcceptedNode(x, y - 1, z);
        if (IsOpen(down)) neighbors[count++] = down!;

        Node? southUp = FindAcceptedNode(x, y + 1, z + 1);
        if (IsOpen(southUp) && HasMalus(south) && HasMalus(up)) neighbors[count++] = southUp!;
        Node? westUp = FindAcceptedNode(x - 1, y + 1, z);
        if (IsOpen(westUp) && HasMalus(west) && HasMalus(up)) neighbors[count++] = westUp!;
        Node? eastUp = FindAcceptedNode(x + 1, y + 1, z);
        if (IsOpen(eastUp) && HasMalus(east) && HasMalus(up)) neighbors[count++] = eastUp!;
        Node? northUp = FindAcceptedNode(x, y + 1, z - 1);
        if (IsOpen(northUp) && HasMalus(north) && HasMalus(up)) neighbors[count++] = northUp!;
        Node? southDown = FindAcceptedNode(x, y - 1, z + 1);
        if (IsOpen(southDown) && HasMalus(south) && HasMalus(down)) neighbors[count++] = southDown!;
        Node? westDown = FindAcceptedNode(x - 1, y - 1, z);
        if (IsOpen(westDown) && HasMalus(west) && HasMalus(down)) neighbors[count++] = westDown!;
        Node? eastDown = FindAcceptedNode(x + 1, y - 1, z);
        if (IsOpen(eastDown) && HasMalus(east) && HasMalus(down)) neighbors[count++] = eastDown!;
        Node? northDown = FindAcceptedNode(x, y - 1, z - 1);
        if (IsOpen(northDown) && HasMalus(north) && HasMalus(down)) neighbors[count++] = northDown!;

        Node? northEast = FindAcceptedNode(x + 1, y, z - 1);
        if (IsOpen(northEast) && HasMalus(north) && HasMalus(east)) neighbors[count++] = northEast!;
        Node? southEast = FindAcceptedNode(x + 1, y, z + 1);
        if (IsOpen(southEast) && HasMalus(south) && HasMalus(east)) neighbors[count++] = southEast!;
        Node? northWest = FindAcceptedNode(x - 1, y, z - 1);
        if (IsOpen(northWest) && HasMalus(north) && HasMalus(west)) neighbors[count++] = northWest!;
        Node? southWest = FindAcceptedNode(x - 1, y, z + 1);
        if (IsOpen(southWest) && HasMalus(south) && HasMalus(west)) neighbors[count++] = southWest!;

        Node? northEastUp = FindAcceptedNode(x + 1, y + 1, z - 1);
        if (IsOpen(northEastUp) && HasMalus(northEast) && HasMalus(north) && HasMalus(east) && HasMalus(up)
            && HasMalus(northUp) && HasMalus(eastUp)) neighbors[count++] = northEastUp!;
        Node? southEastUp = FindAcceptedNode(x + 1, y + 1, z + 1);
        if (IsOpen(southEastUp) && HasMalus(southEast) && HasMalus(south) && HasMalus(east) && HasMalus(up)
            && HasMalus(southUp) && HasMalus(eastUp)) neighbors[count++] = southEastUp!;
        Node? northWestUp = FindAcceptedNode(x - 1, y + 1, z - 1);
        if (IsOpen(northWestUp) && HasMalus(northWest) && HasMalus(north) && HasMalus(west) && HasMalus(up)
            && HasMalus(northUp) && HasMalus(westUp)) neighbors[count++] = northWestUp!;
        Node? southWestUp = FindAcceptedNode(x - 1, y + 1, z + 1);
        if (IsOpen(southWestUp) && HasMalus(southWest) && HasMalus(south) && HasMalus(west) && HasMalus(up)
            && HasMalus(southUp) && HasMalus(westUp)) neighbors[count++] = southWestUp!;
        Node? northEastDown = FindAcceptedNode(x + 1, y - 1, z - 1);
        if (IsOpen(northEastDown) && HasMalus(northEast) && HasMalus(north) && HasMalus(east) && HasMalus(down)
            && HasMalus(northDown) && HasMalus(eastDown)) neighbors[count++] = northEastDown!;
        Node? southEastDown = FindAcceptedNode(x + 1, y - 1, z + 1);
        if (IsOpen(southEastDown) && HasMalus(southEast) && HasMalus(south) && HasMalus(east) && HasMalus(down)
            && HasMalus(southDown) && HasMalus(eastDown)) neighbors[count++] = southEastDown!;
        Node? northWestDown = FindAcceptedNode(x - 1, y - 1, z - 1);
        if (IsOpen(northWestDown) && HasMalus(northWest) && HasMalus(north) && HasMalus(west) && HasMalus(down)
            && HasMalus(northDown) && HasMalus(westDown)) neighbors[count++] = northWestDown!;
        Node? southWestDown = FindAcceptedNode(x - 1, y - 1, z + 1);
        if (IsOpen(southWestDown) && HasMalus(southWest) && HasMalus(south) && HasMalus(west) && HasMalus(down)
            && HasMalus(southDown) && HasMalus(westDown)) neighbors[count++] = southWestDown!;

        return count;
    }

    private static bool HasMalus(Node? node) {
        return node != null && node.CostMalus >= 0.0f;
    }

    private static bool IsOpen(Node? node) {
        return node != null && !node.Closed;
    }

    /// <summary><c>findAcceptedNode</c>: anything with a malus, walkable costing one more.</summary>
    protected Node? FindAcceptedNode(int x, int y, int z) {
        PathType type = GetCachedPathType(x, y, z);
        float cost = Mob.GetPathfindingMalus(type);
        if (cost < 0.0f) {
            return null;
        }

        Node best = GetNode(x, y, z);
        best.Type = type;
        best.CostMalus = Math.Max(best.CostMalus, cost);
        if (type == PathType.Walkable) {
            best.CostMalus++;
        }

        return best;
    }

    /// <summary>
    /// <c>FlyNodeEvaluator.getPathType</c>. The fence test compares the block below against where the mob
    /// started, so a parrot perched on a fence can take off from it.
    /// </summary>
    public override PathType GetPathType(PathfindingContext context, int x, int y, int z) {
        PathType type = context.GetPathTypeFromState(x, y, z);
        if (type == PathType.Open && y >= context.World.MinY + 1) {
            PathType below = context.GetPathTypeFromState(x, y - 1, z);
            if (below == PathType.Fire || below == PathType.Lava) {
                type = PathType.Fire;
            }
            else if (below == PathType.Damaging) {
                type = PathType.Damaging;
            }
            else if (below == PathType.Cocoa) {
                type = PathType.Cocoa;
            }
            else if (below == PathType.Fence) {
                if (!new Vec3<int>(x, y - 1, z).Equals(context.MobPosition)) {
                    type = PathType.Fence;
                }
            }
            else {
                type = below != PathType.Walkable && below != PathType.Open && below != PathType.Water
                    ? PathType.Walkable
                    : PathType.Open;
            }
        }

        if (type == PathType.Walkable || type == PathType.Open) {
            type = CheckNeighbourBlocks(context, x, y, z, type);
        }

        return type;
    }
}
