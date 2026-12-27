using ManagedServer.Ai.Navigation;
using ManagedServer.Entities.Types;
using Minecraft.Schemas.Entities;

namespace ManagedServer.Ai.Goals.Impl;

/// <summary>
/// Vanilla's <c>RestrictSunGoal</c>: by day, a mob with nothing on its head paths around sunlight. It
/// claims no flags, so it runs beside whatever else the mob is doing.
/// </summary>
public class RestrictSunGoal(Mob mob) : Goal {
    public override bool CanUse() {
        return mob.World is { } world && SunGoals.IsBrightOutside(world)
               && mob.GetEquipmentItem(EquipmentSlot.Helmet).IsAir()
               && mob.Navigation.CanNavigateGround;
    }

    public override void Start() {
        if (mob.Navigation is GroundPathNavigation ground) {
            ground.AvoidSun = true;
        }
    }

    public override void Stop() {
        if (mob.Navigation is GroundPathNavigation ground) {
            ground.AvoidSun = false;
        }
    }
}
