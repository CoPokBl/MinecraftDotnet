using Minecraft.Data.Blocks;
using Minecraft.Data.Generated;
using Minecraft.Data.Generated.BlockTypes;
using Minecraft.Placement;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using Axis = Minecraft.Data.Generated.BlockTypes.NetherPortalBlock.Axis;

namespace Minecraft.Portals;

/// <summary>
/// <c>PortalShape</c>: the rectangle of air inside an obsidian frame that a nether portal fills.
/// <p/>
/// The search reads only what <c>findAnyShape</c> reads, in its order, so that a frame vanilla rejects
/// is rejected here for the same reason. Two details of it look like slips and are not. The bottom left
/// is found by first dropping down through empty cells, then walking left along the frame, so a frame
/// whose floor is uneven is measured from wherever the drop landed. And <c>getDistanceUntilTop</c>
/// counts the portal blocks it walks past, which is the only thing that tells a lit frame from an empty
/// one: <see cref="IsComplete"/> is that count against the area.
/// </summary>
public sealed class PortalShape {
    public const int MinWidth = 2;
    public const int MaxWidth = 21;
    public const int MinHeight = 3;
    public const int MaxHeight = 21;

    /// <summary><c>BlockTags.NETHER_PORTAL_FRAME</c>, which is obsidian alone in vanilla's data.</summary>
    public static readonly Identifier FrameTag = "minecraft:nether_portal_frame";

    private static readonly Identifier FireTag = "minecraft:fire";

    public Axis Axis { get; }

    /// <summary>West for an X axis portal, south for a Z axis one.</summary>
    public BlockFace RightDir { get; }

    public int NumPortalBlocks { get; }
    public Vec3<int> BottomLeft { get; }
    public int Height { get; }
    public int Width { get; }

    private PortalShape(Axis axis, int portalBlockCount, BlockFace rightDir, Vec3<int> bottomLeft, int width, int height) {
        Axis = axis;
        NumPortalBlocks = portalBlockCount;
        RightDir = rightDir;
        BottomLeft = bottomLeft;
        Width = width;
        Height = height;
    }

    /// <summary><c>PortalShape.FRAME</c>.</summary>
    public static bool IsFrame(IPlacementLevel level, IBlock state) {
        return level.IsInBlockTag(FrameTag, state.Identifier);
    }

    /// <summary><c>findEmptyPortalShape</c>: a valid frame with no portal blocks in it yet.</summary>
    public static PortalShape? FindEmptyPortalShape(IPlacementLevel level, Vec3<int> pos, Axis preferredAxis) {
        return FindPortalShape(level, pos, shape => shape.IsValid() && shape.NumPortalBlocks == 0, preferredAxis);
    }

    /// <summary>
    /// <c>findPortalShape</c>: the preferred axis first and the other one only if that fails, so a cell
    /// that could open either way opens along the preferred one.
    /// </summary>
    public static PortalShape? FindPortalShape(IPlacementLevel level, Vec3<int> pos, Func<PortalShape, bool> isValid,
        Axis preferredAxis) {
        PortalShape first = FindAnyShape(level, pos, preferredAxis);
        if (isValid(first)) {
            return first;
        }

        Axis otherAxis = preferredAxis == Axis.X ? Axis.Z : Axis.X;
        PortalShape second = FindAnyShape(level, pos, otherAxis);
        return isValid(second) ? second : null;
    }

    public static PortalShape FindAnyShape(IPlacementLevel level, Vec3<int> pos, Axis axis) {
        BlockFace rightDir = axis == Axis.X ? BlockFace.NegX : BlockFace.PosZ;
        Vec3<int>? bottomLeft = CalculateBottomLeft(level, rightDir, pos);
        if (bottomLeft is not { } start) {
            return new PortalShape(axis, 0, rightDir, pos, 0, 0);
        }

        int width = CalculateWidth(level, start, rightDir);
        if (width == 0) {
            return new PortalShape(axis, 0, rightDir, start, 0, 0);
        }

        int portalBlockCount = 0;
        int height = CalculateHeight(level, start, rightDir, width, ref portalBlockCount);
        return new PortalShape(axis, portalBlockCount, rightDir, start, width, height);
    }

