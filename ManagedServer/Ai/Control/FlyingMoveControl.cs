using ManagedServer.Entities.Types;
using Minecraft.Physics;
using Minecraft.Schemas;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Ai.Control;

/// <summary>
/// Vanilla's <c>FlyingMoveControl</c>. Moving turns gravity off and drives the vertical input at the full
/// speed up or down whatever the slope; standing still turns gravity back on unless the mob
/// <paramref name="hoversInPlace"/>. Speed is <c>movement_speed</c> on the ground and
/// <c>flying_speed</c> off it.
/// </summary>
public class FlyingMoveControl(Mob mob, int maxTurn, bool hoversInPlace) : MoveControl(mob) {
    public override void Tick() {
        if (CurrentOperation != Operation.MoveTo) {
            if (!hoversInPlace) {
                Mob.NoGravity = false;
            }

            Mob.Yya = 0.0f;
            Mob.Zza = 0.0f;
            return;
        }

        CurrentOperation = Operation.Wait;
        Mob.NoGravity = true;
        double xd = WantedX - Mob.Position.X;
        double yd = WantedY - Mob.Position.Y;
        double zd = WantedZ - Mob.Position.Z;
        double dd = xd * xd + yd * yd + zd * zd;
        if (dd < 2.5000003E-7f) {
            Mob.Yya = 0.0f;
            Mob.Zza = 0.0f;
            return;
        }

        float yRotD = (float)(Mth.Atan2(zd, xd) * RadToDeg) - 90.0f;
        Mob.Yaw = Angle.FromDegrees(RotLerp(Mob.Yaw.DegreesF, yRotD, 90.0f));
        float speed = Mob.OnGround
            ? (float)(SpeedModifier * Mob.GetAttributeValue(Attribute.MovementSpeed))
            : (float)(SpeedModifier * Mob.GetAttributeValue(Attribute.FlyingSpeed));

        Mob.Speed = speed;
        double sd = Math.Sqrt(xd * xd + zd * zd);
        if (Math.Abs(yd) > 1.0E-5f || Math.Abs(sd) > 1.0E-5f) {
            float xRotD = (float)-(Mth.Atan2(yd, sd) * RadToDeg);
            Mob.SetXRot(RotLerp(Mob.Pitch.DegreesF, xRotD, maxTurn));
            Mob.Yya = yd > 0.0 ? speed : -speed;
        }
    }
}
