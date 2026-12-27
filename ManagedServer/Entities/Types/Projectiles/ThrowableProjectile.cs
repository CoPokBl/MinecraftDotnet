using ManagedServer.Projectiles;
using Minecraft.Data.Entities;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>
/// Vanilla's <c>ThrowableProjectile</c>: gravity and drag first, then the move straight to whatever the
/// velocity runs into, then the hit.
/// </summary>
/// <remarks>The bubble column a throwable spawns inside is not ported, since bubble columns are not.</remarks>
public abstract class ThrowableProjectile(IEntityType type, EntityMeta meta) : Projectile(type, meta) {
    protected virtual double DefaultGravity => 0.03;

    protected virtual float AirDrag => 0.99f;

    protected override void ProjectileTick(IProjectileLevel level) {
        if (!(base.Meta.NoGravity ?? false)) {
            // Vec3.add, whose + 0.0 on the flat axes turns a negative zero positive.
            Velocity = new Vec3<double>(Velocity.X + 0.0, Velocity.Y + -DefaultGravity, Velocity.Z + 0.0);
        }

        float inertia = InWater ? 0.8f : AirDrag;
        Velocity = new Vec3<double>(Velocity.X * inertia, Velocity.Y * inertia, Velocity.Z * inertia);

        HitResult result = ProjectileUtil.GetHitResultOnMoveVector(level, this, CanHitEntity);
        Vec3<double> newPosition = !result.IsMiss ? result.Location : Position + Velocity;
        SetPos(newPosition);
        UpdateRotation();
        ProjectileBaseTick(level);

        if (!result.IsMiss && !IsRemoved) {
            HitTargetOrDeflectSelf(level, result);
        }
    }

    /// <summary><c>Projectile.updateRotation</c>: a fifth of the way toward the velocity's heading.</summary>
    protected void UpdateRotation() {
        Vec3<double> movement = Velocity;
        double sd = Math.Sqrt(movement.X * movement.X + movement.Z * movement.Z);
        SetXRot(AbstractArrow.LerpRotation(XRot, (float)(Minecraft.Schemas.Mth.Atan2(movement.Y, sd) * Minecraft.Schemas.Mth.RadToDeg)));
        SetYRot(AbstractArrow.LerpRotation(YRot, (float)(Minecraft.Schemas.Mth.Atan2(movement.X, movement.Z) * Minecraft.Schemas.Mth.RadToDeg)));
    }

    protected void SetPos(Vec3<double> position) {
        if (Manager is { } manager) {
            manager.RelocateEntity(this, position);
        }
        else {
            Position = position;
        }
    }
}
