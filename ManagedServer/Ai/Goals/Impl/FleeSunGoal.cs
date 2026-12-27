using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Fluids;
using ManagedServer.Worlds;
using Minecraft.Schemas;
using Minecraft.Schemas.Entities;
using Minecraft.Schemas.Vec;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>FleeSunGoal</c>: a burning mob under open sky with nothing on its head and nothing to
/// fight runs for the nearest of ten random spots in shade that it likes better than where it is.
/// </summary>
public class FleeSunGoal : Goal {
    protected readonly Mob Mob;
    private readonly double _speedModifier;
    private double _wantedX, _wantedY, _wantedZ;

    public FleeSunGoal(Mob mob, double speedModifier) {
        Mob = mob;
        _speedModifier = speedModifier;
        SetFlags(GoalFlag.Move);
    }

    public override bool CanUse() {
        if (Mob.Target != null || Mob.World is not { } world) {
            return false;
        }

        if (!SunGoals.IsBrightOutside(world) || EntityFluids.FireTicks(Mob) <= 0 || Mob.Type.FireImmune) {
            return false;
        }

        if (!world.CanSeeSky(Mob.Position.ToBlockPos())) {
            return false;
        }

        return Mob.GetEquipmentItem(EquipmentSlot.Helmet).IsAir() && SetWantedPos(world);
    }

    protected bool SetWantedPos(World world) {
        if (GetHidePos(world) is not { } pos) {
            return false;
        }

        _wantedX = pos.X;
        _wantedY = pos.Y;
        _wantedZ = pos.Z;
        return true;
    }

    public override bool CanContinueToUse() {
        return !Mob.Navigation.IsDone;
    }

    public override void Start() {
        Mob.Navigation.MoveTo(_wantedX, _wantedY, _wantedZ, _speedModifier);
    }

    /// <summary>
    /// <c>getHidePos</c>: the first of ten tries within ten blocks across and three up or down that cannot
    /// see the sky and that the mob would rather be in. Every try draws three numbers whether it is used
    /// or not.
    /// </summary>
    protected virtual Vec3<double>? GetHidePos(World world) {
        RandomSource random = Mob.Random;
        Vec3<int> pos = Mob.Position.ToBlockPos();

        for (int i = 0; i < 10; i++) {
            int x = random.NextInt(20) - 10;
            int y = random.NextInt(6) - 3;
            int z = random.NextInt(20) - 10;
            Vec3<int> candidate = new(pos.X + x, pos.Y + y, pos.Z + z);
            if (!world.CanSeeSky(candidate) && SunGoals.WalkTargetValue(Mob, world, candidate) < 0.0f) {
                return new Vec3<double>(candidate.X + 0.5, candidate.Y, candidate.Z + 0.5);
            }
        }

        return null;
    }
}

/// <summary>What the two sun goals ask of the level and the mob.</summary>
public static class SunGoals {
    /// <summary><c>Level.isBrightOutside</c>: a dimension with a sky clock, darkened by less than four.</summary>
    public static bool IsBrightOutside(World world) {
        return !world.Dimension.HasFixedTime && world.SkyDarken < 4;
    }

    /// <summary><c>PathfinderMob.getWalkTargetValue</c>: a monster's dislike of light, zero for anything else.</summary>
    public static float WalkTargetValue(Mob mob, World world, Vec3<int> pos) {
        return mob.WalkTargetValue(pos);
    }
}
