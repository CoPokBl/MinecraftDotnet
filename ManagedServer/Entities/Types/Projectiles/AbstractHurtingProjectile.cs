using ManagedServer.Projectiles;
using ManagedServer.Fluids;
using Minecraft.Data.Entities;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities.Meta.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Projectiles;

/// <summary>
/// Vanilla's <c>AbstractHurtingProjectile</c>, the base of the fireballs, the wither skull and the wind
/// charge: no gravity, a constant push along its own heading every tick, and a pitch and yaw that turn
/// toward the velocity a fifth of the way each tick.
/// </summary>
/// <remarks>
/// A subclass overrides <see cref="ProjectileTick"/>'s hooks rather than the tick: <see cref="Inertia"/>,
/// <see cref="ShouldBurn"/>, and <see cref="Projectile.OnHitEntity"/> and <see cref="Projectile.OnHitBlock"/>
/// for what the hit does. The client is told <see cref="AccelerationPower"/> beside every velocity, so
/// changing it is client visible.
/// </remarks>
public abstract class AbstractHurtingProjectile : Projectile {
    public const double InitialAccelerationPower = 0.1;

    protected AbstractHurtingProjectile(IEntityType type, EntityMeta meta) : base(type, meta) { }

    /// <summary>How hard the projectile pushes along its heading each tick, vanilla's <c>accelerationPower</c>.</summary>
    public double AccelerationPower { get; set; } = InitialAccelerationPower;

    protected virtual float Inertia => 0.95f;

    protected virtual float LiquidInertia => 0.8f;

    /// <summary><c>shouldBurn</c>: whether the projectile sets itself alight every tick, which is what lights its target.</summary>
    protected virtual bool ShouldBurn => true;

    /// <summary>
    /// The direction constructor's tail, <c>assignDirectionalMovement</c>: the velocity is the direction
    /// normalised times the acceleration power, and the client is told to resync.
    /// </summary>
    public void AssignDirectionalMovement(Vec3<double> direction) {
        Vec3<double> dir = Normalize(direction.X, direction.Y, direction.Z);
        Velocity = new Vec3<double>(dir.X * AccelerationPower, dir.Y * AccelerationPower, dir.Z * AccelerationPower);
        NeedsSync = true;
    }

    protected override void ProjectileTick(IProjectileLevel level) {
        ApplyInertia();

        HitResult hit = ProjectileUtil.GetHitResultOnMoveVector(level, this, CanHitEntity);
        Vec3<double> newPosition = !hit.IsMiss ? hit.Location : Position + Velocity;
        RotateTowardsMovement(0.2f);
        if (Manager is { } manager) {
            manager.RelocateEntity(this, newPosition);
        }
        else {
            Position = newPosition;
        }

        ProjectileBaseTick(level);
        if (ShouldBurn) {
            EntityFluids.IgniteForTicks(this, 20);
        }

        if (!hit.IsMiss && !IsRemoved) {
            HitTargetOrDeflectSelf(level, hit);
        }
    }

    private void ApplyInertia() {
        Vec3<double> v = Velocity;
        Vec3<double> dir = Normalize(v.X, v.Y, v.Z);
        float inertia = InWater ? LiquidInertia : Inertia;
        Velocity = new Vec3<double>(
            (v.X + dir.X * AccelerationPower) * inertia,
            (v.Y + dir.Y * AccelerationPower) * inertia,
            (v.Z + dir.Z * AccelerationPower) * inertia);
    }

    /// <summary>
    /// <c>ProjectileUtil.rotateTowardsMovement</c>: the rotation the velocity points along, reached a
    /// fraction at a time from where the projectile pointed at the start of the tick.
    /// </summary>
    private void RotateTowardsMovement(float rotationSpeed) {
        Vec3<double> movement = Velocity;
        if (movement.X * movement.X + movement.Y * movement.Y + movement.Z * movement.Z == 0.0) {
            return;
        }

        float oldX = XRot, oldY = YRot;
        double sd = Math.Sqrt(movement.X * movement.X + movement.Z * movement.Z);
        SetYRot((float)(Mth.Atan2(movement.Z, movement.X) * Mth.RadToDeg) + 90.0f);
        SetXRot((float)(Mth.Atan2(sd, movement.Y) * Mth.RadToDeg) - 90.0f);

        while (XRot - oldX < -180.0f) {
            oldX -= 360.0f;
        }

        while (XRot - oldX >= 180.0f) {
            oldX += 360.0f;
        }

        while (YRot - oldY < -180.0f) {
            oldY -= 360.0f;
        }

        while (YRot - oldY >= 180.0f) {
            oldY += 360.0f;
        }

        SetXRot(Mth.Lerp(rotationSpeed, oldX, XRot));
        SetYRot(Mth.Lerp(rotationSpeed, oldY, YRot));
    }

    /// <summary>A projectile passing through things (noPhysics) cannot be hit by this one.</summary>
    protected override bool CanHitEntity(Entity entity) {
        return base.CanHitEntity(entity);
    }
}
