using ManagedServer.Worlds;
using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Fluids;
using Minecraft.Placement;
using Minecraft.Portals;
using Minecraft.Schemas;
using Minecraft.Schemas.Chunks;
using Minecraft.Schemas.Vec;
using Axis = Minecraft.Data.Generated.BlockTypes.NetherPortalBlock.Axis;

namespace ManagedServer.Portals;

/// <summary>
/// <c>PortalForcer</c>: finding the portal an entity should come out of, and building one when there is
/// none, in one world.
/// <p/>
/// Everything here reads and writes the world on the tick, and expects the chunks it touches to be
/// loaded already; <see cref="NetherPortal"/> loads them first, since a load here is off the tick.
/// <p/>
/// <b><c>Level.getHeight</c> answers the bottom of the world for a chunk that is not loaded</b>, and the
/// search reads the heightmap of a column before it reads any block of it. A chunk the search reaches
/// first through the heightmap therefore has its first column searched from the bottom, which finds
/// bedrock, and only later columns from the top. Vanilla's own block reads are what load the chunk, so
/// the first column of each newly touched chunk, the origin's included, is passed over whenever the
/// destination was not loaded. That is reproduced: the caller says which chunks were loaded before the
/// search, and a chunk counts as loaded from the first block read in it. Which chunks are loaded follows
/// this server's own chunk lifetime, not vanilla's.
/// </summary>
public sealed class PortalForcer {
    private const int NetherPortalRadius = 16;
    private const int OverworldPortalRadius = 128;

    private readonly World _level;
    private readonly NetherPortalPoi _poi;
    private readonly HashSet<Vec2<int>> _loaded;

    /// <param name="loadedBefore">
    /// The chunks that were loaded before the search started, which is what <c>Level.hasChunk</c> would
    /// have answered true for.
    /// </param>
    public PortalForcer(World level, NetherPortalPoi poi, IEnumerable<Vec2<int>> loadedBefore) {
        _level = level;
        _poi = poi;
        _loaded = [..loadedBefore];
    }

    /// <summary>
    /// How far either search reaches from a position, in chunks, so a caller can load them first:
    /// the creation spiral is sixteen blocks, and a frame reaches three further.
    /// </summary>
    public static IEnumerable<Vec2<int>> CreationChunks(Vec3<int> origin) {
        const int reach = NetherPortalRadius + 3;
        for (int cz = (origin.Z - reach) >> 4; cz <= (origin.Z + reach) >> 4; cz++) {
            for (int cx = (origin.X - reach) >> 4; cx <= (origin.X + reach) >> 4; cx++) {
                yield return new Vec2<int>(cx, cz);
            }
        }
    }

    /// <summary>The square <see cref="FindClosestPortalPosition"/> reads, for the same purpose.</summary>
    public static int SearchRadius(bool toNether) => toNether ? NetherPortalRadius : OverworldPortalRadius;

