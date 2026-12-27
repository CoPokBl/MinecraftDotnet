using ManagedServer.Entities.Types;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Pounce on a target two to four blocks away, vanilla's <c>LeapAtTargetGoal</c>. The leap is one
/// velocity write in <see cref="Start"/>; the goal then holds the move and jump flags until the mob lands,
/// which is what stops the melee goal steering it in mid air.
/// </summary>
public class LeapAtTargetGoal : Goal {
    private readonly Mob _mob;
    private readonly float _yd;
    private LivingEntity? _target;

    public LeapAtTargetGoal(Mob mob, float yd) {
        _mob = mob;
        _yd = yd;
        SetFlags(GoalFlag.Jump | GoalFlag.Move);
    }

    /// <summary>The controlling passenger check is left out: nothing rides anything here.</summary>
    public override bool CanUse() {
        _target = _mob.Target;
        if (_target == null) {
            return false;
        }

        double distanceSqr = DistanceSqr(_mob.Position, _target.Position);
        if (distanceSqr < 4.0 || distanceSqr > 16.0) {
            return false;
        }

        return _mob.OnGround && _mob.Random.NextInt(ReducedTickDelay(5)) == 0;
    }

    public override bool CanContinueToUse() {
        return !_mob.OnGround;
    }

    /// <summary>
    /// The horizontal push is normalised to 0.4 and a fifth of the current velocity is kept; the vertical
    /// is replaced outright. A target all but exactly overhead keeps its raw offset rather than being
    /// normalised, and nothing of the current velocity.
    /// </summary>
    public override void Start() {
        Vec3<double> movement = _mob.Velocity;
        LivingEntity target = _target!;
        double x = target.Position.X - _mob.Position.X;
        double z = target.Position.Z - _mob.Position.Z;

        if (x * x + z * z > 1.0E-7) {
            double length = Math.Sqrt(x * x + z * z);
            x = x / length * 0.4 + movement.X * 0.2;
            z = z / length * 0.4 + movement.Z * 0.2;
        }

        _mob.Velocity = new Vec3<double>(x, _yd, z);
    }

    private static double DistanceSqr(Vec3<double> a, Vec3<double> b) {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        double dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }
}
