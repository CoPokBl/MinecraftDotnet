using ManagedServer.Entities.Types;
using ManagedServer.Entities.Types.Animals;
using ManagedServer.Entities.Types.Monsters;
using ManagedServer.Events;
using ManagedServer.Features.Impl;
using ManagedServer.Worlds;

namespace ManagedServer.Features.Undead;

/// <summary>
/// What a mob wore or held drops when it dies, <c>Mob.dropCustomDeathLoot</c>
/// (<see cref="Mob.DropCustomDeathLoot"/>): a skeleton's bow one kill in twelve, a picked up item always.
/// Deferred a tick, as the loot table drops are, so a cancelled death drops nothing.
/// </summary>
/// <remarks>
/// <c>shouldDropLoot</c> gates it as vanilla does: always for a monster (the mob drops game rule is not
/// modelled), never for a baby otherwise.
/// </remarks>
public class MobEquipmentDropsFeature : ScopedFeature {
    public override void Register() {
        AddEventHandler<EntityDeathEvent>(e => {
            if (e.LivingEntity is not Mob mob || mob is not Monster && mob is AgeableMob { IsBaby: true }) {
                return;
            }

            World world = e.World;
            Death death = Death.Of(mob);
            Scope.Server.Scheduler.ScheduleNextTick(() => {
                if (!e.Cancelled) {
                    mob.DropCustomDeathLoot(world, death.Source, death.PlayerKilled);
                }
            });
        });
    }
}