    /// <summary>
    /// <c>findClosestPortalPosition</c>: the nearest known portal block within sixteen blocks going into
    /// the nether and 128 coming out, measured in three dimensions, the lower one winning a tie, and
    /// otherwise the first found.
    /// </summary>
    public Vec3<int>? FindClosestPortalPosition(Vec3<int> approximateExitPos, bool toNether) {
        int radius = SearchRadius(toNether);
        Vec3<int>? best = null;
        double bestDistance = 0;

        foreach (Vec3<int> pos in _poi.InSquare(approximateExitPos, radius)) {
            if (!WorldBorder.IsWithinBounds(pos) || GetBlockState(pos) is not NetherPortalBlock) {
                continue;
            }

            double distance = DistSqr(pos, approximateExitPos);
            if (best is null || distance < bestDistance || (distance == bestDistance && pos.Y < best.Value.Y)) {
                best = pos;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>
    /// <c>createPortal</c>. A spiral of columns out to sixteen blocks, each searched downwards for a floor
    /// with room above it; the nearest spot where a frame and the space either side of it fit wins, and
    /// failing that the nearest where only the frame fits. With neither, a platform is built in the air
    /// at the origin's height clamped into a safe band, with obsidian under it and air either side. The
    /// frame is then written over whatever is there, and the portal inside it.
    /// </summary>
    public FoundRectangle? CreatePortal(Vec3<int> origin, Axis portalAxis) {
        BlockFace direction = portalAxis == Axis.X ? BlockFace.PosX : BlockFace.PosZ;
        double closestFullDistanceSqr = -1.0;
        Vec3<int>? closestFullPosition = null;
        double closestPartialDistanceSqr = -1.0;
        Vec3<int>? closestPartialPosition = null;
        int minY = _level.MinY;
        int maxPlaceableY = Math.Min(_level.MaxY - 1, minY + _level.Dimension.LogicalHeight - 1);

        foreach (Vec3<int> spiral in SpiralAround(origin, 16, BlockFace.PosX, BlockFace.PosZ)) {
            Vec3<int> columnPos = spiral;
            int height = Math.Min(maxPlaceableY, GetHeight(columnPos.X, columnPos.Z));
            if (!WorldBorder.IsWithinBounds(columnPos)
                || !WorldBorder.IsWithinBounds(PortalShape.Relative(columnPos, direction, 1))) {
                continue;
            }

            for (int y = height; y >= minY; y--) {
                columnPos = columnPos.WithY(y);
                if (!CanPortalReplaceBlock(columnPos)) {
                    continue;
                }

                int firstEmptyY = y;
                while (y > minY && CanPortalReplaceBlock(columnPos.WithY(y - 1))) {
                    y--;
                }

                if (y + 4 > maxPlaceableY) {
                    continue;
                }

                int deltaY = firstEmptyY - y;
                if (deltaY > 0 && deltaY < 3) {
                    continue;
                }

                columnPos = columnPos.WithY(y);
                if (!CanHostFrame(columnPos, direction, 0)) {
                    continue;
                }

                double distance = DistSqr(origin, columnPos);
                if (CanHostFrame(columnPos, direction, -1) && CanHostFrame(columnPos, direction, 1)
                    && (closestFullDistanceSqr == -1.0 || closestFullDistanceSqr > distance)) {
                    closestFullDistanceSqr = distance;
                    closestFullPosition = columnPos;
                }

                if (closestFullDistanceSqr == -1.0
                    && (closestPartialDistanceSqr == -1.0 || closestPartialDistanceSqr > distance)) {
                    closestPartialDistanceSqr = distance;
                    closestPartialPosition = columnPos;
                }
            }
        }

        if (closestFullDistanceSqr == -1.0 && closestPartialDistanceSqr != -1.0) {
            closestFullPosition = closestPartialPosition;
            closestFullDistanceSqr = closestPartialDistanceSqr;
        }

        Vec3<int> step = PortalShape.Relative(Vec3<int>.Zero, direction, 1);
        Vec3<int> place;
        if (closestFullDistanceSqr == -1.0) {
            int minStartY = Math.Max(minY - -1, 70);
            int maxStartY = maxPlaceableY - 9;
            if (maxStartY < minStartY) {
                return null;
            }

            place = WorldBorder.ClampToBounds(new Vec3<int>(
                origin.X - step.X, Math.Clamp(origin.Y, minStartY, maxStartY), origin.Z - step.Z));
            Vec3<int> clockWise = ClockWiseStep(direction);

            for (int box = -1; box < 2; box++) {
                for (int width = 0; width < 2; width++) {
                    for (int height = -1; height < 3; height++) {
                        IBlock blockState = height < 0 ? Block.Obsidian : Block.Air;
                        SetBlockAndUpdate(new Vec3<int>(
                            place.X + width * step.X + box * clockWise.X,
                            place.Y + height,
                            place.Z + width * step.Z + box * clockWise.Z), blockState);
                    }
                }
            }
        } else {
            place = closestFullPosition!.Value;
        }

        for (int width = -1; width < 3; width++) {
            for (int height = -1; height < 4; height++) {
                if (width == -1 || width == 2 || height == -1 || height == 3) {
                    SetBlockAndUpdate(new Vec3<int>(place.X + width * step.X, place.Y + height, place.Z + width * step.Z),
                        Block.Obsidian);
                }
            }
        }

        IBlock portalBlockState = Block.NetherPortal with { AxisValue = portalAxis };
        for (int width = 0; width < 2; width++) {
            for (int height = 0; height < 3; height++) {
                Vec3<int> pos = new(place.X + width * step.X, place.Y + height, place.Z + width * step.Z);
                Touch(pos);
                _level.SetBlock(pos, portalBlockState, flags: BlockUpdateFlags.Clients | BlockUpdateFlags.KnownShape);
            }
        }

        return new FoundRectangle(place, 2, 3);
    }

    /// <summary><c>canPortalReplaceBlock</c>: replaceable and holding no fluid, so never water or lava.</summary>
    private bool CanPortalReplaceBlock(Vec3<int> pos) {
        IBlock blockState = GetBlockState(pos);
        return blockState.Replaceable && FluidState.Of(blockState).IsEmpty;
    }

    /// <summary>
    /// <c>canHostFrame</c>: a four wide, five high frame standing on solid ground, shifted sideways by
    /// <paramref name="offset"/>. Solid is the legacy flag, not a shape test.
    /// </summary>
    private bool CanHostFrame(Vec3<int> origin, BlockFace direction, int offset) {
        Vec3<int> step = PortalShape.Relative(Vec3<int>.Zero, direction, 1);
        Vec3<int> clockWise = ClockWiseStep(direction);

        for (int width = -1; width < 3; width++) {
            for (int height = -1; height < 4; height++) {
                Vec3<int> pos = new(
                    origin.X + step.X * width + clockWise.X * offset,
                    origin.Y + height,
                    origin.Z + step.Z * width + clockWise.Z * offset);
                if (height < 0 && !GetBlockState(pos).Solid) {
                    return false;
                }

                if (height >= 0 && !CanPortalReplaceBlock(pos)) {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary><c>Direction.getClockWise</c> of east or south, as a step.</summary>
    private static Vec3<int> ClockWiseStep(BlockFace direction) {
        return direction == BlockFace.PosX ? new Vec3<int>(0, 0, 1) : new Vec3<int>(-1, 0, 0);
    }

    /// <summary>
    /// <c>Level.getHeight(MOTION_BLOCKING)</c>: one above the highest block that blocks motion or holds
    /// fluid, or the bottom of the world in a chunk that is not loaded. See the class summary.
    /// </summary>
    private int GetHeight(int x, int z) {
        if (!_loaded.Contains(new Vec2<int>(x >> 4, z >> 4))) {
            return _level.MinY;
        }

        for (int y = _level.MaxY - 1; y >= _level.MinY; y--) {
            uint state = _level.GetBlockStateIdOr(x, y, z, Block.Air.StateId);
            if ((HeightmapStates.FlagsOf(state, _level.Server.Registry) & HeightmapStates.MotionBlocking) != 0) {
                return y + 1;
            }
        }

        return _level.MinY;
    }

    /// <summary>
    /// <c>Level.getBlockState</c>: void air outside the world's height, as vanilla answers there.
    /// </summary>
    private IBlock GetBlockState(Vec3<int> pos) {
        if (pos.Y < _level.MinY || pos.Y >= _level.MaxY) {
            return Block.VoidAir;
        }

        Touch(pos);
        return _level.GetBlockOr(pos, Block.VoidAir);
    }

    private void SetBlockAndUpdate(Vec3<int> pos, IBlock block) {
        Touch(pos);
        _level.SetBlock(pos, block);
    }

    private void Touch(Vec3<int> pos) {
        _loaded.Add(new Vec2<int>(pos.X >> 4, pos.Z >> 4));
    }

    /// <summary><c>Vec3i.distSqr</c>, in doubles as vanilla widens it.</summary>
    private static double DistSqr(Vec3<int> a, Vec3<int> b) {
        double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    /// <summary>
    /// <c>BlockPos.spiralAround</c>: the centre, then square rings walked first, second, back, back, with
    /// each leg one longer every second turn, until 4 * radius legs. It starts one step along
    /// <paramref name="second"/> and steps back before the first answer, so the centre comes first.
    /// </summary>
    public static IEnumerable<Vec3<int>> SpiralAround(Vec3<int> center, int radius, BlockFace first, BlockFace second) {
        BlockFace[] directions = [first, second, first.Opposite(), second.Opposite()];
        Vec3<int> cursor = center.GetBlockTowards(second);
        int legs = 4 * radius;
        int leg = -1;
        int legSize = 0;
        int legIndex = 0;

        while (true) {
            cursor = cursor.GetBlockTowards(directions[(leg + 4) % 4]);
            if (legIndex >= legSize) {
                if (leg >= legs) {
                    yield break;
                }

                leg++;
                legIndex = 0;
                legSize = leg / 2 + 1;
            }

            legIndex++;
            yield return cursor;
        }
    }
}

/// <summary>
/// Vanilla's default <c>WorldBorder</c>, which is all a portal reads of one. There is no world border
/// here, so every world has the one a fresh vanilla world starts with: 59,999,968 blocks across, centred
/// on the origin.
/// </summary>
public static class WorldBorder {
    public const double MinX = -29999984.0;
    public const double MaxX = 29999984.0;
    public const double MinZ = -29999984.0;
    public const double MaxZ = 29999984.0;

    public static bool IsWithinBounds(Vec3<int> pos) => IsWithinBounds(pos.X, pos.Z);

    public static bool IsWithinBounds(double x, double z) {
        return x >= MinX && x < MaxX && z >= MinZ && z < MaxZ;
    }

    /// <summary><c>clampToBounds(double, double, double)</c>, floored into a block position.</summary>
    public static Vec3<int> ClampToBounds(double x, double y, double z) {
        return new Vec3<int>(
            (int)Math.Floor(Math.Clamp(x, MinX, MaxX - 1.0E-5F)),
            (int)Math.Floor(y),
            (int)Math.Floor(Math.Clamp(z, MinZ, MaxZ - 1.0E-5F)));
    }

    public static Vec3<int> ClampToBounds(Vec3<int> pos) => ClampToBounds(pos.X, pos.Y, pos.Z);
}