    private static Vec3<int>? CalculateBottomLeft(IPlacementLevel level, BlockFace rightDir, Vec3<int> pos) {
        int minY = Math.Max(level.MinY, pos.Y - 21);

        while (pos.Y > minY && IsEmpty(level, GetBlockState(level, pos.WithY(pos.Y - 1)))) {
            pos = pos.WithY(pos.Y - 1);
        }

        BlockFace leftDir = rightDir.Opposite();
        int edge = GetDistanceUntilEdgeAboveFrame(level, pos, leftDir) - 1;
        return edge < 0 ? null : Relative(pos, leftDir, edge);
    }

    private static int CalculateWidth(IPlacementLevel level, Vec3<int> bottomLeft, BlockFace rightDir) {
        int width = GetDistanceUntilEdgeAboveFrame(level, bottomLeft, rightDir);
        return width is >= MinWidth and <= MaxWidth ? width : 0;
    }

    /// <summary>
    /// Returns zero rather than the distance whenever the walk ends on anything but a frame block,
    /// including running out of floor, so "no edge" and "edge at zero" are the same answer.
    /// </summary>
    private static int GetDistanceUntilEdgeAboveFrame(IPlacementLevel level, Vec3<int> pos, BlockFace direction) {
        for (int width = 0; width <= 21; width++) {
            Vec3<int> blockPos = Relative(pos, direction, width);
            IBlock blockState = GetBlockState(level, blockPos);
            if (!IsEmpty(level, blockState)) {
                if (IsFrame(level, blockState)) {
                    return width;
                }

                break;
            }

            IBlock belowState = GetBlockState(level, blockPos.WithY(blockPos.Y - 1));
            if (!IsFrame(level, belowState)) {
                break;
            }
        }

        return 0;
    }

    private static int CalculateHeight(IPlacementLevel level, Vec3<int> bottomLeft, BlockFace rightDir, int width,
        ref int portalBlockCount) {
        int height = GetDistanceUntilTop(level, bottomLeft, rightDir, width, ref portalBlockCount);
        return height is >= MinHeight and <= MaxHeight && HasTopFrame(level, bottomLeft, rightDir, width, height)
            ? height
            : 0;
    }

    private static bool HasTopFrame(IPlacementLevel level, Vec3<int> bottomLeft, BlockFace rightDir, int width, int height) {
        for (int i = 0; i < width; i++) {
            Vec3<int> framePos = Relative(bottomLeft.WithY(bottomLeft.Y + height), rightDir, i);
            if (!IsFrame(level, GetBlockState(level, framePos))) {
                return false;
            }
        }

        return true;
    }

    private static int GetDistanceUntilTop(IPlacementLevel level, Vec3<int> bottomLeft, BlockFace rightDir, int width,
        ref int portalBlockCount) {
        for (int height = 0; height < 21; height++) {
            Vec3<int> row = bottomLeft.WithY(bottomLeft.Y + height);
            if (!IsFrame(level, GetBlockState(level, Relative(row, rightDir, -1)))) {
                return height;
            }

            if (!IsFrame(level, GetBlockState(level, Relative(row, rightDir, width)))) {
                return height;
            }

            for (int i = 0; i < width; i++) {
                IBlock state = GetBlockState(level, Relative(row, rightDir, i));
                if (!IsEmpty(level, state)) {
                    return height;
                }

                if (state.Identifier == Block.NetherPortal.Identifier) {
                    portalBlockCount++;
                }
            }
        }

        return 21;
    }

    /// <summary>
    /// <c>Level.getBlockState</c>, which answers void air above and below the world rather than failing:
    /// a frame on the bottom row of the world reads the row below it.
    /// </summary>
    private static IBlock GetBlockState(IPlacementLevel level, Vec3<int> pos) {
        return level.IsInBounds(pos) ? level.GetBlock(pos) : Block.VoidAir;
    }

    private static bool IsEmpty(IPlacementLevel level, IBlock state) {
        return state.Air || level.IsInBlockTag(FireTag, state.Identifier)
                         || state.Identifier == Block.NetherPortal.Identifier;
    }

    public bool IsValid() {
        return Width is >= MinWidth and <= MaxWidth && Height is >= MinHeight and <= MaxHeight;
    }

