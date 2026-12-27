using ManagedServer.Entities.Types;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Projectiles;

/// <summary>What a projectile's move ran into, vanilla's <c>HitResult</c>.</summary>
public abstract record HitResult(Vec3<double> Location) {
    public abstract bool IsMiss { get; }
}

/// <summary>
/// <c>BlockHitResult</c>. A miss still carries a location, the end of the segment, which is where a
/// projectile that hit nothing moves to.
/// </summary>
public sealed record BlockHitResult(Vec3<double> Location, BlockFace Direction, Vec3<int> BlockPos, bool Miss, bool Inside)
    : HitResult(Location) {
    public override bool IsMiss => Miss;

    /// <summary><c>BlockHitResult.miss</c>: the end of the segment, in the block holding it.</summary>
    public static BlockHitResult MissAt(Vec3<double> to, BlockFace direction) {
        return new BlockHitResult(to, direction,
            new Vec3<int>(Mth.Floor(to.X), Mth.Floor(to.Y), Mth.Floor(to.Z)), true, false);
    }
}

/// <summary><c>EntityHitResult</c>.</summary>
public sealed record EntityHitResult(Entity Entity, Vec3<double> Location) : HitResult(Location) {
    public override bool IsMiss => false;
}
