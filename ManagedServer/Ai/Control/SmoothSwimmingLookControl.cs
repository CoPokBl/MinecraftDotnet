using ManagedServer.Entities.Types;
using Minecraft.Physics;
using Minecraft.Schemas;

namespace ManagedServer.Ai.Control;

/// <summary>
/// Vanilla's <c>SmoothSwimmingLookControl</c>: the head aims twenty degrees right and ten down of its
/// target, levels out when the mob is not pathing, and drags the body four degrees a tick once the head
/// is further than <paramref name="maxYRotFromCenter"/> from it.
/// </summary>
public class SmoothSwimmingLookControl(Mob mob, int maxYRotFromCenter) : LookControl(mob) {
    private const int HeadTiltX = 10;
    private const int HeadTiltY = 20;

    public override void Tick() {
        if (_lookAtCooldown > 0) {
            _lookAtCooldown--;
            if (WantedYaw() is { } yaw) {
                Mob.HeadYaw = Angle.FromDegrees(RotateTowards(Mob.HeadYaw.DegreesF, yaw + HeadTiltY, _yMaxRotSpeed));
            }

            if (WantedPitch() is { } pitch) {
                Mob.SetXRot(RotateTowards(Mob.Pitch.DegreesF, pitch + HeadTiltX, _xMaxRotAngle));
            }
        }
        else {
            if (Mob.Navigation.IsDone) {
                Mob.SetXRot(RotateTowards(Mob.Pitch.DegreesF, 0.0f, 5.0f));
            }

            Mob.HeadYaw = Angle.FromDegrees(RotateTowards(Mob.HeadYaw.DegreesF, Mob.BodyYaw.DegreesF, _yMaxRotSpeed));
        }

        float headDiffBody = Mth.WrapDegrees(Mob.HeadYaw.DegreesF - Mob.BodyYaw.DegreesF);
        if (headDiffBody < -maxYRotFromCenter) {
            Mob.BodyYaw = Angle.FromDegrees(Mob.BodyYaw.DegreesF - 4.0f);
        }
        else if (headDiffBody > maxYRotFromCenter) {
            Mob.BodyYaw = Angle.FromDegrees(Mob.BodyYaw.DegreesF + 4.0f);
        }
    }
}
