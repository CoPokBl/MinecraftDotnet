using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Water;
using ManagedServer.Events;
using ManagedServer.Worlds;

namespace ManagedServer.Features.Passive;

/// <summary>
/// A pufferfish's inflating and its sting, <c>Pufferfish.tick</c> and the tail of <c>aiStep</c>. Whether it
/// starts to puff is its <c>PufferfishPuffGoal</c>, so a pufferfish with no AI only deflates.
/// </summary>
public class PufferfishFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in Scope is World scoped ? [scoped] : e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is Pufferfish puffer) {
                        puffer.TickPuff();
                        puffer.Sting(world);
                    }
                }
            }
        });
    }
}
