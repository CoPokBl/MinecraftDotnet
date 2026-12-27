using ManagedServer.Entities.Types;
using ManagedServer.Worlds;
using Minecraft.Schemas;
using Minecraft.Schemas.Vec;
using Path = ManagedServer.Pathfinding.Path;

namespace ManagedServer.Ai.Navigation;

/// <summary>
/// A spider's navigation, vanilla's <c>WallClimberNavigation</c>. A route is searched for as on the
/// ground, and once it is used up or never existed the mob heads straight for wherever it was last
/// asked to go. That straight line is what puts a spider against a wall, and the climbing flag does the
/// rest.
/// </summary>
public class WallClimberNavigation(Mob mob, World world) : GroundPathNavigation(mob, world) {
    /// <summary>Vanilla's <c>pathToPosition</c>, the last destination asked for.</summary>
    public Vec3<int>? PathToPosition { get; private set; }

    public override Path? CreatePath(Vec3<int> pos, int reachRange) {
        PathToPosition = pos;
        return base.CreatePath(pos, reachRange);
    }

    public override Path? CreatePath(Entity target, int reachRange) {
        PathToPosition = target.Position.ToBlockPos();
        return base.CreatePath(target, reachRange);
    }

    /// <summary>
    /// With no route the destination is kept and reported as accepted, which is the only way into the
    /// straight line approach. The melee goal calls the overload with a reach and so never lands here.
    /// </summary>
    public override bool MoveTo(Entity target, double speedModifier) {
        Path? path = CreatePath(target, 0);
        if (path != null) {
            return MoveTo(path, speedModifier);
        }

        PathToPosition = target.Position.ToBlockPos();
        SpeedModifier = speedModifier;
        return true;
    }

    public override void Tick() {
        if (!IsDone) {
            base.Tick();
            return;
        }

        if (PathToPosition is not { } target) {
            return;
        }

        // BlockPos.closerToCenterThan: the centre of the block, against the mob's float width widened.
        double width = Mob.BbWidth;
        if (!CloserToCentre(target, Mob.Position, width)
            && (!(Mob.Position.Y > target.Y)
                || !CloserToCentre(new Vec3<int>(target.X, Mth.Floor(Mob.Position.Y), target.Z), Mob.Position, width))) {
            Mob.MoveControl.SetWantedPosition(target.X, target.Y, target.Z, SpeedModifier);
        }
        else {
            PathToPosition = null;
        }
    }

    private static bool CloserToCentre(Vec3<int> pos, Vec3<double> position, double distance) {
        double dx = pos.X + 0.5 - position.X;
        double dy = pos.Y + 0.5 - position.Y;
        double dz = pos.Z + 0.5 - position.Z;
        return dx * dx + dy * dy + dz * dz < distance * distance;
    }
}
