using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace Minecraft.Portals;

/// <summary>
/// <c>BlockUtil.FoundRectangle</c>: a rectangle in one vertical plane, from its minimum corner.
/// <see cref="Axis1Size"/> runs along the plane's horizontal axis and <see cref="Axis2Size"/> up.
/// </summary>
public readonly record struct FoundRectangle(Vec3<int> MinCorner, int Axis1Size, int Axis2Size);

/// <summary>The part of <c>BlockUtil</c> a portal reads.</summary>
public static class BlockUtil {
    /// <summary>
    /// <c>BlockUtil.getLargestRectangleAround</c> with the second axis fixed to Y, which is the only way
    /// vanilla calls it. The first axis is horizontal: X, or Z when <paramref name="axis1IsX"/> is false.
    /// <p/>
    /// It is not the largest rectangle of matching cells anywhere: it grows a cross from the centre, then
    /// takes the best histogram rectangle row by row from the centre's own row downwards, and a later
    /// row only wins with a strictly larger area. Two rectangles of equal area keep the higher one.
    /// </summary>
    public static FoundRectangle GetLargestRectangleAround(Vec3<int> center, bool axis1IsX, int limit1, int limit2,
        Func<Vec3<int>, bool> test) {
        BlockFace negativeDirection1 = axis1IsX ? BlockFace.NegX : BlockFace.NegZ;
        BlockFace positiveDirection1 = axis1IsX ? BlockFace.PosX : BlockFace.PosZ;
        const BlockFace negativeDirection2 = BlockFace.NegY;
        const BlockFace positiveDirection2 = BlockFace.PosY;

        int negativeDelta1 = GetLimit(test, center, negativeDirection1, limit1);
        int positiveDelta1 = GetLimit(test, center, positiveDirection1, limit1);
        int centerIndex1 = negativeDelta1;
        (int Min, int Max)[] boundsByAxis1 = new (int, int)[negativeDelta1 + 1 + positiveDelta1];
        boundsByAxis1[negativeDelta1] = (GetLimit(test, center, negativeDirection2, limit2),
            GetLimit(test, center, positiveDirection2, limit2));
        int centerIndex2 = boundsByAxis1[negativeDelta1].Min;

        for (int i = 1; i <= negativeDelta1; i++) {
            (int Min, int Max) lastBounds = boundsByAxis1[centerIndex1 - (i - 1)];
            Vec3<int> at = PortalShape.Relative(center, negativeDirection1, i);
            boundsByAxis1[centerIndex1 - i] = (GetLimit(test, at, negativeDirection2, lastBounds.Min),
                GetLimit(test, at, positiveDirection2, lastBounds.Max));
        }

        for (int i = 1; i <= positiveDelta1; i++) {
            (int Min, int Max) lastBounds = boundsByAxis1[centerIndex1 + i - 1];
            Vec3<int> at = PortalShape.Relative(center, positiveDirection1, i);
            boundsByAxis1[centerIndex1 + i] = (GetLimit(test, at, negativeDirection2, lastBounds.Min),
                GetLimit(test, at, positiveDirection2, lastBounds.Max));
        }

        int minAxis1 = 0;
        int minAxis2 = 0;
        int sizeAxis1 = 0;
        int sizeAxis2 = 0;
        int[] columns = new int[boundsByAxis1.Length];

        for (int i2 = centerIndex2; i2 >= 0; i2--) {
            for (int i1 = 0; i1 < boundsByAxis1.Length; i1++) {
                (int Min, int Max) bounds2 = boundsByAxis1[i1];
                int min2 = centerIndex2 - bounds2.Min;
                int max2 = centerIndex2 + bounds2.Max;
                columns[i1] = i2 >= min2 && i2 <= max2 ? max2 + 1 - i2 : 0;
            }

            ((int Min, int Max) boundsAxis1, int newSizeAxis2) = GetMaxRectangleLocation(columns);
            int newSizeAxis1 = 1 + boundsAxis1.Max - boundsAxis1.Min;
            if (newSizeAxis1 * newSizeAxis2 > sizeAxis1 * sizeAxis2) {
                minAxis1 = boundsAxis1.Min;
                minAxis2 = i2;
                sizeAxis1 = newSizeAxis1;
                sizeAxis2 = newSizeAxis2;
            }
        }

        Vec3<int> corner = PortalShape.Relative(center, positiveDirection1, minAxis1 - centerIndex1);
        corner = corner.WithY(corner.Y + minAxis2 - centerIndex2);
        return new FoundRectangle(corner, sizeAxis1, sizeAxis2);
    }

    /// <summary>
    /// How many steps from <paramref name="pos"/> pass the test, up to the limit. The start itself is
    /// never tested.
    /// </summary>
    private static int GetLimit(Func<Vec3<int>, bool> test, Vec3<int> pos, BlockFace direction, int limit) {
        int max = 0;
        while (max < limit && test(PortalShape.Relative(pos, direction, max + 1))) {
            max++;
        }

        return max;
    }

    /// <summary>
    /// <c>getMaxRectangleLocation</c>, the stack histogram. Its first stack entry is column zero whatever
    /// that column's height, and a tie does not replace an earlier rectangle.
    /// </summary>
    internal static ((int Min, int Max) Bounds, int Height) GetMaxRectangleLocation(int[] columns) {
        int maxStart = 0;
        int maxEnd = 0;
        int maxHeight = 0;
        Stack<int> stack = new();
        stack.Push(0);

        for (int column = 1; column <= columns.Length; column++) {
            int height = column == columns.Length ? 0 : columns[column];

            while (stack.Count > 0) {
                int stackHeight = columns[stack.Peek()];
                if (height >= stackHeight) {
                    stack.Push(column);
                    break;
                }

                stack.Pop();
                int start = stack.Count == 0 ? 0 : stack.Peek() + 1;
                if (stackHeight * (column - start) > maxHeight * (maxEnd - maxStart)) {
                    maxEnd = column;
                    maxStart = start;
                    maxHeight = stackHeight;
                }
            }

            if (stack.Count == 0) {
                stack.Push(column);
            }
        }

        return ((maxStart, maxEnd - 1), maxHeight);
    }
}
