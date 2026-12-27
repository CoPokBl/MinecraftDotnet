using ManagedServer.Damage;
using ManagedServer.Entities.Types;
using ManagedServer.Events;
using ManagedServer.Fluids;
using ManagedServer.Worlds;
using Minecraft.Data.Generated;
using Minecraft.Fluids;

namespace ManagedServer.Features.Monsters;

/// <summary>
/// The tail of vanilla's <c>LivingEntity.aiStep</c>: a living entity whose class says
/// <see cref="LivingEntity.IsSensitiveToWater"/> takes a point of <c>minecraft:drown</c> every tick it is
/// in water. Rain does not count, there being no weather. Run on the server tick after the physics, as
/// vanilla's comes after the travel.
/// </summary>
public class WaterSensitivityFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is LivingEntity { IsSensitiveToWater: true, IsAlive: true } living
                        && EntityFluids.IsIn(world, living, FluidKind.Water)) {
                        living.Damage(new DamageSource(DamageType.Drown), 1.0f);
                    }
                }
            }
        });
    }
}
