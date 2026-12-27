using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Events;
using ManagedServer.Worlds;

namespace ManagedServer.Features.Impl;

/// <summary>
/// Babies growing up and adults' breeding cooldowns running down, the tail of vanilla's
/// <c>AgeableMob.aiStep</c>. Without it an <see cref="AgeableMob"/> keeps whatever age it was given.
/// <p/>
/// It runs on the server tick rather than inside the entity's own step, so it lands after the
/// physics step only if registered after <c>PhysicsFeature</c>, which is where vanilla has it: after
/// <c>super.aiStep()</c>. <c>AnimalsBundle</c> is registered after <c>MobsBundle</c> for that reason.
/// </summary>
public class MobAgeingFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is AgeableMob mob) {
                        mob.TickAge();
                    }
                }
            }
        });
    }
}
