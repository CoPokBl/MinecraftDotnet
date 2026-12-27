namespace Minecraft.Placement;

/// <summary>
/// <c>TickPriority</c>: among the block ticks due in the same game tick, the lower value runs first, and
/// ties run in the order they were scheduled.
/// </summary>
public enum TickPriority {
    ExtremelyHigh = -3,
    VeryHigh = -2,
    High = -1,
    Normal = 0,
    Low = 1,
    VeryLow = 2,
    ExtremelyLow = 3
}