    /// <summary>
    /// <c>createPortalBlocks</c>. Flag 18 is clients and known shape: the portal blocks are written
    /// without telling their neighbours, so the frame is never asked about a half built portal.
    /// </summary>
    public void CreatePortalBlocks(IPlacementLevel level) {
        IBlock portalState = Block.NetherPortal with { AxisValue = Axis };
        Vec3<int> far = Relative(BottomLeft.WithY(BottomLeft.Y + Height - 1), RightDir, Width - 1);
        foreach (Vec3<int> pos in BetweenClosed(BottomLeft, far)) {
            level.SetBlock(pos, portalState, BlockUpdateFlags.Clients | BlockUpdateFlags.KnownShape);
        }
    }

    public bool IsComplete() {
        return IsValid() && NumPortalBlocks == Width * Height;
    }

    /// <summary>
    /// <c>getRelativePosition</c>: where in the portal an entity stands, as fractions across and up and
    /// a block offset out of its plane, so the exit can put it at the same place in a portal of another
    /// size. The across fraction is measured over the room the entity's own width leaves, which is why a
    /// portal exactly as wide as the entity answers the middle.
    /// </summary>
    public static Vec3<double> GetRelativePosition(FoundRectangle largestRectangleAround, Axis axis, Vec3<double> position,
        double entityWidth, double entityHeight) {
        double width = largestRectangleAround.Axis1Size - entityWidth;
        double height = largestRectangleAround.Axis2Size - entityHeight;
        Vec3<int> bottomMin = largestRectangleAround.MinCorner;

        double relativeRight;
        if (width > 0.0) {
            double bottomStart = AxisOf(bottomMin, axis) + entityWidth / 2.0;
            relativeRight = Math.Clamp(InverseLerp(AxisOf(position, axis) - bottomStart, 0.0, width), 0.0, 1.0);
        } else {
            relativeRight = 0.5;
        }

        double relativeUp;
        if (height > 0.0) {
            relativeUp = Math.Clamp(InverseLerp(position.Y - bottomMin.Y, 0.0, height), 0.0, 1.0);
        } else {
            relativeUp = 0.0;
        }

        Axis forwardAxis = axis == Axis.X ? Axis.Z : Axis.X;
        double relativeForward = AxisOf(position, forwardAxis) - (AxisOf(bottomMin, forwardAxis) + 0.5);
        return new Vec3<double>(relativeRight, relativeUp, relativeForward);
    }

    /// <summary><c>Mth.inverseLerp</c>.</summary>
    private static double InverseLerp(double value, double min, double max) => (value - min) / (max - min);

    private static double AxisOf(Vec3<double> pos, Axis axis) => axis == Axis.X ? pos.X : pos.Z;

    private static int AxisOf(Vec3<int> pos, Axis axis) => axis == Axis.X ? pos.X : pos.Z;

    /// <summary><c>BlockPos.relative(direction, distance)</c>, horizontal or vertical.</summary>
    public static Vec3<int> Relative(Vec3<int> pos, BlockFace direction, int distance) {
        return direction switch {
            BlockFace.NegY => new Vec3<int>(pos.X, pos.Y - distance, pos.Z),
            BlockFace.PosY => new Vec3<int>(pos.X, pos.Y + distance, pos.Z),
            BlockFace.NegZ => new Vec3<int>(pos.X, pos.Y, pos.Z - distance),
            BlockFace.PosZ => new Vec3<int>(pos.X, pos.Y, pos.Z + distance),
            BlockFace.NegX => new Vec3<int>(pos.X - distance, pos.Y, pos.Z),
            BlockFace.PosX => new Vec3<int>(pos.X + distance, pos.Y, pos.Z),
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null)
        };
    }

    /// <summary>
    /// <c>BlockPos.betweenClosed(a, b)</c>: every position of the box, x fastest, then y, then z.
    /// </summary>
    public static IEnumerable<Vec3<int>> BetweenClosed(Vec3<int> a, Vec3<int> b) {
        int minX = Math.Min(a.X, b.X), minY = Math.Min(a.Y, b.Y), minZ = Math.Min(a.Z, b.Z);
        int maxX = Math.Max(a.X, b.X), maxY = Math.Max(a.Y, b.Y), maxZ = Math.Max(a.Z, b.Z);
        for (int z = minZ; z <= maxZ; z++) {
            for (int y = minY; y <= maxY; y++) {
                for (int x = minX; x <= maxX; x++) {
                    yield return new Vec3<int>(x, y, z);
                }
            }
        }
    }
}
