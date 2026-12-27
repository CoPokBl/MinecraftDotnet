using ManagedServer.Ai.Util;
using ManagedServer.Entities.Types;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>WaterAvoidingRandomFlyingGoal</c>: a hover a few blocks over land in the direction the mob
/// faces, or failing that anywhere in a quarter turn of it.
/// <p/>
/// <b>Divergence:</b> the direction is <c>getViewVector(0)</c>, which for a living entity reads the head
/// yaw of the <i>previous</i> tick; the port has no previous head yaw and uses the current one, which is
/// off by at most one tick's head turn.
/// </summary>
public class WaterAvoidingRandomFlyingGoal(Mob mob, double speedModifier) : WaterAvoidingRandomStrollGoal(mob, speedModifier) {
    protected override Vec3<double>? GetPosition() {
        (double x, double z) = ViewDirection(Mob);
        return HoverRandomPos.GetPos(Mob, 8, 7, x, z, (float)(Math.PI / 2), 3, 1)
               ?? AirAndWaterRandomPos.GetPos(Mob, 8, 4, -2, x, z, (float)(Math.PI / 2));
    }

    /// <summary>The horizontal part of <c>Entity.calculateViewVector(xRot, yRot)</c>.</summary>
    public static (double X, double Z) ViewDirection(Mob mob) {
        float xRotRad = mob.Pitch.DegreesF * (float)(Math.PI / 180.0);
        float yRotRad = -mob.HeadYaw.DegreesF * (float)(Math.PI / 180.0);
        float yCos = Mth.Cos(yRotRad), ySin = Mth.Sin(yRotRad), xCos = Mth.Cos(xRotRad);
        return (ySin * xCos, yCos * xCos);
    }
}
