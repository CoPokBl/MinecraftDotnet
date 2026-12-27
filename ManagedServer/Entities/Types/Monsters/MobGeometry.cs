using ManagedServer.Ai.Sensing;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Entities.Types.Monsters;

/// <summary>The rotation and gaze arithmetic vanilla's mob classes share, from <c>Mob</c> and <c>Entity</c>.</summary>
public static class MobGeometry {
    /// <summary>
    /// <c>Entity.getEyeY</c>: a player's eye drops when crouching, anything else's is its type's. Both are
    /// floats upstream, and the type tables hold the shortest decimal of each, so it is narrowed back
    /// before it widens: an enderman's eye is 2.5499999523, not 2.55.
    /// </summary>
    public static double EyeY(Entity entity) {
        return entity.Position.Y + (float)(entity is Player player ? player.EyeHeight : entity.Type.EyeHeight);
    }

    /// <summary>
    /// <c>Entity.calculateViewVector</c> through the sine table, from a pitch and a yaw in degrees.
    /// </summary>
    public static Vec3<double> ViewVector(float xRot, float yRot) {
        float realXRot = xRot * (float)(Math.PI / 180.0);
        float realYRot = -yRot * (float)(Math.PI / 180.0);
        float yCos = Mth.Cos(realYRot);
        float ySin = Mth.Sin(realYRot);
        float xCos = Mth.Cos(realXRot);
        float xSin = Mth.Sin(realXRot);
        return new Vec3<double>(ySin * xCos, -xSin, yCos * xCos);
    }

    /// <summary>
    /// <c>LivingEntity.isLookingAtMe</c> for one gaze height and a collider clip: whether
    /// <paramref name="looker"/>'s view, along its head yaw and pitch, falls within a cone around the line
    /// to <paramref name="target"/> at <paramref name="gazeHeight"/>, and nothing solid is between. With
    /// <paramref name="adjustForDistance"/> the cone narrows with distance, as an enderman's does.
    /// </summary>
    public static bool IsLookingAt(LivingEntity looker, Entity target, double coneSize, bool adjustForDistance,
        double gazeHeight) {
        Vec3<double> look = Normalize(ViewVector(looker.Pitch.DegreesF, looker.HeadYaw.DegreesF));
        double lookerEye = EyeY(looker);
        Vec3<double> dir = new(target.Position.X - looker.Position.X, gazeHeight - lookerEye,
            target.Position.Z - looker.Position.Z);
        double dist = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y + dir.Z * dir.Z);
        dir = Normalize(dir);
        double dot = look.X * dir.X + look.Y * dir.Y + look.Z * dir.Z;

        return dot > 1.0 - coneSize / (adjustForDistance ? dist : 1.0)
               && HasLineOfSight(looker, target, gazeHeight);
    }

    /// <summary>
    /// <c>LivingEntity.hasLineOfSight</c> with a collider clip to an arbitrary height on the target: false
    /// across worlds and past 128 blocks.
    /// </summary>
    public static bool HasLineOfSight(LivingEntity looker, Entity target, double height) {
        if (looker.World is not { } world || target.World != world) {
            return false;
        }

        Vec3<double> from = new(looker.Position.X, EyeY(looker), looker.Position.Z);
        Vec3<double> to = new(target.Position.X, height, target.Position.Z);
        double dx = to.X - from.X, dy = to.Y - from.Y, dz = to.Z - from.Z;
        if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > 128.0) {
            return false;
        }

        return !LineOfSight.Blocked(world, from, to);
    }

    /// <summary><c>Vec3.normalize</c>: under the float <c>1.0E-5F</c> widened, zero.</summary>
    public static Vec3<double> Normalize(Vec3<double> v) {
        double length = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
        return length < 1.0E-5f ? Vec3<double>.Zero : new Vec3<double>(v.X / length, v.Y / length, v.Z / length);
    }
}
