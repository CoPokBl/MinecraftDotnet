using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Water;
using ManagedServer.Events;
using ManagedServer.Worlds;

namespace ManagedServer.Features.Passive;

/// <summary>
/// <c>WaterAnimal.handleAirSupply</c> and its <c>AgeableWaterCreature</c> twin, which run from
/// <c>baseTick</c>: a fish, a squid or a dolphin out of water loses a point of air a tick and drowns once it
/// is twenty under. Upstream this runs before the AI step; here it runs on the server tick, which moves the
/// drowning hit by at most the part of a tick between the two.
/// </summary>
public class WaterCreatureAirFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is IWaterBreather breather and LivingEntity living) {
                        breather.HandleAirSupply(IWaterBreather.AirSupplyOf(living));
                    }
                }
            }
        });
    }
}
