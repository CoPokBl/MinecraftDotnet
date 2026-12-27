using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Schemas;

namespace ManagedServer.Pathfinding;

/// <summary>
/// A walker that also swims, vanilla's <c>AmphibiousNodeEvaluator</c>: the walk graph plus straight up
/// and down through water, water as free as open ground, and land made expensive so the mob prefers the
/// water it is in.
/// <p/>
/// The three maluses it sets in <see cref="Prepare"/> are written onto the mob and only two are put back
/// in <see cref="Done"/>: water stays at zero afterwards, as it does upstream.
/// </summary>
public class AmphibiousNodeEvaluator(bool prefersShallowSwimming) : WalkNodeEvaluator {
    private float _oldWalkableCost;
    private float _oldWaterBorderCost;

    /// <summary>
    /// The sea level the shallow swimming preference measures from, <c>Level.getSeaLevel</c>.
    /// <b>Divergence:</b> a <see cref="World"/> does not carry its generator's sea level, so this is the
    /// overworld's 63 unless whoever builds the navigation sets it.
    /// </summary>
    public int SeaLevel { get; set; } = 63;

    public override void Prepare(World world, Mob mob) {
        base.Prepare(world, mob);
        mob.SetPathfindingMalus(PathType.Water, 0.0f);
        _oldWalkableCost = mob.GetPathfindingMalus(PathType.Walkable);
        mob.SetPathfindingMalus(PathType.Walkable, 6.0f);
        _oldWaterBorderCost = mob.GetPathfindingMalus(PathType.WaterBorder);
        mob.SetPathfindingMalus(PathType.WaterBorder, 4.0f);
    }

    public override void Done() {
        Mob.SetPathfindingMalus(PathType.Walkable, _oldWalkableCost);
        Mob.SetPathfindingMalus(PathType.WaterBorder, _oldWaterBorderCost);
        base.Done();
    }

    public override Node? GetStart() {
        if (!Mob.IsInWater) {
            return base.GetStart();
        }

        double minX = Mob.Position.X + Mob.BoundingBox.Position.X;
        double minY = Mob.Position.Y + Mob.BoundingBox.Position.Y;
        double minZ = Mob.Position.Z + Mob.BoundingBox.Position.Z;
        return GetStartNode(Mth.Floor(minX), Mth.Floor(minY + 0.5), Mth.Floor(minZ));
    }

    /// <summary>Half a block up, so a target on the floor of a pool is the water above it.</summary>
    public override PathTarget GetTarget(double x, double y, double z) {
        return GetTargetNodeAt(x, y + 0.5, z);
    }

    public override int GetNeighbors(Node[] neighbors, Node from) {
        int count = base.GetNeighbors(neighbors, from);
        PathType above = GetCachedPathType(from.X, from.Y + 1, from.Z);
        PathType current = GetCachedPathType(from.X, from.Y, from.Z);
        int jumpSize = Mob.GetPathfindingMalus(above) >= 0.0f && current != PathType.StickyHoney
            ? Mth.Floor(Math.Max(1.0f, Mob.MaxUpStep))
            : 0;

        double height = GetFloorLevel(from.X, from.Y, from.Z);
        Node? up = FindAcceptedNode(from.X, from.Y + 1, from.Z, Math.Max(0, jumpSize - 1), height, 0, 0, current);
        Node? down = FindAcceptedNode(from.X, from.Y - 1, from.Z, jumpSize, height, 0, 0, current);

        if (IsVerticalNeighborValid(up, from)) {
            neighbors[count++] = up!;
        }

        if (IsVerticalNeighborValid(down, from) && current != PathType.Trapdoor) {
            neighbors[count++] = down!;
        }

        for (int i = 0; i < count; i++) {
            Node neighbor = neighbors[i];
            if (neighbor.Type == PathType.Water && prefersShallowSwimming && neighbor.Y < SeaLevel - 10) {
                neighbor.CostMalus++;
            }
        }

        return count;
    }

    private bool IsVerticalNeighborValid(Node? node, Node from) {
        return IsNeighborValid(node, from) && node!.Type == PathType.Water;
    }

    protected override bool IsAmphibious => true;

    /// <summary>Water touching anything blocked on one of its six faces is a border.</summary>
    public override PathType GetPathType(PathfindingContext context, int x, int y, int z) {
        if (context.GetPathTypeFromState(x, y, z) != PathType.Water) {
            return base.GetPathType(context, x, y, z);
        }

        if (context.GetPathTypeFromState(x, y - 1, z) == PathType.Blocked
            || context.GetPathTypeFromState(x, y + 1, z) == PathType.Blocked
            || context.GetPathTypeFromState(x, y, z - 1) == PathType.Blocked
            || context.GetPathTypeFromState(x, y, z + 1) == PathType.Blocked
            || context.GetPathTypeFromState(x - 1, y, z) == PathType.Blocked
            || context.GetPathTypeFromState(x + 1, y, z) == PathType.Blocked) {
            return PathType.WaterBorder;
        }

        return PathType.Water;
    }
}
