using ManagedServer.Entities.Types;
using ManagedServer.Projectiles;
using Minecraft.Schemas;

namespace ManagedServer.Ai.Util;

public static class MobRotation {
    /// <summary>
    /// <c>Mob.lookAt(Entity, float, float)</c>: turn the body and pitch straight at the entity, each by at
    /// most its limit this tick. Unlike the look control this writes the rotation itself, which is what a
    /// strafing skeleton needs since the strafe steers by the body.
    /// </summary>
    public static void LookAtInstantly(this Mob mob, Entity entity, float yMax, float xMax) {
        double xd = entity.Position.X - mob.Position.X;
        double zd = entity.Position.Z - mob.Position.Z;
        double yd = entity is LivingEntity
            ? ProjectileWeapons.EyeY(entity) - ProjectileWeapons.EyeY(mob)
            : (ProjectileUtil.BoxOf(entity).MinY + ProjectileUtil.BoxOf(entity).MaxY) / 2.0 - ProjectileWeapons.EyeY(mob);

        double sd = Math.Sqrt(xd * xd + zd * zd);
        float yRotD = (float)(Mth.Atan2(zd, xd) * Mth.RadToDeg) - 90.0f;
        float xRotD = (float)-(Mth.Atan2(yd, sd) * Mth.RadToDeg);
        mob.Pitch = Angle.FromDegrees(Math.Clamp(RotLerp(mob.Pitch.DegreesF, xRotD, xMax) % 360.0f, -90.0f, 90.0f));
        mob.Yaw = Angle.FromDegrees(RotLerp(mob.Yaw.DegreesF, yRotD, yMax));
    }

    /// <summary><c>Mob.rotlerp</c>: the wrapped difference, capped either way.</summary>
    private static float RotLerp(float a, float b, float max) {
        float diff = Mth.WrapDegrees(b - a);
        if (diff > max) {
            diff = max;
        }

        if (diff < -max) {
            diff = -max;
        }

        return a + diff;
    }
}
