using ManagedServer.Worlds;
using Minecraft.Physics;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Portals;

/// <summary>
/// <c>PortalShape.findCollisionFreePosition</c> over <c>CollisionGetter.findFreePosition</c>: the
/// nearest place to a point where an entity of a given size fits, searched only upwards and by at most a
/// block, so an exit portal whose floor is a little high lifts the entity onto it rather than into it.
/// <p/>
/// Vanilla subtracts the inflated collision boxes from the allowed region as voxel shapes and asks the
/// result for its closest point. Here the region is cut on every box edge inside it and each free cell is
/// tried, which is the same set of points. Where two cells are exactly as close the first found wins,
/// x fastest then y then z, which need not be the box vanilla's merged shape visits first; it only
/// matters when the preferred point is equidistant from two separate free regions.
/// <p/>
/// A block's random model offset is not applied to its collision boxes here, the bamboo case.
/// </summary>
public static class FreePosition {
    public static Vec3<double> FindCollisionFreePosition(World world, Vec3<double> bottomCenter, double width,
        double height) {
        if (width > 4.0F || height > 4.0F) {
            return bottomCenter;
        }

        double halfHeight = height / 2.0;
        Vec3<double> center = new(bottomCenter.X, bottomCenter.Y + halfHeight, bottomCenter.Z);

        // AABB.ofSize(center, w, 0, w).expandTowards(0, 1, 0).inflate(1.0E-6)
        Box allowed = new Box(center.X - width / 2.0, center.Y, center.Z - width / 2.0,
            center.X + width / 2.0, center.Y + 1.0, center.Z + width / 2.0).Inflate(1.0E-6);

        Vec3<double>? free = FindFreePosition(world, allowed, center, width, height, width);
        return free is { } found ? new Vec3<double>(found.X, found.Y - halfHeight, found.Z) : bottomCenter;
    }

    private static Vec3<double>? FindFreePosition(World world, Box allowed, Vec3<double> preferred, double sizeX,
        double sizeY, double sizeZ) {
        Box searchArea = allowed.Inflate(sizeX, sizeY, sizeZ);
        List<Box> expanded = [];

        // BlockCollisions reaches a block further out than the area, for the shapes that overhang
        // their cell, and keeps a shape only when it meets the area.
        for (int z = (int)Math.Floor(searchArea.MinZ - 1.0E-7) - 1; z <= (int)Math.Floor(searchArea.MaxZ + 1.0E-7) + 1; z++) {
            for (int y = (int)Math.Floor(searchArea.MinY - 1.0E-7) - 1; y <= (int)Math.Floor(searchArea.MaxY + 1.0E-7) + 1; y++) {
                for (int x = (int)Math.Floor(searchArea.MinX - 1.0E-7) - 1; x <= (int)Math.Floor(searchArea.MaxX + 1.0E-7) + 1; x++) {
                    if (y < world.MinY || y >= world.MaxY) {
                        continue;
                    }

                    uint state = world.GetBlockStateIdOr(x, y, z, 0);
                    foreach (Box local in BlockPhysicsData.Get(world.Server.Registry, state).Collision) {
                        Box box = local.Translate(x, y, z);
                        if (box.Intersects(searchArea)) {
                            expanded.Add(box.Inflate(sizeX / 2.0, sizeY / 2.0, sizeZ / 2.0));
                        }
                    }
                }
            }
        }

        double[] xs = Cuts(allowed.MinX, allowed.MaxX, expanded, b => b.MinX, b => b.MaxX);
        double[] ys = Cuts(allowed.MinY, allowed.MaxY, expanded, b => b.MinY, b => b.MaxY);
        double[] zs = Cuts(allowed.MinZ, allowed.MaxZ, expanded, b => b.MinZ, b => b.MaxZ);

        Vec3<double>? closest = null;
        double closestDistance = double.MaxValue;

        for (int k = 0; k < zs.Length - 1; k++) {
            for (int j = 0; j < ys.Length - 1; j++) {
                for (int i = 0; i < xs.Length - 1; i++) {
                    double midX = (xs[i] + xs[i + 1]) / 2.0;
                    double midY = (ys[j] + ys[j + 1]) / 2.0;
                    double midZ = (zs[k] + zs[k + 1]) / 2.0;
                    if (expanded.Any(b => b.MinX < midX && midX < b.MaxX && b.MinY < midY && midY < b.MaxY
                                          && b.MinZ < midZ && midZ < b.MaxZ)) {
                        continue;
                    }

                    Vec3<double> point = new(
                        Math.Clamp(preferred.X, xs[i], xs[i + 1]),
                        Math.Clamp(preferred.Y, ys[j], ys[j + 1]),
                        Math.Clamp(preferred.Z, zs[k], zs[k + 1]));
                    double distance = point.DistanceSquaredTo(preferred);
                    if (closest is null || distance < closestDistance) {
                        closest = point;
                        closestDistance = distance;
                    }
                }
            }
        }

        return closest;
    }

    private static double[] Cuts(double min, double max, List<Box> boxes, Func<Box, double> low, Func<Box, double> high) {
        SortedSet<double> cuts = [min, max];
        foreach (Box box in boxes) {
            if (low(box) > min && low(box) < max) {
                cuts.Add(low(box));
            }

            if (high(box) > min && high(box) < max) {
                cuts.Add(high(box));
            }
        }

        return cuts.ToArray();
    }
}
