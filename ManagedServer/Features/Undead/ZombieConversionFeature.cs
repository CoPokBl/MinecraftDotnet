using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Worlds;

namespace ManagedServer.Features.Undead;

/// <summary>
/// A zombie under water turns into a drowned and a husk into a zombie, <c>Zombie.tick</c>'s conversion
/// tracker (<see cref="Zombie.TickDrowning"/>), and a zombie villager being cured finishes its cure
/// (<see cref="ZombieVillager.TickCure"/>).
/// </summary>
public class ZombieConversionFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<ServerTickEvent>(e => {
            foreach (World world in e.Server.Worlds) {
                foreach (Entity entity in world.Entities.GetEntities()) {
                    if (entity is ZombieVillager villager) {
                        villager.TickCure(world);
                    }

                    if (entity is Zombie { World: not null } zombie) {
                        zombie.TickDrowning(world);
                    }
                }
            }
        });
    }
}
