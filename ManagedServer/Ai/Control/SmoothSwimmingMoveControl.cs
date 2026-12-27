using ManagedServer.Entities.Types;
using Minecraft.Physics;
using Minecraft.Schemas;
using Attribute = Minecraft.Data.Generated.Attribute;

namespace ManagedServer.Ai.Control;

/// <summary>
/// Vanilla's <c>SmoothSwimmingMoveControl</c>: in water the mob pitches towards the target and splits its
/// speed into forward and vertical input by that pitch; out of it, it slows while it still has a turn
/// to make. Unlike the base control it keeps steering every tick the navigation has a path, rather than
/// spending the wanted position in one tick.
/// </summary>
public class SmoothSwimmingMoveControl(Mob mob, int maxTurnX, int maxTurnY, float inWaterSpeedModifier,
    float outsideWaterSpeedModifier, bool applyGravity) : MoveControl(mob) {
    private const float FullSpeedTurnThreshold = 10.0f;
    private const float StopTurnThreshold = 60.0f;

    public override void Tick() {
        if (applyGravity && Mob.IsInWater) {
            Mob.Velocity = Mob.Velocity.AddY(0.005);
        }

        if (CurrentOperation != Operation.MoveTo || Mob.Navigation.IsDone) {
            Mob.Speed = 0.0f;
            Mob.Xxa = 0.0f;
            Mob.Yya = 0.0f;
            Mob.Zza = 0.0f;
            return;
        }

        double xd = WantedX - Mob.Position.X;
        double yd = WantedY - Mob.Position.Y;
        double zd = WantedZ - Mob.Position.Z;
        double dd = xd * xd + yd * yd + zd * zd;
        if (dd < 2.5000003E-7f) {
            Mob.Zza = 0.0f;
            return;
        }

        float yRotD = (float)(Mth.Atan2(zd, xd) * RadToDeg) - 90.0f;
        float yaw = RotLerp(Mob.Yaw.DegreesF, yRotD, maxTurnY);
        Mob.Yaw = Angle.FromDegrees(yaw);
        Mob.BodyYaw = Angle.FromDegrees(yaw);
        Mob.HeadYaw = Angle.FromDegrees(yaw);
        float speed = (float)(SpeedModifier * Mob.GetAttributeValue(Attribute.MovementSpeed));

        if (Mob.IsInWater) {
            Mob.Speed = speed * inWaterSpeedModifier;
            double sqrt = Math.Sqrt(xd * xd + zd * zd);
            if (Math.Abs(yd) > 1.0E-5f || Math.Abs(sqrt) > 1.0E-5f) {
                float xRotD = -(float)(Mth.Atan2(yd, sqrt) * RadToDeg);
                xRotD = Mth.Clamp(Mth.WrapDegrees(xRotD), -maxTurnX, maxTurnX);
                Mob.SetXRot(RotateTowards(Mob.Pitch.DegreesF, xRotD, 5.0f));
            }

            float cos = Mth.Cos(Mob.Pitch.DegreesF * (float)(Math.PI / 180.0));
            float sin = Mth.Sin(Mob.Pitch.DegreesF * (float)(Math.PI / 180.0));
            Mob.Zza = cos * speed;
            Mob.Yya = -sin * speed;
        }
        else {
            float leftToTurn = Math.Abs(Mth.WrapDegrees(Mob.Yaw.DegreesF - yRotD));
            Mob.Speed = speed * outsideWaterSpeedModifier * TurningSpeedFactor(leftToTurn);
        }
    }

    private static float TurningSpeedFactor(float leftToTurn) {
        return 1.0f - Mth.Clamp((leftToTurn - FullSpeedTurnThreshold) / (StopTurnThreshold - FullSpeedTurnThreshold), 0.0f, 1.0f);
    }

    /// <summary><c>Control.rotateTowards</c>.</summary>
    protected static float RotateTowards(float from, float to, float maxRot) {
        return from + Mth.Clamp(Mth.DegreesDifference(from, to), -maxRot, maxRot);
    }
}
